using UnityEngine;

// Un brac del Dr. Octopus: TentacleChain + GradientIKSolver + TentacleVisual.
//
// - La BASE es aquest GameObject: posicio i rotacio (el segment en repos apunta en el seu +Y).
//   Si el fas fill del cos, el brac segueix el cos automaticament.
// - El brac NO decideix on anar. Un controlador (pinca, cama...) li diu cada frame:
//       arm.Step(objectiu, Time.deltaTime);
// - Si ningu l'ha mogut en aquest frame i hi ha un debugTarget, s'hi mou sol (per provar-lo).
//
// Es el mateix component per a les cames i per a les pinces: nomes canvien els settings.
public class TentacleArm : MonoBehaviour
{
    public enum ArmRole { Grab, Leg }

    [Header("Rol i parametres")]
    public ArmRole role = ArmRole.Grab;
    public TentacleArmSettings settings = TentacleArmSettings.Grab();

    [Header("Prova (opcional)")]
    public Transform debugTarget;

    [Header("Visual")]
    public float baseThickness = 0.25f;
    public float tipThickness = 0.08f;
    public Color segmentColor = new Color(0.35f, 0.38f, 0.42f);
    public Color jointColor = new Color(0.85f, 0.65f, 0.15f);

    // ---------------- Lectura des dels controladors ----------------
    public TentacleChain Chain { get { EnsureInit(); return chain; } }
    public MyVector3 BasePosition { get { return transform.Pos(); } }
    public MyVector3 TipPosition { get { EnsureInit(); return positions[chain.segmentCount]; } }
    public MyQuaternion TipRotation { get { EnsureInit(); return rotations[chain.segmentCount - 1]; } }
    public MyVector3 TipDirection { get { return TipRotation * MyVector3.Up; } }
    public float Extension { get { EnsureInit(); return chain.extension; } }
    public float LastDistance { get { return solver != null ? solver.LastDistance : 0.0f; } }
    public MyVector3[] Positions { get { EnsureInit(); return positions; } }

    // Abast maxim (amb el telescopi al maxim si esta activat).
    public float MaxReach
    {
        get
        {
            EnsureInit();
            return chain.RestLength() * (settings.useTelescope ? settings.maxExtension : 1.0f);
        }
    }

    public bool IsReachable(MyVector3 point, float margin = 0.0f)
    {
        return MyVector3.Distance(BasePosition, point) <= MaxReach - margin;
    }

    // ---------------- Estat ----------------
    private TentacleChain chain;
    private GradientIKSolver solver;
    private TentacleVisual visual;
    private float[] theta;
    private MyVector3[] positions;
    private MyQuaternion[] rotations;
    private float lastMaxBend = -1.0f;
    private int lastStepFrame = -1;

    // Es crea "tard" (i no a Awake) perque qui fa AddComponent pugui
    // canviar els settings abans que es construeixi la cadena.
    void EnsureInit()
    {
        if (chain != null) return;

        chain = new TentacleChain(settings.segmentCount, settings.segmentLength);
        solver = new GradientIKSolver(chain);
        theta = chain.CreateParameters();
        positions = new MyVector3[settings.segmentCount + 1];
        rotations = new MyQuaternion[settings.segmentCount];

        visual = new TentacleVisual(name + "_Visual", settings.segmentCount,
                                    baseThickness, tipThickness, segmentColor, jointColor);

        chain.basePosition = transform.Pos();
        chain.baseRotation = transform.Rot();
        chain.ComputeFK(theta, positions, rotations);
        visual.Update(positions, rotations, chain);
    }

    void Start() { EnsureInit(); }

    // ------------------------------------------------------------------
    // Un pas d'IK cap a "goal". Cridar-ho una vegada per frame des d'un controlador.
    // ------------------------------------------------------------------
    public void Step(MyVector3 goal, float dt)
    {
        EnsureInit();

        chain.basePosition = transform.Pos();
        chain.baseRotation = transform.Rot();
        settings.ApplyTo(solver, chain, ref lastMaxBend);

        solver.Solve(theta, goal, dt);

        chain.ComputeFK(theta, positions, rotations);
        visual.Update(positions, rotations, chain);

        lastStepFrame = Time.frameCount;
    }

    // Si cap controlador ha cridat Step aquest frame, el brac es mou sol cap al debugTarget
    // o, si no n'hi ha, nomes es redibuixa (aixi segueix la base si el cos es mou).
    void LateUpdate()
    {
        if (lastStepFrame == Time.frameCount) return;

        if (debugTarget != null)
        {
            Step(debugTarget.Pos(), Time.deltaTime);
        }
        else
        {
            EnsureInit();
            chain.basePosition = transform.Pos();
            chain.baseRotation = transform.Rot();
            chain.ComputeFK(theta, positions, rotations);
            visual.Update(positions, rotations, chain);
        }
    }

    [ContextMenu("Reinicia (tentacle recte)")]
    public void ResetPose()
    {
        EnsureInit();
        for (int k = 0; k < theta.Length; k++) theta[k] = 0.0f;
        chain.extension = 1.0f;
        solver.ResetOptimizer();
    }

    [ContextMenu("Aplica preset: pinca")]
    void PresetGrab() { role = ArmRole.Grab; settings = TentacleArmSettings.Grab(); }

    [ContextMenu("Aplica preset: cama")]
    void PresetLeg() { role = ArmRole.Leg; settings = TentacleArmSettings.Leg(); }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0, 1, 1, 0.15f);
        Gizmos.DrawWireSphere(transform.position, chain != null ? MaxReach
                             : settings.segmentCount * settings.segmentLength * settings.maxExtension);
    }
}