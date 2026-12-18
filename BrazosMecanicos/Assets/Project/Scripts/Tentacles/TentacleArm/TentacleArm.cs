using UnityEngine;

// Un brac del Dr. Octopus: TentacleChain + GradientIKSolver + (visual).
//
// DOS MODES
//  a) Procedural (boneChainRoot buit): la base es aquest GameObject i es dibuixa amb
//     cilindres (TentacleVisual), com fins ara.
//  b) MODELO 3D (boneChainRoot asignado): este GameObject es el nodo "Armature" del brazo
//     y boneChainRoot su primer hueso ("Bone"). Se recorre la cadena de huesos (p. ej. 52),
//     se eligen controlSegments+1 huesos de control para el IK y el resto los sigue
//     (TentacleBoneMapping). Con theta = 0 el brazo queda exactamente en la pose del modelo.
//
// - El brac NO decideix on anar. Un controlador li diu cada frame:  arm.Step(objectiu, dt)
// - El calculo se hace en Step (Update) y los huesos/visual se escriben en LateUpdate,
//   DESPUES del Animator: si el cuerpo tiene animacion, los brazos los sigue mandando el IK.
// - Si ningu l'ha mogut en aquest frame i hi ha un debugTarget, s'hi mou sol (per provar-lo).
public class TentacleArm : MonoBehaviour
{
    public enum ArmRole { Grab, Leg }

    [Header("Rol i parametres")]
    public ArmRole role = ArmRole.Grab;
    public TentacleArmSettings settings = TentacleArmSettings.Grab();

    [Header("Modelo 3D (opcional)")]
    [Tooltip("Primer hueso del brazo en el modelo (p. ej. 'Bone' dentro de 'Armature'). Vacio = modo procedural.")]
    public Transform boneChainRoot;
    [Tooltip("Cuantos segmentos usa el IK (el resto de huesos se interpolan).")]
    public int controlSegments = 6;

    [Header("Prova (opcional)")]
    public Transform debugTarget;

    [Header("Visual (solo modo procedural)")]
    public float baseThickness = 0.25f;
    public float tipThickness = 0.08f;
    public Color segmentColor = new Color(0.35f, 0.38f, 0.42f);
    public Color jointColor = new Color(0.85f, 0.65f, 0.15f);

    // ---------------- Lectura des dels controladors ----------------
    public TentacleChain Chain { get { EnsureInit(); return chain; } }
    public MyVector3 BasePosition { get { return transform.Pos() + transform.Rot() * baseOffset; } }
    public MyQuaternion BaseRotation { get { return transform.Rot(); } }
    public MyVector3 TipPosition { get { EnsureInit(); return positions[chain.segmentCount]; } }
    public MyQuaternion TipRotation { get { EnsureInit(); return rotations[chain.segmentCount - 1]; } }
    public MyVector3 TipDirection { get { return TipRotation * MyVector3.Up; } }
    public float Extension { get { EnsureInit(); return chain.extension; } }
    public float LastDistance { get { return solver != null ? solver.LastDistance : 0.0f; } }
    public MyVector3[] Positions { get { EnsureInit(); return positions; } }
    public bool UsesModelBones { get { return boneChainRoot != null; } }

    // Rotacion de la punta con theta = 0 (pose de reposo) y la base actual.
    // Sirve para colocar cosas pegadas a la punta (p. ej. la pinza del modelo).
    public MyQuaternion RestTipRotation
    {
        get
        {
            EnsureInit();
            UpdateBase();
            chain.ComputeFK(zeroTheta, scratchPositions, restRotations);
            return restRotations[chain.segmentCount - 1];
        }
    }

    // Punta en la pose de reposo (sin telescopio) con la base actual.
    public MyVector3 RestTipPosition
    {
        get
        {
            EnsureInit();
            UpdateBase();
            float ext = chain.extension;
            chain.extension = 1.0f;
            chain.ComputeFK(zeroTheta, scratchPositions);
            chain.extension = ext;
            return scratchPositions[chain.segmentCount];
        }
    }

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
    private float[] zeroTheta;
    private MyVector3[] positions;
    private MyQuaternion[] rotations;
    private MyVector3[] scratchPositions;
    private MyQuaternion[] restRotations;
    private MyVector3 baseOffset = MyVector3.Zero;   // primer hueso respecto de este nodo (ejes del nodo)
    private float lastMaxBend = -1.0f;
    private int lastStepFrame = -1;
    private bool hasTipDirectionGoal = false;
    private MyVector3 tipDirectionGoal = MyVector3.Up;

    // Modo modelo
    private Transform[] bones;
    private TentacleBoneMapping mapping;

    // Demana que la punta apunti en aquesta direccio (p. ex. encarar la pinca a l'objectiu).
    // Es mante fins que es crida ClearTipDirectionGoal().
    public void SetTipDirectionGoal(MyVector3 direction)
    {
        hasTipDirectionGoal = true;
        tipDirectionGoal = direction.Normalized();
    }

    public void ClearTipDirectionGoal() { hasTipDirectionGoal = false; }

    // Es crea "tard" (i no a Awake) perque qui fa AddComponent pugui
    // canviar els settings abans que es construeixi la cadena.
    void EnsureInit()
    {
        if (chain != null) return;

        if (boneChainRoot != null) InitFromModel();
        else InitProcedural();

        solver = new GradientIKSolver(chain);
        theta = chain.CreateParameters();
        zeroTheta = chain.CreateParameters();
        positions = new MyVector3[chain.segmentCount + 1];
        rotations = new MyQuaternion[chain.segmentCount];
        scratchPositions = new MyVector3[chain.segmentCount + 1];
        restRotations = new MyQuaternion[chain.segmentCount];

        UpdateBase();
        chain.ComputeFK(theta, positions, rotations);
    }

    void InitProcedural()
    {
        chain = new TentacleChain(settings.segmentCount, settings.segmentLength);
        baseOffset = MyVector3.Zero;
        visual = new TentacleVisual(name + "_Visual", settings.segmentCount,
                                    baseThickness, tipThickness, segmentColor, jointColor);
    }

    void InitFromModel()
    {
        // Recorremos la cadena: cada hueso tiene un hijo (el siguiente)
        System.Collections.Generic.List<Transform> list = new System.Collections.Generic.List<Transform>();
        Transform t = boneChainRoot;
        while (t != null)
        {
            list.Add(t);
            t = t.childCount > 0 ? t.GetChild(0) : null;
        }
        bones = list.ToArray();

        MyVector3[] restPos = new MyVector3[bones.Length];
        MyQuaternion[] restRot = new MyQuaternion[bones.Length];
        for (int b = 0; b < bones.Length; b++)
        {
            restPos[b] = bones[b].Pos();
            restRot[b] = bones[b].Rot();
        }

        MyQuaternion baseRot = transform.Rot();
        baseOffset = MyQuaternion.Inverse(baseRot) * (restPos[0] - transform.Pos());

        int segs = Mathf.Clamp(controlSegments, 2, bones.Length - 1);
        mapping = new TentacleBoneMapping(restPos, restRot, restPos[0], baseRot, segs);
        chain = TentacleChain.FromPoints(TentacleBoneMapping.ControlPoints(restPos, mapping.controlIndices), baseRot);
    }

    void UpdateBase()
    {
        chain.basePosition = BasePosition;
        chain.baseRotation = transform.Rot();
    }

    void Start() { EnsureInit(); }

    // ------------------------------------------------------------------
    // Un pas d'IK cap a "goal". Cridar-ho una vegada per frame des d'un controlador.
    // ------------------------------------------------------------------
    public void Step(MyVector3 goal, float dt)
    {
        EnsureInit();

        UpdateBase();
        settings.ApplyTo(solver, chain, ref lastMaxBend);
        solver.useTipDirection = hasTipDirectionGoal;
        solver.tipDirection = tipDirectionGoal;

        solver.Solve(theta, goal, dt);
        chain.ComputeFK(theta, positions, rotations);

        lastStepFrame = Time.frameCount;
    }

    // Despues de Update y del Animator: se recalcula la FK con la base actual
    // (por si la animacion ha movido el cuerpo) y se escriben huesos o cilindros.
    void LateUpdate()
    {
        EnsureInit();
        if (lastStepFrame != Time.frameCount && debugTarget != null)
            Step(debugTarget.Pos(), Time.deltaTime);

        UpdateBase();
        chain.ComputeFK(theta, positions, rotations);

        if (mapping != null)
        {
            chain.ComputeFK(zeroTheta, scratchPositions, restRotations);
            mapping.Update(positions, rotations, restRotations, transform.Rot(), chain.extension);
            for (int b = 0; b < bones.Length; b++)
            {
                bones[b].SetPos(mapping.bonePositions[b]);
                bones[b].SetRot(mapping.boneRotations[b]);
            }
        }
        else if (visual != null)
        {
            visual.Update(positions, rotations, chain);
        }
    }

    [ContextMenu("Reinicia (pose de repos)")]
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
        if (chain == null) return;
        Gizmos.color = new Color(0, 1, 1, 0.15f);
        Gizmos.DrawWireSphere(BasePosition.ToUnity(), MaxReach);
        Gizmos.color = Color.yellow;
        for (int i = 0; i <= chain.segmentCount; i++) Gizmos.DrawWireSphere(positions[i].ToUnity(), 0.05f);
    }
}