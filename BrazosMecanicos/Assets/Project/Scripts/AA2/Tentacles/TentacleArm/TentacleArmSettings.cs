// Tots els parametres d'un brac (cadena + solver), en una classe serialitzable:
// es mostra plegada a l'Inspector de cada TentacleArm.  C# pur.
//
// Dos presets:
//   Grab() -> pinces: suaus (limit de velocitat baix), telescopi per arribar lluny.
//   Leg()  -> cames: rapides i precises (el peu no ha de relliscar mentre el cos es mou),
//             la punta pot tocar el terra (floorIgnoresTip).
[System.Serializable]
public class TentacleArmSettings
{
    // ---- Cadena (nomes es llegeix en crear el brac) ----
    public int segmentCount = 6;
    public float segmentLength = 0.6f;

    // ---- Optimitzador ----
    public GradientIKSolver.Method method = GradientIKSolver.Method.Adam;
    public float learningRate = 0.02f;
    public int iterationsPerFrame = 20;
    public float tolerance = 0.01f;
    public float maxStepDeg = 6.0f;

    // ---- Restriccions ----
    public float maxBendDeg = 60.0f;
    public float maxAngularSpeedDeg = 180.0f;   // <= 0 = sense limit

    // ---- Pesos del cost ----
    public float smoothWeight = 0.05f;
    public float restWeight = 0.002f;

    // ---- Orientacio de la punta (nomes quan un controlador la demana) ----
    public float tipDirectionWeight = 0.3f;

    // ---- Terra ----
    public bool useFloor = true;
    public float floorY = 0.0f;
    public bool floorIgnoresTip = false;

    // ---- Telescopi ----
    public bool useTelescope = true;
    public float minExtension = 0.6f;
    public float maxExtension = 1.6f;
    public float extensionWeight = 0.5f;
    public float maxExtensionSpeed = 1.0f;

    public static TentacleArmSettings Grab()
    {
        return new TentacleArmSettings();   // els valors per defecte son els del pas 4
    }

    public static TentacleArmSettings Leg()
    {
        TentacleArmSettings s = new TentacleArmSettings();
        s.segmentCount = 5;
        s.learningRate = 0.03f;
        s.iterationsPerFrame = 40;
        s.tolerance = 0.005f;
        s.maxAngularSpeedDeg = 360.0f;
        s.smoothWeight = 0.01f;
        s.floorIgnoresTip = true;
        s.maxExtension = 1.3f;
        s.maxExtensionSpeed = 2.0f;
        return s;
    }

    // Copia els valors al solver. Els limits nomes es recalculen si han canviat.
    public void ApplyTo(GradientIKSolver solver, TentacleChain chain, ref float lastMaxBend)
    {
        solver.method = method;
        solver.learningRate = learningRate;
        solver.maxIterations = iterationsPerFrame;
        solver.tolerance = tolerance;
        solver.maxStep = maxStepDeg * MyMath.Deg2Rad;

        solver.maxAngularSpeed = maxAngularSpeedDeg * MyMath.Deg2Rad;
        if (maxBendDeg != lastMaxBend)
        {
            solver.SetUniformLimits(maxBendDeg);
            lastMaxBend = maxBendDeg;
        }

        solver.smoothWeight = smoothWeight;
        solver.restWeight = restWeight;

        solver.tipDirectionWeight = tipDirectionWeight;

        solver.useFloor = useFloor;
        solver.floorY = floorY;
        solver.floorIgnoresTip = floorIgnoresTip;

        solver.optimizeExtension = useTelescope;
        solver.minExtension = minExtension;
        solver.maxExtension = maxExtension;
        solver.extensionWeight = extensionWeight;
        solver.maxExtensionSpeed = maxExtensionSpeed;
        if (!useTelescope) chain.extension = 1.0f;
    }
}