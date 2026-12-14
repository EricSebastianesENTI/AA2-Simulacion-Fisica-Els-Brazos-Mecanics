// IK per gradient descendent per a un TentacleChain (C# pur, sense Unity).
//
// FUNCIO DE COST (theta = tots els angles de la cadena):
//
//   C(theta) = |p_punta(theta) - objectiu|^2                      -> arribar a l'objectiu
//            + smoothWeight * sum (theta_k - theta_anterior_k)^2  -> no saltar d'un frame a l'altre
//            + restWeight   * sum theta_k^2                       -> postura natural (no contorsions)
//            + floorWeight  * sum_j max(0, terra + marge - p_j.y)^2  -> no travessar el terra
//
// GRADIENT ANALITIC (amb el jacobia de TentacleChain):
//   d p_j / d theta_k = eix_k x (p_j - pivot_k)      (si l'articulacio k es abans de j)
//   dC/d theta_k = 2 (p_punta - objectiu) . J_k + 2 smooth (theta_k - ant_k) + 2 rest theta_k + terra
//
// Es pot activar useNumericGradient per comparar amb diferencies centrals.
//
// OPTIMITZADOR: gradient descendent simple o Adam (el vostre, generalitzat a N parametres).
// Cada frame es fan diverses iteracions partint de la theta del frame anterior (warm start).
// Despres de cada pas, els angles es retallen als limits articulars (com Hinge2d).
public class GradientIKSolver
{
    public enum Method { GradientDescent, Adam }

    // ---------------- Parametres ----------------
    public Method method = Method.Adam;
    public float learningRate = 0.02f;     // Adam: rad per iteracio aprox. | GD: multiplica el gradient
    public int maxIterations = 20;         // iteracions per crida a Solve (per frame)
    public float tolerance = 0.01f;        // metres: si la punta es mes a prop, parem
    public float maxStep = 0.1f;           // rad: pas maxim per angle i iteracio (evita salts)

    public float smoothWeight = 0.05f;
    public float restWeight = 0.002f;

    public bool useFloor = false;
    public float floorY = 0.0f;
    public float floorMargin = 0.1f;
    public float floorWeight = 10.0f;

    public bool useNumericGradient = false;
    public float numericStep = 1e-3f;

    // Adam
    public float beta1 = 0.9f;
    public float beta2 = 0.999f;
    public float epsilon = 1e-8f;

    // Limits articulars per parametre (radians). null = sense limits.
    public float[] minAngle;
    public float[] maxAngle;

    // ---------------- Resultats de l'ultima crida ----------------
    public int LastIterations { get; private set; }
    public float LastCost { get; private set; }
    public float LastDistance { get; private set; }

    // ---------------- Estat intern ----------------
    private readonly TentacleChain chain;
    private readonly int n;

    private readonly float[] m;      // Adam: primer moment
    private readonly float[] v;      // Adam: segon moment
    private int t = 0;               // Adam: comptador de passos (comenca a 0, s'incrementa abans d'usar-lo)

    private readonly float[] grad;
    private readonly float[] thetaPrev;
    private readonly float[] scratchA;
    private readonly float[] scratchB;
    private readonly MyVector3[] positions;
    private readonly MyVector3[] axes;

    public GradientIKSolver(TentacleChain chain)
    {
        this.chain = chain;
        n = chain.ParameterCount;

        m = new float[n];
        v = new float[n];
        grad = new float[n];
        thetaPrev = new float[n];
        scratchA = new float[n];
        scratchB = new float[n];
        positions = new MyVector3[chain.segmentCount + 1];
        axes = new MyVector3[n];
    }

    // Mateix limit (en graus) per a tots els angles: [-maxDeg, +maxDeg].
    public void SetUniformLimits(float maxDeg)
    {
        minAngle = new float[n];
        maxAngle = new float[n];
        for (int k = 0; k < n; k++)
        {
            minAngle[k] = -maxDeg * MyMath.Deg2Rad;
            maxAngle[k] = maxDeg * MyMath.Deg2Rad;
        }
    }

    // Esborra la "memoria" d'Adam (util quan es canvia d'objectiu bruscament).
    public void ResetOptimizer()
    {
        for (int k = 0; k < n; k++) { m[k] = 0.0f; v[k] = 0.0f; }
        t = 0;
    }

    // ------------------------------------------------------------------
    // Fa fins a maxIterations passos de descens. Modifica theta in situ.
    // Retorna la distancia final de la punta a l'objectiu.
    // ------------------------------------------------------------------
    public float Solve(float[] theta, MyVector3 target)
    {
        System.Array.Copy(theta, thetaPrev, n);

        int it = 0;
        for (; it < maxIterations; it++)
        {
            if (MyVector3.Distance(chain.EndEffector(theta), target) < tolerance) break;

            if (useNumericGradient) NumericGradient(theta, target, grad);
            else AnalyticGradient(theta, target, grad);

            if (method == Method.Adam) t++;

            for (int k = 0; k < n; k++)
            {
                float step;
                if (method == Method.Adam)
                {
                    m[k] = beta1 * m[k] + (1.0f - beta1) * grad[k];
                    v[k] = beta2 * v[k] + (1.0f - beta2) * grad[k] * grad[k];
                    float mHat = m[k] / (1.0f - MyMath.Pow(beta1, t));
                    float vHat = v[k] / (1.0f - MyMath.Pow(beta2, t));
                    step = learningRate * mHat / (MyMath.Sqrt(vHat) + epsilon);
                }
                else
                {
                    step = learningRate * grad[k];
                }

                step = MyMath.Clamp(step, -maxStep, maxStep);
                theta[k] -= step;

                if (minAngle != null) theta[k] = MyMath.Clamp(theta[k], minAngle[k], maxAngle[k]);
            }
        }

        LastIterations = it;
        LastCost = Cost(theta, target);
        LastDistance = MyVector3.Distance(chain.EndEffector(theta), target);
        return LastDistance;
    }

    // ------------------------------------------------------------------
    // Cost (fa servir thetaPrev de la crida actual a Solve).
    // ------------------------------------------------------------------
    public float Cost(float[] theta, MyVector3 target)
    {
        chain.ComputeFK(theta, positions);

        MyVector3 e = positions[chain.segmentCount] - target;
        float c = MyVector3.Dot(e, e);

        for (int k = 0; k < n; k++)
        {
            float d = theta[k] - thetaPrev[k];
            c += smoothWeight * d * d + restWeight * theta[k] * theta[k];
        }

        if (useFloor)
        {
            for (int j = 1; j <= chain.segmentCount; j++)
            {
                float pen = floorY + floorMargin - positions[j].y;
                if (pen > 0.0f) c += floorWeight * pen * pen;
            }
        }
        return c;
    }

    // ------------------------------------------------------------------
    // Gradient analitic amb el jacobia (una sola FK per iteracio).
    // ------------------------------------------------------------------
    public void AnalyticGradient(float[] theta, MyVector3 target, float[] outGrad)
    {
        chain.ComputeFK(theta, positions, null, axes);

        int N = chain.segmentCount;
        MyVector3 end = positions[N];
        MyVector3 e = end - target;

        for (int k = 0; k < n; k++)
        {
            int joint = k / 2;
            MyVector3 pivot = positions[joint];

            // Terme d'objectiu: 2 e . (eix x (punta - pivot))
            MyVector3 J = MyVector3.Cross(axes[k], end - pivot);
            float g = 2.0f * MyVector3.Dot(e, J);

            // Suavitat i postura
            g += 2.0f * smoothWeight * (theta[k] - thetaPrev[k]);
            g += 2.0f * restWeight * theta[k];

            // Terra: cada punt p_j que hi ha despres d'aquesta articulacio
            if (useFloor)
            {
                for (int j = joint + 1; j <= N; j++)
                {
                    float pen = floorY + floorMargin - positions[j].y;
                    if (pen > 0.0f)
                    {
                        MyVector3 dp = MyVector3.Cross(axes[k], positions[j] - pivot);
                        g += floorWeight * 2.0f * pen * (-dp.y);
                    }
                }
            }

            outGrad[k] = g;
        }
    }

    // ------------------------------------------------------------------
    // Gradient numeric (diferencies centrals) per comparar / validar.
    // ------------------------------------------------------------------
    public void NumericGradient(float[] theta, MyVector3 target, float[] outGrad)
    {
        for (int k = 0; k < n; k++)
        {
            System.Array.Copy(theta, scratchA, n);
            System.Array.Copy(theta, scratchB, n);
            scratchA[k] += numericStep;
            scratchB[k] -= numericStep;
            outGrad[k] = (Cost(scratchA, target) - Cost(scratchB, target)) / (2.0f * numericStep);
        }
    }

    // Comparacio rapida analitic vs numeric (retorna l'error maxim).
    public float CompareGradients(float[] theta, MyVector3 target)
    {
        System.Array.Copy(theta, thetaPrev, n);
        float[] a = new float[n];
        float[] b = new float[n];
        AnalyticGradient(theta, target, a);
        NumericGradient(theta, target, b);
        float maxErr = 0.0f;
        for (int k = 0; k < n; k++) maxErr = MyMath.Max(maxErr, MyMath.Abs(a[k] - b[k]));
        return maxErr;
    }
}