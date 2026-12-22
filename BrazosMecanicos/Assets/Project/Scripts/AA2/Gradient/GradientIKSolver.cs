public class GradientIKSolver
{
    // ---------------- Descenso (Adam) ----------------
    public float learningRate = 0.02f;          // rad por iteracion aprox.
    public int maxIterationsPerFrame = 20;
    public float stopDistance = 0.01f;          // m: si la punta esta mas cerca, se para
    public float maxAngleStepPerIteration = 0.1f;   // rad
    public float adamBeta1 = 0.9f;
    public float adamBeta2 = 0.999f;
    public float adamEpsilon = 1e-8f;

    // ---------------- Pesos del coste ----------------
    public float smoothnessWeight = 0.05f;
    public float restPoseWeight = 0.002f;

    public bool useFloor = false;
    public float floorHeight = 0.0f;
    public float floorMargin = 0.1f;
    public float floorWeight = 10.0f;
    public bool tipCanTouchFloor = false;       // patas: la punta se apoya, las articulaciones no

    public bool useTipOrientation = false;      // para encarar la pinza al objetivo
    public MyVector3 desiredTipDirection = MyVector3.Up;
    public float tipOrientationWeight = 0.3f;

    // ---------------- Restricciones ----------------
    public float[] minJointAngle;               // rad, null = sin limites
    public float[] maxJointAngle;
    public float maxAngularSpeed = 0.0f;        // rad/s, <= 0 = sin limite

    // ---------------- Telescopio ----------------
    public bool useTelescope = false;
    public float minExtension = 0.6f;
    public float maxExtension = 1.6f;
    public float extensionWeight = 0.5f;
    public float extensionLearningRate = 0.01f;
    public float maxExtensionSpeed = 1.0f;      // por segundo, <= 0 = sin limite

    // ---------------- Resultado de la ultima llamada ----------------
    public int LastIterationCount { get; private set; }
    public float LastCost { get; private set; }
    public float LastTipDistance { get; private set; }

    // ---------------- Estado interno ----------------
    private readonly TentacleChain chain;
    private readonly int angleCount;

    private readonly float[] adamFirstMoment;   // media de los gradientes
    private readonly float[] adamSecondMoment;  // media de los gradientes al cuadrado
    private float extensionFirstMoment;
    private float extensionSecondMoment;
    private int adamStepCount = 0;

    private readonly float[] angleGradient;
    private float extensionGradient;
    private readonly float[] anglesAtFrameStart;
    private float extensionAtFrameStart;
    private readonly MyVector3[] jointPositions;
    private readonly MyVector3[] rotationAxes;

    public GradientIKSolver(TentacleChain chain)
    {
        this.chain = chain;
        angleCount = chain.AngleCount;

        adamFirstMoment = new float[angleCount];
        adamSecondMoment = new float[angleCount];
        angleGradient = new float[angleCount];
        anglesAtFrameStart = new float[angleCount];
        jointPositions = new MyVector3[chain.segmentCount + 1];
        rotationAxes = new MyVector3[angleCount];
        extensionAtFrameStart = chain.telescopeFactor;
    }

    // Mismo limite (en grados) para todos los angulos: [-max, +max]
    public void SetJointLimits(float maxAngleDegrees)
    {
        minJointAngle = new float[angleCount];
        maxJointAngle = new float[angleCount];
        for (int k = 0; k < angleCount; k++)
        {
            minJointAngle[k] = -maxAngleDegrees * MyMath.Deg2Rad;
            maxJointAngle[k] = maxAngleDegrees * MyMath.Deg2Rad;
        }
    }

    // Borra la "memoria" de Adam (util si el objetivo cambia bruscamente)
    public void ResetOptimizer()
    {
        for (int k = 0; k < angleCount; k++)
        {
            adamFirstMoment[k] = 0.0f;
            adamSecondMoment[k] = 0.0f;
        }
        extensionFirstMoment = 0.0f;
        extensionSecondMoment = 0.0f;
        adamStepCount = 0;
    }

    // Hasta maxIterationsPerFrame pasos de descenso. Modifica "angles" (y el
    // telescopeFactor de la cadena). Devuelve la distancia final de la punta al objetivo.
    // deltaTime: duracion del frame, para los limites de velocidad (<= 0 = sin limites).
    public float Solve(float[] angles, MyVector3 target, float deltaTime)
    {
        System.Array.Copy(angles, anglesAtFrameStart, angleCount);
        extensionAtFrameStart = chain.telescopeFactor;

        bool limitSpeed = deltaTime > 0.0f;
        float maxAngleChange = (limitSpeed && maxAngularSpeed > 0.0f) ? maxAngularSpeed * deltaTime : float.PositiveInfinity;
        float maxExtensionChange = (limitSpeed && maxExtensionSpeed > 0.0f) ? maxExtensionSpeed * deltaTime : float.PositiveInfinity;

        int iteration = 0;
        for (; iteration < maxIterationsPerFrame; iteration++)
        {
            if (MyVector3.Distance(chain.ComputeTipPosition(angles), target) < stopDistance) break;

            ComputeGradient(angles, target);
            adamStepCount++;

            // ---- Angulos ----
            for (int k = 0; k < angleCount; k++)
            {
                float step = AdamStep(angleGradient[k], ref adamFirstMoment[k], ref adamSecondMoment[k], learningRate);
                step = MyMath.Clamp(step, -maxAngleStepPerIteration, maxAngleStepPerIteration);
                angles[k] -= step;

                // Rango permitido = limites articulares  ∩  [inicio - maxCambio, inicio + maxCambio]
                float low = (minJointAngle != null) ? minJointAngle[k] : float.NegativeInfinity;
                float high = (maxJointAngle != null) ? maxJointAngle[k] : float.PositiveInfinity;
                low = MyMath.Max(low, anglesAtFrameStart[k] - maxAngleChange);
                high = MyMath.Min(high, anglesAtFrameStart[k] + maxAngleChange);
                angles[k] = MyMath.Clamp(angles[k], low, high);
            }

            // ---- Telescopio ----
            if (useTelescope)
            {
                float step = AdamStep(extensionGradient, ref extensionFirstMoment, ref extensionSecondMoment, extensionLearningRate);
                float low = MyMath.Max(minExtension, extensionAtFrameStart - maxExtensionChange);
                float high = MyMath.Min(maxExtension, extensionAtFrameStart + maxExtensionChange);
                chain.telescopeFactor = MyMath.Clamp(chain.telescopeFactor - step, low, high);
            }
        }

        LastIterationCount = iteration;
        LastCost = ComputeCost(angles, target);
        LastTipDistance = MyVector3.Distance(chain.ComputeTipPosition(angles), target);
        return LastTipDistance;
    }

    // Paso de Adam para un parametro: avanza en contra del gradiente con un tamano
    // de paso que se adapta a lo grande que suele ser ese gradiente.
    private float AdamStep(float gradient, ref float firstMoment, ref float secondMoment, float rate)
    {
        firstMoment = adamBeta1 * firstMoment + (1.0f - adamBeta1) * gradient;
        secondMoment = adamBeta2 * secondMoment + (1.0f - adamBeta2) * gradient * gradient;
        float firstCorrected = firstMoment / (1.0f - MyMath.Pow(adamBeta1, adamStepCount));
        float secondCorrected = secondMoment / (1.0f - MyMath.Pow(adamBeta2, adamStepCount));
        return rate * firstCorrected / (MyMath.Sqrt(secondCorrected) + adamEpsilon);
    }

    // Direccion del ultimo segmento (con las posiciones de la ultima FK)
    private MyVector3 CurrentTipDirection()
    {
        int last = chain.segmentCount;
        return (jointPositions[last] - jointPositions[last - 1]).Normalized();
    }

    // Ultima articulacion que no puede atravesar el suelo
    private int LastJointCheckedAgainstFloor()
    {
        return tipCanTouchFloor ? chain.segmentCount - 1 : chain.segmentCount;
    }

    // Valor del coste (la funcion que se minimiza). Se usa para informar (LastCost).
    public float ComputeCost(float[] angles, MyVector3 target)
    {
        chain.ComputeForwardKinematics(angles, jointPositions);

        MyVector3 tipError = jointPositions[chain.segmentCount] - target;
        float cost = MyVector3.Dot(tipError, tipError);

        for (int k = 0; k < angleCount; k++)
        {
            float change = angles[k] - anglesAtFrameStart[k];
            cost += smoothnessWeight * change * change + restPoseWeight * angles[k] * angles[k];
        }

        if (useTelescope)
        {
            float stretch = chain.telescopeFactor - 1.0f;
            cost += extensionWeight * stretch * stretch;
        }

        if (useTipOrientation)
        {
            MyVector3 directionError = CurrentTipDirection() - desiredTipDirection;
            cost += tipOrientationWeight * MyVector3.Dot(directionError, directionError);
        }

        if (useFloor)
        {
            for (int j = 1; j <= LastJointCheckedAgainstFloor(); j++)
            {
                float penetration = floorHeight + floorMargin - jointPositions[j].y;
                if (penetration > 0.0f) cost += floorWeight * penetration * penetration;
            }
        }
        return cost;
    }

    // Gradiente analitico del coste (una sola FK por iteracion).
    // Rellena angleGradient y extensionGradient.
    private void ComputeGradient(float[] angles, MyVector3 target)
    {
        chain.ComputeForwardKinematics(angles, jointPositions, null, rotationAxes);

        int last = chain.segmentCount;
        MyVector3 basePosition = jointPositions[0];
        MyVector3 tip = jointPositions[last];
        MyVector3 tipError = tip - target;
        MyVector3 tipDirection = CurrentTipDirection();
        MyVector3 directionError = tipDirection - desiredTipDirection;

        for (int k = 0; k < angleCount; k++)
        {
            int joint = k / 2;
            MyVector3 pivot = jointPositions[joint];
            MyVector3 axis = rotationAxes[k];

            // Objetivo: 2 * error . (eje x (punta - pivote))
            float gradient = 2.0f * MyVector3.Dot(tipError, MyVector3.Cross(axis, tip - pivot));

            // Suavidad y pose de reposo
            gradient += 2.0f * smoothnessWeight * (angles[k] - anglesAtFrameStart[k]);
            gradient += 2.0f * restPoseWeight * angles[k];

            // Orientacion de la punta
            if (useTipOrientation)
                gradient += 2.0f * tipOrientationWeight * MyVector3.Dot(directionError, MyVector3.Cross(axis, tipDirection));

            // Suelo: cada articulacion que cuelga de esta
            if (useFloor)
            {
                for (int j = joint + 1; j <= LastJointCheckedAgainstFloor(); j++)
                {
                    float penetration = floorHeight + floorMargin - jointPositions[j].y;
                    if (penetration > 0.0f)
                    {
                        MyVector3 jointVelocity = MyVector3.Cross(axis, jointPositions[j] - pivot);
                        gradient += floorWeight * 2.0f * penetration * (-jointVelocity.y);
                    }
                }
            }

            angleGradient[k] = gradient;
        }

        // Telescopio: d p_j / d s = (p_j - base) / s
        extensionGradient = 0.0f;
        if (useTelescope)
        {
            float s = chain.telescopeFactor;
            extensionGradient = 2.0f * MyVector3.Dot(tipError, (tip - basePosition) / s);
            extensionGradient += 2.0f * extensionWeight * (s - 1.0f);

            if (useFloor)
            {
                for (int j = 1; j <= LastJointCheckedAgainstFloor(); j++)
                {
                    float penetration = floorHeight + floorMargin - jointPositions[j].y;
                    if (penetration > 0.0f)
                        extensionGradient += floorWeight * 2.0f * penetration * (-(jointPositions[j].y - basePosition.y) / s);
                }
            }
        }
    }
}