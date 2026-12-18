// IK per gradient descendent per a un TentacleChain (C# pur, sense Unity).
//
// PARAMETRES QUE S'OPTIMITZEN
//   theta[k]          angles de la cadena (2 per articulacio)
//   chain.extension   factor telescopic s (opcional: optimizeExtension)
//
// FUNCIO DE COST
//   C = |p_punta - objectiu|^2                              -> arribar a l'objectiu
//     + smoothWeight    * sum (theta_k - theta_inici_k)^2   -> no saltar d'un frame a l'altre
//     + restWeight      * sum theta_k^2                     -> postura natural
//     + extensionWeight * (s - 1)^2                         -> nomes s'estira si cal
//     + tipDirectionWeight * |d - u|^2                      -> la punta apunta en la direccio u
//                         (d = direccio de l'ultim segment; opcional: useTipDirection)
//     + floorWeight     * sum_j max(0, terra + marge - p_j.y)^2   -> no travessar el terra
//                         (j = 1..N, o 1..N-1 si floorIgnoresTip: la punta d'una cama SI ha de tocar el terra)
//
// GRADIENT ANALITIC
//   d p_j / d theta_k = eix_k x (p_j - pivot_k)     (si l'articulacio k es abans de j)
//   d p_j / d s       = (p_j - base) / s            (tots els segments s'escalen igual)
//   d d   / d theta_k = eix_k x d                   (girar l'angle k fa girar l'ultim segment)
//
// RESTRICCIONS (es projecten despres de CADA iteracio, no al final):
//   - limits articulars             theta_k en [minAngle_k, maxAngle_k]
//   - velocitat angular maxima      |theta_k - theta_inici_k| <= maxAngularSpeed * dt
//   - extensio                      s en [minExtension, maxExtension], |ds| <= maxExtensionSpeed * dt
// Projectar a cada iteracio deixa que les iteracions seguents compensin amb els altres
// angles quan un d'ells topa amb el limit (descens de gradient projectat).
public class GradientIKSolver
{
    public enum Method { GradientDescent, Adam }

    // ---------------- Optimitzador ----------------
    public Method method = Method.Adam;
    public float learningRate = 0.02f;     // Adam: rad per iteracio aprox. | GD: multiplica el gradient
    public int maxIterations = 20;         // iteracions per crida a Solve (per frame)
    public float tolerance = 0.01f;        // metres: si la punta es mes a prop, parem
    public float maxStep = 0.1f;           // rad: pas maxim per angle i iteracio

    // Adam
    public float beta1 = 0.9f;
    public float beta2 = 0.999f;
    public float epsilon = 1e-8f;

    // ---------------- Pesos del cost ----------------
    public float smoothWeight = 0.05f;
    public float restWeight = 0.002f;

    public bool useFloor = false;
    public float floorY = 0.0f;
    public float floorMargin = 0.1f;
    public float floorWeight = 10.0f;
    // true = la punta pot tocar el terra (cames). Les articulacions continuen sense poder-lo travessar.
    public bool floorIgnoresTip = false;

    // Orientacio de la punta (per encarar la pinca cap al que vol agafar)
    public bool useTipDirection = false;
    public MyVector3 tipDirection = MyVector3.Up;   // direccio desitjada (unitaria)
    public float tipDirectionWeight = 0.3f;

    // ---------------- Restriccions ----------------
    public float[] minAngle;               // radians, null = sense limits
    public float[] maxAngle;
    public float maxAngularSpeed = 0.0f;   // rad/s, <= 0 = sense limit (recomanat: 180 graus/s = 3.14 rad/s)

    // ---------------- Telescopi ----------------
    public bool optimizeExtension = false;
    public float minExtension = 0.6f;
    public float maxExtension = 1.6f;
    public float extensionWeight = 0.5f;
    public float extensionLearningRate = 0.01f;
    public float maxExtensionSpeed = 1.0f; // unitats de s per segon, <= 0 = sense limit

    // ---------------- Validacio ----------------
    public bool useNumericGradient = false;
    public float numericStep = 1e-3f;

    // ---------------- Resultats de l'ultima crida ----------------
    public int LastIterations { get; private set; }
    public float LastCost { get; private set; }
    public float LastDistance { get; private set; }

    // ---------------- Estat intern ----------------
    private readonly TentacleChain chain;
    private readonly int n;

    private readonly float[] m;      // Adam: primer moment (angles)
    private readonly float[] v;      // Adam: segon moment  (angles)
    private float mExt, vExt;        // Adam: moments de l'extensio
    private int t = 0;               // Adam: passos fets (s'incrementa abans d'usar-lo)

    private readonly float[] grad;
    private float gradExt;
    private readonly float[] thetaPrev;
    private float extPrev;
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
        extPrev = chain.extension;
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
        mExt = 0.0f; vExt = 0.0f;
        t = 0;
    }

    // ------------------------------------------------------------------
    // Fa fins a maxIterations passos de descens. Modifica theta (i chain.extension) in situ.
    // dt: temps del frame, per als limits de velocitat (<= 0 = sense limits de velocitat).
    // Retorna la distancia final de la punta a l'objectiu.
    // ------------------------------------------------------------------
    public float Solve(float[] theta, MyVector3 target, float dt = 0.0f)
    {
        System.Array.Copy(theta, thetaPrev, n);
        extPrev = chain.extension;

        float maxDelta = (maxAngularSpeed > 0.0f && dt > 0.0f) ? maxAngularSpeed * dt : float.PositiveInfinity;
        float maxExtDelta = (maxExtensionSpeed > 0.0f && dt > 0.0f) ? maxExtensionSpeed * dt : float.PositiveInfinity;

        int it = 0;
        for (; it < maxIterations; it++)
        {
            if (MyVector3.Distance(chain.EndEffector(theta), target) < tolerance) break;

            if (useNumericGradient) NumericGradient(theta, target, grad, out gradExt);
            else AnalyticGradient(theta, target, grad, out gradExt);

            if (method == Method.Adam) t++;

            // ---- Angles ----
            for (int k = 0; k < n; k++)
            {
                float step = ComputeStep(grad[k], ref m[k], ref v[k], learningRate);
                step = MyMath.Clamp(step, -maxStep, maxStep);
                theta[k] -= step;

                // Finestra permesa = limits articulars  ∩  [inici - maxDelta, inici + maxDelta]
                float lo = (minAngle != null) ? minAngle[k] : float.NegativeInfinity;
                float hi = (maxAngle != null) ? maxAngle[k] : float.PositiveInfinity;
                lo = MyMath.Max(lo, thetaPrev[k] - maxDelta);
                hi = MyMath.Min(hi, thetaPrev[k] + maxDelta);
                theta[k] = MyMath.Clamp(theta[k], lo, hi);
            }

            // ---- Extensio ----
            if (optimizeExtension)
            {
                float step = ComputeStep(gradExt, ref mExt, ref vExt, extensionLearningRate);
                float s = chain.extension - step;

                float lo = MyMath.Max(minExtension, extPrev - maxExtDelta);
                float hi = MyMath.Min(maxExtension, extPrev + maxExtDelta);
                chain.extension = MyMath.Clamp(s, lo, hi);
            }
        }

        LastIterations = it;
        LastCost = Cost(theta, target);
        LastDistance = MyVector3.Distance(chain.EndEffector(theta), target);
        return LastDistance;
    }

    // Direccio de l'ultim segment (amb les posicions calculades per l'ultima FK).
    private MyVector3 TipDir()
    {
        int N = chain.segmentCount;
        return (positions[N] - positions[N - 1]).Normalized();
    }

    // Ultim punt de la cadena que te en compte el terme de terra.
    private int LastFloorPoint() { return floorIgnoresTip ? chain.segmentCount - 1 : chain.segmentCount; }

    // Pas d'un parametre: gradient simple o Adam (amb els seus moments m, v).
    private float ComputeStep(float g, ref float mk, ref float vk, float lr)
    {
        if (method == Method.GradientDescent) return lr * g;

        mk = beta1 * mk + (1.0f - beta1) * g;
        vk = beta2 * vk + (1.0f - beta2) * g * g;
        float mHat = mk / (1.0f - MyMath.Pow(beta1, t));
        float vHat = vk / (1.0f - MyMath.Pow(beta2, t));
        return lr * mHat / (MyMath.Sqrt(vHat) + epsilon);
    }

    // ------------------------------------------------------------------
    // Cost (fa servir thetaPrev de la crida actual a Solve i chain.extension).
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

        if (optimizeExtension)
        {
            float ds = chain.extension - 1.0f;
            c += extensionWeight * ds * ds;
        }

        if (useTipDirection)
        {
            MyVector3 dd = TipDir() - tipDirection;
            c += tipDirectionWeight * MyVector3.Dot(dd, dd);
        }

        if (useFloor)
        {
            for (int j = 1; j <= LastFloorPoint(); j++)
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
    public void AnalyticGradient(float[] theta, MyVector3 target, float[] outGrad, out float outGradExt)
    {
        chain.ComputeFK(theta, positions, null, axes);

        int N = chain.segmentCount;
        MyVector3 basePos = positions[0];
        MyVector3 end = positions[N];
        MyVector3 e = end - target;
        MyVector3 d = TipDir();
        MyVector3 dErr = d - tipDirection;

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

            // Orientacio: d d / d theta_k = eix_k x d
            if (useTipDirection)
                g += 2.0f * tipDirectionWeight * MyVector3.Dot(dErr, MyVector3.Cross(axes[k], d));

            // Terra: cada punt p_j que hi ha despres d'aquesta articulacio
            if (useFloor)
            {
                for (int j = joint + 1; j <= LastFloorPoint(); j++)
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

        // Extensio: d p_j / d s = (p_j - base) / s
        outGradExt = 0.0f;
        if (optimizeExtension)
        {
            float s = chain.extension;
            outGradExt = 2.0f * MyVector3.Dot(e, (end - basePos) / s);
            outGradExt += 2.0f * extensionWeight * (s - 1.0f);

            if (useFloor)
            {
                for (int j = 1; j <= LastFloorPoint(); j++)
                {
                    float pen = floorY + floorMargin - positions[j].y;
                    if (pen > 0.0f) outGradExt += floorWeight * 2.0f * pen * (-(positions[j].y - basePos.y) / s);
                }
            }
        }
    }

    // ------------------------------------------------------------------
    // Gradient numeric (diferencies centrals) per comparar / validar.
    // ------------------------------------------------------------------
    public void NumericGradient(float[] theta, MyVector3 target, float[] outGrad, out float outGradExt)
    {
        for (int k = 0; k < n; k++)
        {
            System.Array.Copy(theta, scratchA, n);
            System.Array.Copy(theta, scratchB, n);
            scratchA[k] += numericStep;
            scratchB[k] -= numericStep;
            outGrad[k] = (Cost(scratchA, target) - Cost(scratchB, target)) / (2.0f * numericStep);
        }

        outGradExt = 0.0f;
        if (optimizeExtension)
        {
            float s = chain.extension;
            chain.extension = s + numericStep;
            float cPlus = Cost(theta, target);
            chain.extension = s - numericStep;
            float cMinus = Cost(theta, target);
            chain.extension = s;
            outGradExt = (cPlus - cMinus) / (2.0f * numericStep);
        }
    }

    // Comparacio analitic vs numeric. Retorna l'error maxim (angles i extensio).
    public float CompareGradients(float[] theta, MyVector3 target)
    {
        System.Array.Copy(theta, thetaPrev, n);
        float[] a = new float[n];
        float[] b = new float[n];
        float aExt, bExt;
        AnalyticGradient(theta, target, a, out aExt);
        NumericGradient(theta, target, b, out bExt);
        float maxErr = MyMath.Abs(aExt - bExt);
        for (int k = 0; k < n; k++) maxErr = MyMath.Max(maxErr, MyMath.Abs(a[k] - b[k]));
        return maxErr;
    }
}