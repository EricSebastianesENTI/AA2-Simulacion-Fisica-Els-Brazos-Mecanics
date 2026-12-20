[System.Serializable]
public class TentacleArmSettings
{
    // ---- Descenso (Adam) ----
    public float learningRate = 0.02f;
    public int maxIterationsPerFrame = 20;
    public float stopDistance = 0.01f;              // m
    public float maxAngleStepPerIterationDeg = 6.0f;

    // ---- Restricciones ----
    public float maxJointAngleDeg = 60.0f;
    public float maxAngularSpeedDeg = 180.0f;       // grados/s, <= 0 = sin limite

    // ---- Pesos del coste ----
    public float smoothnessWeight = 0.05f;
    public float restPoseWeight = 0.002f;
    public float tipOrientationWeight = 0.3f;       // solo cuando un controlador lo pide

    // ---- Suelo ----
    public bool useFloor = true;
    public float floorHeight = 0.0f;
    public bool tipCanTouchFloor = false;

    // ---- Telescopio ----
    public bool useTelescope = true;
    public float minExtension = 0.6f;
    public float maxExtension = 1.6f;
    public float extensionWeight = 0.5f;
    public float maxExtensionSpeed = 1.0f;

    public static TentacleArmSettings Grab()
    {
        return new TentacleArmSettings();   // los valores por defecto son los de las pinzas
    }

    public static TentacleArmSettings Leg()
    {
        TentacleArmSettings s = new TentacleArmSettings();
        s.learningRate = 0.03f;
        s.maxIterationsPerFrame = 40;
        s.stopDistance = 0.005f;
        s.maxAngularSpeedDeg = 360.0f;
        s.smoothnessWeight = 0.01f;
        s.tipCanTouchFloor = true;
        s.maxExtension = 1.3f;
        s.maxExtensionSpeed = 2.0f;
        return s;
    }

    // Copia los valores al solver. Los limites solo se recalculan si han cambiado.
    public void ApplyTo(GradientIKSolver solver, TentacleChain chain, ref float lastMaxJointAngleDeg)
    {
        solver.learningRate = learningRate;
        solver.maxIterationsPerFrame = maxIterationsPerFrame;
        solver.stopDistance = stopDistance;
        solver.maxAngleStepPerIteration = maxAngleStepPerIterationDeg * MyMath.Deg2Rad;

        solver.maxAngularSpeed = maxAngularSpeedDeg * MyMath.Deg2Rad;
        if (maxJointAngleDeg != lastMaxJointAngleDeg)
        {
            solver.SetJointLimits(maxJointAngleDeg);
            lastMaxJointAngleDeg = maxJointAngleDeg;
        }

        solver.smoothnessWeight = smoothnessWeight;
        solver.restPoseWeight = restPoseWeight;
        solver.tipOrientationWeight = tipOrientationWeight;

        solver.useFloor = useFloor;
        solver.floorHeight = floorHeight;
        solver.tipCanTouchFloor = tipCanTouchFloor;

        solver.useTelescope = useTelescope;
        solver.minExtension = minExtension;
        solver.maxExtension = maxExtension;
        solver.extensionWeight = extensionWeight;
        solver.maxExtensionSpeed = maxExtensionSpeed;
        if (!useTelescope) chain.telescopeFactor = 1.0f;
    }
}