
public class GrabStateMachine
{
    public enum State { Idle, Track, Closing, Hold, Assist, Cooldown }
    public enum GripCommand { Relax, Open, Close }

    // ---------------- Parametros ----------------
    public float enterMargin = 0.3f;     // m
    public float exitMargin = 0.3f;      // m
    public float grabDistance = 0.15f;   // m: punta -> punto de agarre para empezar a cerrar
    public float escapeDistance = 0.8f;  // m: si se aleja mas mientras cerramos, volvemos a TRACK
    public float closingTimeout = 1.0f;  // s
    public float holdTime = 4.0f;        // s (<= 0 = no lo suelta nunca)
    public float cooldownTime = 2.0f;    // s
    public bool allowAssist = true;      // un segundo brazo puede agarrarlo también
    public int minFingersInContact = 1;  // para dar el agarre por bueno (si no, ha cerrado en el aire)
    public float retryDelay = 0.35f;     // s en TRACK tras cerrar en el aire (la pinza se reabre)

    private bool justFailed = false;

    // ---------------- Entradas / salidas ----------------
    public struct Input
    {
        public MyVector3 basePosition;   // base del brazo
        public MyVector3 tipPosition;    // punta actual
        public float maxReach;           // alcanze maximo del brazo
        public MyVector3 aimPoint;       // donde ha de ir la punta
        public MyVector3 restPoint;      // donde va la punta en reposo
        public MyVector3 holdPoint;      // donde lleva a el objetivo una vez agarrado
        public bool targetAvailable;     // existe y se puede coger (no esta en cooldown)
        public bool targetHeld;          // algun brazo lo aguanta
        public bool heldByMe;            // lo aguanta ESTE brazo
        public bool gripperClosed;       // la pinza ya se ha cerrado (o toca el objetivo)
        public int fingersInContact;     // dedos que tocan el objetivo
    }

    public struct Output
    {
        public MyVector3 desired;        // punto hacia donde ha de ir la punta (antes del TargetTracker)
        public GripCommand grip;
        public bool attach;              // enganchar a el objetivo a este brazo
        public bool release;             // dejar ir al objetivo
    }

    public State CurrentState { get; private set; }
    public float TimeInState { get; private set; }

    public GrabStateMachine() { CurrentState = State.Idle; }

    public void ForceState(State s) { CurrentState = s; TimeInState = 0.0f; }

    public Output Update(Input inp, float dt)
    {
        TimeInState += dt;

        Output o = new Output();
        o.desired = inp.restPoint;
        o.grip = GripCommand.Relax;

        float baseDist = MyVector3.Distance(inp.basePosition, inp.aimPoint);
        float tipDist = MyVector3.Distance(inp.tipPosition, inp.aimPoint);
        bool enterReach = baseDist < inp.maxReach - enterMargin;
        bool leftReach = baseDist > inp.maxReach + exitMargin;
        bool canChase = inp.targetAvailable && (!inp.targetHeld || allowAssist);

        switch (CurrentState)
        {
            case State.Idle:
                if (canChase && enterReach) Go(State.Track);
                break;

            case State.Track:
                o.desired = inp.aimPoint;
                o.grip = GripCommand.Open;
                if (!canChase || leftReach) Go(State.Idle);
                else if (tipDist < grabDistance && (!justFailed || TimeInState > retryDelay))
                {
                    justFailed = false;
                    Go(State.Closing);
                }
                break;

            case State.Closing:
                o.desired = inp.aimPoint;
                o.grip = GripCommand.Close;
                if (tipDist > escapeDistance || (TimeInState > closingTimeout && !inp.gripperClosed))
                {
                    Go(State.Track);                    // se'ns ha escapat
                    o.grip = GripCommand.Open;
                }
                else if (inp.gripperClosed)
                {
                    if (inp.fingersInContact < minFingersInContact)
                    {
                        justFailed = true;
                        Go(State.Track);                // se ha cerrado en el aire: abrir y seguir
                        o.grip = GripCommand.Open;
                    }
                    else if (!inp.targetHeld) { o.attach = true; Go(State.Hold); }
                    else Go(State.Assist);
                }
                break;

            case State.Hold:
                o.desired = inp.holdPoint;
                o.grip = GripCommand.Close;
                if (!inp.heldByMe) Go(State.Cooldown);
                else if (holdTime > 0.0f && TimeInState > holdTime)
                {
                    o.release = true;
                    Go(State.Cooldown);
                }
                break;

            case State.Assist:
                o.desired = inp.aimPoint;
                o.grip = GripCommand.Close;
                if (!inp.targetHeld) Go(State.Cooldown);
                break;

            case State.Cooldown:
                o.grip = (TimeInState < 0.5f) ? GripCommand.Open : GripCommand.Relax;
                if (TimeInState > cooldownTime) Go(State.Idle);
                break;
        }
        return o;
    }

    void Go(State s)
    {
        CurrentState = s;
        TimeInState = 0.0f;
    }
}