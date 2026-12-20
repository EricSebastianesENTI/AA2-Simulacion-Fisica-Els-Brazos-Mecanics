using UnityEngine;

// Prova de la IK per gradient descendent.
//
// US:
//  1. GameObject buit = base del tentacle (posicio + rotacio). Posa-hi aquest script.
//  2. Arrossega una esfera (o qualsevol Transform) al camp "target".
//     Si el deixes buit, se'n crea una de vermella.
//  3. Play i mou l'objectiu a la vista Scene: el tentacle el segueix.
//     "orbitTarget" el fa moure sol en cercle per provar un objectiu mobil.
//  4. Tots els parametres del solver es poden tocar en directe des de l'Inspector.
//  5. Clic dret al component -> "Compara gradients" (analitic vs numeric).
public class TentacleIKTest : MonoBehaviour
{
    [Header("Objectiu")]
    public Transform target;
    public bool orbitTarget = false;
    public float orbitRadius = 1.5f;
    public float orbitHeight = 1.0f;   // respecte de la base
    public float orbitSpeed = 1.0f;    // rad/s

    [Header("Cadena")]
    public int segmentCount = 6;
    public float segmentLength = 0.6f;

    [Header("Solver")]
    public GradientIKSolver.Method method = GradientIKSolver.Method.Adam;
    public float learningRate = 0.02f;
    public int iterationsPerFrame = 20;
    public float tolerance = 0.01f;
    public float maxStepDeg = 6.0f;
    public float maxBendDeg = 60.0f;
    public float smoothWeight = 0.05f;
    public float restWeight = 0.002f;
    public bool useNumericGradient = false;

    [Header("Terra")]
    public bool useFloor = true;
    public float floorY = 0.0f;

    [Header("Visual")]
    public float baseThickness = 0.25f;
    public float tipThickness = 0.08f;
    public Color segmentColor = new Color(0.35f, 0.38f, 0.42f);
    public Color jointColor = new Color(0.85f, 0.65f, 0.15f);
    public bool showStats = true;

    private TentacleChain chain;
    private GradientIKSolver solver;
    private TentacleVisual visual;

    private float[] theta;
    private MyVector3[] positions;
    private MyQuaternion[] rotations;

    private float lastMaxBend = -1.0f;
    private float orbitTime = 0.0f;
    private float solveMs = 0.0f;

    void Start()
    {
        chain = new TentacleChain(segmentCount, segmentLength);
        solver = new GradientIKSolver(chain);
        theta = chain.CreateParameters();
        positions = new MyVector3[segmentCount + 1];
        rotations = new MyQuaternion[segmentCount];

        visual = new TentacleVisual(name + "_Visual", segmentCount,
                                    baseThickness, tipThickness, segmentColor, jointColor);

        if (target == null)
        {
            GameObject t = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            t.name = "IK_Target";
            t.transform.localScale = Vector3.one * 0.3f;
            t.transform.position = transform.position + new Vector3(1.5f, 1.0f, 1.0f);
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            Material mat = new Material(sh);
            mat.color = Color.red;
            t.GetComponent<Renderer>().material = mat;
            target = t.transform;
        }
    }

    void Update()
    {
        // Objectiu mobil de prova
        if (orbitTarget)
        {
            orbitTime += Time.deltaTime;
            MyVector3 c = transform.Pos();
            float a = orbitTime * orbitSpeed;
            target.SetPos(new MyVector3(c.x + orbitRadius * MyMath.Cos(a),
                                        c.y + orbitHeight + 0.5f * MyMath.Sin(2.0f * a),
                                        c.z + orbitRadius * MyMath.Sin(a)));
        }

        // Base = aquest GameObject
        chain.basePosition = transform.Pos();
        chain.baseRotation = transform.Rot();

        ApplySettings();

        float t0 = Time.realtimeSinceStartup;
        solver.Solve(theta, target.Pos(), Time.deltaTime);
        solveMs = (Time.realtimeSinceStartup - t0) * 1000.0f;

        chain.ComputeFK(theta, positions, rotations);
        visual.Update(positions, rotations, chain);
    }

    // Copia els valors de l'Inspector al solver (permet ajustar-los en directe).
    void ApplySettings()
    {
        solver.method = method;
        solver.learningRate = learningRate;
        solver.maxIterations = iterationsPerFrame;
        solver.tolerance = tolerance;
        solver.maxStep = maxStepDeg * MyMath.Deg2Rad;
        solver.smoothWeight = smoothWeight;
        solver.restWeight = restWeight;
        solver.useNumericGradient = useNumericGradient;
        solver.useFloor = useFloor;
        solver.floorY = floorY;

        if (maxBendDeg != lastMaxBend)
        {
            solver.SetUniformLimits(maxBendDeg);
            lastMaxBend = maxBendDeg;
        }
    }

    void OnDrawGizmos()
    {
        if (positions == null || target == null) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(positions[segmentCount].ToUnity(), target.position);
        Gizmos.color = new Color(0, 1, 1, 0.15f);
        Gizmos.DrawWireSphere(transform.position, chain.TotalLength()); // abast maxim
    }

    void OnGUI()
    {
        if (!showStats || solver == null) return;
        GUI.Label(new Rect(10, 10, 450, 22),
            "Distancia punta-objectiu: " + solver.LastDistance.ToString("F3") + " m");
        GUI.Label(new Rect(10, 30, 450, 22),
            "Cost: " + solver.LastCost.ToString("F4") + "   iteracions: " + solver.LastIterations +
            "/" + iterationsPerFrame);
        GUI.Label(new Rect(10, 50, 450, 22),
            "Metode: " + method + (useNumericGradient ? " (numeric)" : " (analitic)") +
            "   temps solver: " + solveMs.ToString("F3") + " ms");
    }

    [ContextMenu("Compara gradients")]
    void CompareGradients()
    {
        if (solver == null) { Debug.LogWarning("Prem Play primer."); return; }
        float err = solver.CompareGradients(theta, target.Pos());
        Debug.Log("Gradient analitic vs numeric -> error maxim: " + err);
    }

    [ContextMenu("Reinicia (tentacle recte)")]
    void ResetPose()
    {
        if (theta == null) return;
        for (int k = 0; k < theta.Length; k++) theta[k] = 0.0f;
        solver.ResetOptimizer();
    }
}