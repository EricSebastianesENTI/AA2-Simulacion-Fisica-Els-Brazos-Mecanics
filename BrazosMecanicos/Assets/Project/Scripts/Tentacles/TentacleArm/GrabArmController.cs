using UnityEngine;

// Controlador d'un brac-pinca: detecta l'objectiu (Grabbable), el persegueix, l'agafa,
// el porta davant del Dr. Octopus i, passat un temps, el deixa anar.
//
// Cada frame:
//   1) calcula els punts que necessita la maquina d'estats (on agafar, repos, captura)
//   2) GrabStateMachine decideix l'estat, el punt desitjat i que fa la pinca
//   3) TargetTracker suavitza el punt (molla + prediccio)  ->  TentacleArm.Step (IK)
//   4) ordres a la pinca (TentacleGripper) i al Grabbable (enganxar / deixar anar)
//
// COM AGAFA: la punta no va al centre de l'objectiu, sino a un punt d'aproximacio
// separat (radi + GraspStandoff) per la banda de la base del brac, i amb la punta
// encarada cap al centre. Aixi els dits es poden tancar al voltant.
[RequireComponent(typeof(TentacleArm))]
public class GrabArmController : MonoBehaviour
{
    [Header("Referencies (s'omplen soles si es deixen buides)")]
    public Grabbable target;
    public Transform body;          // per defecte, el pare d'aquest GameObject

    [Header("Punts (en coordenades locals del cos)")]
    [Tooltip("Desplacament sobre el punt d'agafada: p. ex. un brac al tors i l'altre a les cames.")]
    public Vector3 aimOffset = Vector3.zero;
    [Tooltip("On porta l'Home Aranya un cop agafat.")]
    public Vector3 holdPointLocal = new Vector3(0.0f, 1.2f, 1.6f);
    [Tooltip("Reposo: punto entre la base (0) y la punta en la pose de reposo del brazo (1).")]
    public float restBlend = 0.8f;
    public float swayAmplitude = 0.15f;  // repos: balanceig suau (sembla viu)
    public float swaySpeed = 1.3f;

    [Header("Maquina d'estats")]
    public float enterMargin = 0.3f;
    public float exitMargin = 0.3f;
    public float grabDistance = 0.15f;
    public float escapeDistance = 0.8f;
    public float holdTime = 4.0f;
    public float cooldownTime = 2.0f;
    public bool allowAssist = true;

    [Header("Seguiment")]
    public float stiffness = 12.0f;
    public float maxSpeed = 6.0f;
    public float holdStiffness = 4.0f;    // mes lent quan el porta (retraccio)
    public float holdMaxSpeed = 2.5f;
    [Tooltip("Margen de captura (m): al cerrar, basta que un dedo pase a esta distancia de la superficie. " +
             "Luego el objetivo se encaja en la pinza y los dedos se cierran del todo.")]
    public float catchTolerance = 0.1f;
    [Tooltip("Prediccion (s) al cerrar la pinza sobre un objetivo que se mueve.")]
    public float closeLookahead = 0.08f;

    public GrabStateMachine.State State { get { return sm != null ? sm.CurrentState : GrabStateMachine.State.Idle; } }

    private TentacleArm arm;
    private IGripper gripper;          // TentacleGripper (procedural) o ModelGripper (modelo 3D)
    private GrabStateMachine sm;
    private TargetTracker tracker;
    private float time = 0.0f;

    void Start()
    {
        arm = GetComponent<TentacleArm>();
        gripper = GetComponent<IGripper>();
        if (body == null) body = transform.parent;
        if (target == null) target = FindFirstObjectByType<Grabbable>();

        sm = new GrabStateMachine();
        tracker = new TargetTracker();
        tracker.Reset(arm.TipPosition);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0.0f) return;
        time += dt;

        MyQuaternion bodyRot = body != null ? body.Rot() : MyQuaternion.IdentityQuaternion();
        MyVector3 bodyPos = body != null ? body.Pos() : arm.BasePosition;
        MyVector3 basePos = arm.BasePosition;
        MyVector3 restTip = arm.RestTipPosition;           // punta en la pose de reposo
        MyVector3 baseDir = (restTip - basePos).Normalized();

        // ---------- 1) Punts ----------
        float gripRadius = target != null ? target.gripRadius : 0.15f;
        float standoff = gripper != null ? gripper.GraspStandoff : 0.2f;

        MyVector3 gripCenter = (target != null ? target.GripCenter : basePos) + bodyRot * aimOffset.ToMy();
        MyVector3 approachDir = (basePos - gripCenter).Normalized();
        if (approachDir.Magnitude() < 0.5f) approachDir = -baseDir;

        // Apuntar con la PINZA: la palma debe mirar al centro (-approachDir).
        // tipRotWanted = orientacion de la punta que consigue eso (girando lo minimo);
        // aimPoint = donde debe estar la punta para que el centro de agarre caiga en gripCenter.
        MyQuaternion tipRot = arm.TipRotation;
        MyVector3 axisLocal = gripper != null ? gripper.PalmAxisLocal : MyVector3.Up;
        MyVector3 offsetLocal = gripper != null ? gripper.GraspOffsetLocal(gripRadius)
                                                : MyVector3.Up * (gripRadius + standoff);
        MyQuaternion tipRotWanted = MyQuaternion.NormalizeSafe(
            MyQuaternion.FromToRotation(tipRot * axisLocal, -approachDir) * tipRot);
        MyVector3 aimPoint = gripCenter - tipRotWanted * offsetLocal;
        MyVector3 tipDirWanted = tipRotWanted * MyVector3.Up;

        MyVector3 right = bodyRot * MyVector3.Right;
        MyVector3 restPoint = basePos + (restTip - basePos) * restBlend
                            + right * (swayAmplitude * MyMath.Sin(time * swaySpeed + basePos.x));

        MyVector3 holdPoint = bodyPos + bodyRot * holdPointLocal.ToMy();

        // ---------- 2) Maquina d'estats ----------
        ApplySettings();

        GrabStateMachine.Input inp = new GrabStateMachine.Input();
        inp.basePosition = basePos;
        inp.tipPosition = arm.TipPosition;
        inp.maxReach = arm.MaxReach;
        inp.aimPoint = aimPoint;
        inp.restPoint = restPoint;
        inp.holdPoint = holdPoint;
        inp.targetAvailable = target != null && (target.CanBeGrabbed || target.IsHeld);
        inp.targetHeld = target != null && target.IsHeld;
        inp.heldByMe = target != null && target.Holder == arm;
        inp.gripperClosed = gripper == null || gripper.IsClosed;
        inp.fingersInContact = gripper != null ? gripper.FingersInContact : 3;

        GrabStateMachine.Output o = sm.Update(inp, dt);

        if (o.attach)
        {
            MyVector3? center = null;
            if (gripper != null) center = gripper.GraspCenter(gripRadius);
            if (!target.Attach(arm, center)) sm.ForceState(GrabStateMachine.State.Assist);
        }
        if (o.release) target.Release();

        // ---------- 3) Moviment ----------
        bool holding = sm.CurrentState == GrabStateMachine.State.Hold;
        tracker.stiffness = holding ? holdStiffness : stiffness;
        tracker.maxSpeed = holding ? holdMaxSpeed : maxSpeed;

        // Encarar la pinca cap a l'objectiu quan l'esta perseguint o agafant
        GrabStateMachine.State st = sm.CurrentState;
        if (st == GrabStateMachine.State.Track || st == GrabStateMachine.State.Closing || st == GrabStateMachine.State.Assist)
            arm.SetTipDirectionGoal(tipDirWanted);
        else
            arm.ClearTipDirectionGoal();

        // El muelle suaviza, pero va algo retrasado. Para cerrar la pinza la punta tiene
        // que estar justo en el punto de agarre: en Closing/Assist vamos directos (ya estamos
        // a menos de grabDistance, asi que no hay salto) con un poco de prediccion.
        MyVector3 goal = tracker.Update(o.desired, arm.TipPosition, dt);
        if (st == GrabStateMachine.State.Closing || st == GrabStateMachine.State.Assist)
            goal = o.desired + tracker.TargetVelocity * closeLookahead;
        arm.Step(goal, dt);

        // ---------- 4) Pinca ----------
        if (gripper != null)
        {
            switch (o.grip)
            {
                case GrabStateMachine.GripCommand.Relax: gripper.SetOpenness(0.35f); break;
                case GrabStateMachine.GripCommand.Open: gripper.SetOpenness(1.0f); break;
                case GrabStateMachine.GripCommand.Close:
                    // Mientras cierra (aun no lo tiene) con margen de captura; ya agarrado, ajustado
                    bool catching = sm.CurrentState == GrabStateMachine.State.Closing;
                    gripper.CloseAround(gripCenter, catching ? gripRadius + catchTolerance : gripRadius);
                    break;
            }
        }
    }

    void ApplySettings()
    {
        sm.enterMargin = enterMargin;
        sm.exitMargin = exitMargin;
        sm.grabDistance = grabDistance;
        sm.escapeDistance = escapeDistance;
        sm.holdTime = holdTime;
        sm.cooldownTime = cooldownTime;
        sm.allowAssist = allowAssist;
    }

    void OnDrawGizmosSelected()
    {
        if (body == null) return;
        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(body.TransformPoint(holdPointLocal), 0.2f);
    }
}