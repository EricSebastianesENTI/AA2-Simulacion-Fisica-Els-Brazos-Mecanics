using UnityEngine;

public class TentacleArm : MonoBehaviour
{
    public enum ArmRole { Grab, Leg }

    [Header("Rol y parametros")]
    public ArmRole role = ArmRole.Grab;
    public TentacleArmSettings settings = TentacleArmSettings.Grab();

    [Header("Modelo 3D")]
    [Tooltip("Primer hueso del brazo en el modelo (p. ej. 'Bone' dentro de 'Armature'). Vacio = el primer hijo.")]
    public Transform boneChainRoot;
    [Tooltip("Cuantos segmentos usa el IK (el resto de huesos se interpolan).")]
    public int controlSegments = 6;

    [Header("Prueba (opcional)")]
    public Transform debugTarget;

    // ---------------- Lectura desde los controladores ----------------
    public TentacleChain Chain { get { EnsureInit(); return chain; } }
    public MyVector3 BasePosition { get { return transform.Pos() + transform.Rot() * baseOffset; } }
    public MyQuaternion BaseRotation { get { return transform.Rot(); } }
    public MyVector3 TipPosition { get { EnsureInit(); return positions[chain.segmentCount]; } }
    public MyQuaternion TipRotation { get { EnsureInit(); return rotations[chain.segmentCount - 1]; } }
    public MyVector3 TipDirection { get { return TipRotation * MyVector3.Up; } }
    public float Extension { get { EnsureInit(); return chain.telescopeFactor; } }
    public float LastDistance { get { return solver != null ? solver.LastTipDistance : 0.0f; } }
    public MyVector3[] Positions { get { EnsureInit(); return positions; } }

    // Rotacion de la punta con theta = 0 (pose de reposo) y la base actual.
    // Sirve para colocar cosas pegadas a la punta (p. ej. la pinza del modelo).
    public MyQuaternion RestTipRotation
    {
        get
        {
            EnsureInit();
            UpdateBase();
            chain.ComputeForwardKinematics(zeroTheta, scratchPositions, restRotations);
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
            float ext = chain.telescopeFactor;
            chain.telescopeFactor = 1.0f;
            chain.ComputeForwardKinematics(zeroTheta, scratchPositions);
            chain.telescopeFactor = ext;
            return scratchPositions[chain.segmentCount];
        }
    }

    // Alcance maximo (con el telescopio al maximo si esta activado).
    public float MaxReach
    {
        get
        {
            EnsureInit();
            return chain.TotalRestLength() * (settings.useTelescope ? settings.maxExtension : 1.0f);
        }
    }

    public bool IsReachable(MyVector3 point, float margin = 0.0f)
    {
        return MyVector3.Distance(BasePosition, point) <= MaxReach - margin;
    }

    // ---------------- Estado ----------------
    private TentacleChain chain;
    private GradientIKSolver solver;
    private float[] theta;
    private float[] zeroTheta;
    private MyVector3[] positions;
    private MyQuaternion[] rotations;
    private MyVector3[] scratchPositions;
    private MyQuaternion[] restRotations;
    private MyVector3 baseOffset = MyVector3.Zero;   // primer hueso respecto de este nodo (ejes del nodo)
    private float lastMaxJointAngleDeg = -1.0f;
    private int lastStepFrame = -1;
    private bool hasTipDirectionGoal = false;
    private MyVector3 tipDirectionGoal = MyVector3.Up;

    private Transform[] bones;
    private TentacleBoneMapping mapping;

    // Pide que la punta apunte en esta direccion (p. ej. encarar la pinza al objetivo).
    // Se mantiene hasta que se llama ClearTipDirectionGoal().
    public void SetTipDirectionGoal(MyVector3 direction)
    {
        hasTipDirectionGoal = true;
        tipDirectionGoal = direction.Normalized();
    }

    public void ClearTipDirectionGoal() { hasTipDirectionGoal = false; }

    // Se crea "tarde" (y no en Awake) para que quien hace AddComponent pueda
    // cambiar los settings y boneChainRoot antes de que se construya la cadena.
    void EnsureInit()
    {
        if (chain != null) return;

        if (boneChainRoot == null && transform.childCount > 0) boneChainRoot = transform.GetChild(0);
        if (boneChainRoot == null)
        {
            Debug.LogError("TentacleArm '" + name + "': no tiene huesos (asigna boneChainRoot).");
            enabled = false;
            return;
        }

        InitFromModel();

        solver = new GradientIKSolver(chain);
        theta = chain.CreateAngleArray();
        zeroTheta = chain.CreateAngleArray();
        positions = new MyVector3[chain.segmentCount + 1];
        rotations = new MyQuaternion[chain.segmentCount];
        scratchPositions = new MyVector3[chain.segmentCount + 1];
        restRotations = new MyQuaternion[chain.segmentCount];

        UpdateBase();
        chain.ComputeForwardKinematics(theta, positions, rotations);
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
    // Un paso de IK hacia "goal". Llamarlo una vez por frame desde un controlador.
    // ------------------------------------------------------------------
    public void Step(MyVector3 goal, float dt)
    {
        EnsureInit();
        if (chain == null) return;

        UpdateBase();
        settings.ApplyTo(solver, chain, ref lastMaxJointAngleDeg);
        solver.useTipOrientation = hasTipDirectionGoal;
        solver.desiredTipDirection = tipDirectionGoal;

        solver.Solve(theta, goal, dt);
        chain.ComputeForwardKinematics(theta, positions, rotations);

        lastStepFrame = Time.frameCount;
    }

    // Despues de Update y del Animator: se recalcula la FK con la base actual
    // (por si la animacion ha movido el cuerpo) y se escriben los huesos.
    void LateUpdate()
    {
        EnsureInit();
        if (chain == null) return;

        if (lastStepFrame != Time.frameCount && debugTarget != null)
            Step(debugTarget.Pos(), Time.deltaTime);

        UpdateBase();
        chain.ComputeForwardKinematics(theta, positions, rotations);

        chain.ComputeForwardKinematics(zeroTheta, scratchPositions, restRotations);
        mapping.Update(positions, rotations, restRotations, transform.Rot(), chain.telescopeFactor);
        for (int b = 0; b < bones.Length; b++)
        {
            bones[b].SetPos(mapping.bonePositions[b]);
            bones[b].SetRot(mapping.boneRotations[b]);
        }
    }

    [ContextMenu("Reiniciar (pose de reposo)")]
    public void ResetPose()
    {
        EnsureInit();
        if (chain == null) return;
        for (int k = 0; k < theta.Length; k++) theta[k] = 0.0f;
        chain.telescopeFactor = 1.0f;
        solver.ResetOptimizer();
    }

    [ContextMenu("Aplicar preset: pinza")]
    void PresetGrab() { role = ArmRole.Grab; settings = TentacleArmSettings.Grab(); }

    [ContextMenu("Aplicar preset: pata")]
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