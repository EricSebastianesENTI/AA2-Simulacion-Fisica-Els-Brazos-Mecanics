using UnityEngine;

// Prova del PAS 4: seguiment suau d'un objectiu mobil.
//
//   objectiu real ──► TargetTracker (prediccio + molla) ──► proxy ──► GradientIKSolver ──► brac
//
// US:
//  1. GameObject buit = base del tentacle. Posa-hi aquest script i prem Play.
//  2. "targetMode":
//       Manual  -> arrossega l'esfera vermella a la vista Scene
//       Orbit   -> l'objectiu fa cercles
//       Chaotic -> cercles + salts aleatoris + de tant en tant fora d'abast
//  3. Activa/desactiva cada millora per veure (i mesurar) que aporta:
//       useSpeedLimit, useSpring, usePrediction, useTelescope
//  4. A la vista Scene: cian = proxy, magenta = punt predit, groc = punta -> objectiu real.
public class TentacleTrackingTest : MonoBehaviour
{
    public enum TargetMode { Manual, Orbit, Chaotic }

    [Header("Objectiu")]
    public Transform target;
    public TargetMode targetMode = TargetMode.Chaotic;
    public float orbitRadius = 2.0f;
    public float orbitHeight = 0.0f;     // respecte de la base
    public float orbitSpeed = 1.0f;      // rad/s
    public float jumpInterval = 2.5f;    // s (Chaotic)
    public float jumpSize = 1.5f;        // m (Chaotic)
    [Range(0, 1)] public float outOfReachChance = 0.2f;

    [Header("Millores del pas 4")]
    public bool useSpeedLimit = true;
    public float maxAngularSpeedDeg = 180.0f;
    public bool useSpring = true;
    public float springStiffness = 12.0f;
    public float maxTipSpeed = 6.0f;
    public bool usePrediction = true;
    public float maxLookahead = 0.5f;
    public bool useTelescope = true;
    public float minExtension = 0.6f;
    public float maxExtension = 1.6f;
    public float extensionWeight = 0.5f;

    [Header("Cadena i solver")]
    public int segmentCount = 6;
    public float segmentLength = 0.6f;
    public GradientIKSolver.Method method = GradientIKSolver.Method.Adam;
    public float learningRate = 0.02f;
    public int iterationsPerFrame = 20;
    public float maxBendDeg = 60.0f;
    public float smoothWeight = 0.05f;
    public float restWeight = 0.002f;
    public bool useFloor = true;
    public float floorY = 0.0f;

    [Header("Visual")]
    public float baseThickness = 0.25f;
    public float tipThickness = 0.08f;
    public Color segmentColor = new Color(0.35f, 0.38f, 0.42f);
    public Color jointColor = new Color(0.85f, 0.65f, 0.15f);
    public bool showProxy = true;
    public bool showStats = true;

    private TentacleChain chain;
    private GradientIKSolver solver;
    private TargetTracker tracker;
    private TentacleVisual visual;

    private float[] theta;
    private float[] thetaFrameStart;
    private MyVector3[] positions;
    private MyQuaternion[] rotations;

    private Transform proxyVisual;
    private float lastMaxBend = -1.0f;

    // Moviment de l'objectiu
    private float modeTime = 0.0f;
    private float nextJump = 0.0f;
    private MyVector3 jumpOffset = MyVector3.Zero;

    // Estadistiques (finestra d'1 segon)
    private MyVector3 lastTip;
    private float statTimer = 0.0f;
    private float winMaxAngular = 0.0f, winMaxTipSpeed = 0.0f;
    private float shownMaxAngular = 0.0f, shownMaxTipSpeed = 0.0f;

    void Start()
    {
        chain = new TentacleChain(segmentCount, segmentLength);
        chain.basePosition = transform.Pos();
        chain.baseRotation = transform.Rot();

        solver = new GradientIKSolver(chain);
        tracker = new TargetTracker();

        theta = chain.CreateParameters();
        thetaFrameStart = chain.CreateParameters();
        positions = new MyVector3[segmentCount + 1];
        rotations = new MyQuaternion[segmentCount];

        visual = new TentacleVisual(name + "_Visual", segmentCount,
                                    baseThickness, tipThickness, segmentColor, jointColor);

        if (target == null) target = CreateSphere("IK_Target", 0.3f, Color.red);
        if (showProxy) proxyVisual = CreateSphere("IK_Proxy", 0.12f, Color.cyan);

        lastTip = chain.EndEffector(theta);
        tracker.Reset(lastTip);
    }

    Transform CreateSphere(string objName, float size, Color color)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = objName;
        Destroy(go.GetComponent<Collider>());
        go.transform.localScale = Vector3.one * size;
        go.transform.position = transform.position + new Vector3(1.5f, 1.0f, 1.0f);
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        Material mat = new Material(sh);
        mat.color = color;
        go.GetComponent<Renderer>().material = mat;
        return go.transform;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0.0f) return;

        MoveTarget(dt);

        chain.basePosition = transform.Pos();
        chain.baseRotation = transform.Rot();
        ApplySettings();

        System.Array.Copy(theta, thetaFrameStart, theta.Length);

        // 1) On apuntem: objectiu real -> proxy
        MyVector3 goal = tracker.Update(target.Pos(), lastTip, dt);

        // 2) Com ens movem: IK cap al proxy
        solver.Solve(theta, goal, dt);

        // 3) Dibuixar
        chain.ComputeFK(theta, positions, rotations);
        visual.Update(positions, rotations, chain);
        if (proxyVisual != null) proxyVisual.SetPos(goal);

        UpdateStats(dt);
    }

    void ApplySettings()
    {
        solver.method = method;
        solver.learningRate = learningRate;
        solver.maxIterations = iterationsPerFrame;
        solver.smoothWeight = smoothWeight;
        solver.restWeight = restWeight;
        solver.useFloor = useFloor;
        solver.floorY = floorY;
        solver.maxAngularSpeed = useSpeedLimit ? maxAngularSpeedDeg * MyMath.Deg2Rad : 0.0f;

        solver.optimizeExtension = useTelescope;
        solver.minExtension = minExtension;
        solver.maxExtension = maxExtension;
        solver.extensionWeight = extensionWeight;
        if (!useTelescope) chain.extension = 1.0f;

        if (maxBendDeg != lastMaxBend)
        {
            solver.SetUniformLimits(maxBendDeg);
            lastMaxBend = maxBendDeg;
        }

        tracker.useSpring = useSpring;
        tracker.stiffness = springStiffness;
        tracker.maxSpeed = maxTipSpeed;
        tracker.usePrediction = usePrediction;
        tracker.maxLookahead = maxLookahead;
    }

    // ---------------- Moviment de l'objectiu ----------------

    void MoveTarget(float dt)
    {
        if (targetMode == TargetMode.Manual) return;

        modeTime += dt;
        MyVector3 c = transform.Pos();
        float a = modeTime * orbitSpeed;
        MyVector3 orbit = new MyVector3(c.x + orbitRadius * MyMath.Cos(a),
                                        c.y + orbitHeight + 0.5f * MyMath.Sin(2.0f * a),
                                        c.z + orbitRadius * MyMath.Sin(a));

        if (targetMode == TargetMode.Chaotic && modeTime >= nextJump)
        {
            nextJump = modeTime + jumpInterval;
            if (Random.value < outOfReachChance)
            {
                // Molt lluny: el brac s'ha d'estirar al maxim
                float reach = chain.RestLength() * maxExtension;
                jumpOffset = new MyVector3(reach * 0.8f, 0.0f, 0.0f);
            }
            else
            {
                jumpOffset = new MyVector3(Random.Range(-jumpSize, jumpSize),
                                           Random.Range(-0.5f * jumpSize, 0.5f * jumpSize),
                                           Random.Range(-jumpSize, jumpSize));
            }
        }
        if (targetMode == TargetMode.Orbit) jumpOffset = MyVector3.Zero;

        target.SetPos(orbit + jumpOffset);
    }

    // ---------------- Estadistiques ----------------

    void UpdateStats(float dt)
    {
        MyVector3 tip = positions[segmentCount];

        float maxDTheta = 0.0f;
        for (int k = 0; k < theta.Length; k++)
            maxDTheta = MyMath.Max(maxDTheta, MyMath.Abs(theta[k] - thetaFrameStart[k]));

        winMaxAngular = MyMath.Max(winMaxAngular, maxDTheta / dt * MyMath.Rad2Deg);
        winMaxTipSpeed = MyMath.Max(winMaxTipSpeed, MyVector3.Distance(tip, lastTip) / dt);
        lastTip = tip;

        statTimer += dt;
        if (statTimer >= 1.0f)
        {
            shownMaxAngular = winMaxAngular;
            shownMaxTipSpeed = winMaxTipSpeed;
            winMaxAngular = 0.0f;
            winMaxTipSpeed = 0.0f;
            statTimer = 0.0f;
        }
    }

    void OnGUI()
    {
        if (!showStats || solver == null) return;
        float dReal = MyVector3.Distance(positions[segmentCount], target.Pos());
        GUI.Label(new Rect(10, 10, 500, 22), "Punta -> objectiu real: " + dReal.ToString("F3") +
                  " m    punta -> proxy: " + solver.LastDistance.ToString("F3") + " m");
        GUI.Label(new Rect(10, 30, 500, 22), "Vel. angular max (1 s): " + shownMaxAngular.ToString("F0") +
                  " graus/s    vel. punta max: " + shownMaxTipSpeed.ToString("F1") + " m/s");
        GUI.Label(new Rect(10, 50, 500, 22), "Extensio s: " + chain.extension.ToString("F2") +
                  "    iteracions: " + solver.LastIterations + "/" + iterationsPerFrame);
    }

    void OnDrawGizmos()
    {
        if (positions == null || target == null || tracker == null) return;

        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(positions[segmentCount].ToUnity(), target.position);

        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(tracker.Position.ToUnity(), 0.1f);

        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(tracker.PredictedTarget.ToUnity(), 0.15f);
        Gizmos.DrawLine(target.position, tracker.PredictedTarget.ToUnity());

        Gizmos.color = new Color(0, 1, 1, 0.15f);
        Gizmos.DrawWireSphere(transform.position, chain.RestLength() * (useTelescope ? maxExtension : 1.0f));
    }

    [ContextMenu("Reinicia (tentacle recte)")]
    void ResetPose()
    {
        if (theta == null) return;
        for (int k = 0; k < theta.Length; k++) theta[k] = 0.0f;
        chain.extension = 1.0f;
        solver.ResetOptimizer();
        lastTip = chain.EndEffector(theta);
        tracker.Reset(lastTip);
    }
}