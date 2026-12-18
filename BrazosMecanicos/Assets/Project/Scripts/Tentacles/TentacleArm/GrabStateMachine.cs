// Maquina d'estats d'un brac-pinca.  C# pur (no sap res de Unity).
//
//            objectiu a l'abast                      punta a prop
//   IDLE ───────────────────────────► TRACK ─────────────────────────► CLOSING
//    ▲  ◄─────────────────────────────  │  ◄──────────────────────────  │
//    │        surt de l'abast           │  s'escapa / tanca a l'aire    │ pinca tancada TOCANT-LO
//    │                                  │                               ▼
//    │                                  │               ┌─ ningu l'aguantava ─► HOLD ─┐
//    │                                  │               └─ un altre l'aguanta ─► ASSIST┤
//    │                                  │                                             │
//    └──────────── COOLDOWN ◄───────────┴──── s'ha acabat el temps / l'han deixat ───┘
//
//   IDLE     : postura de repos, pinca mig tancada.
//   TRACK    : persegueix l'objectiu, pinca oberta.
//   CLOSING  : la pinca es tanca al voltant de l'objectiu.
//   HOLD     : l'agafa (l'objectiu queda enganxat a la punta) i el porta al punt de captura.
//   ASSIST   : un altre brac ja l'aguanta; aquest tambe l'agafa (per una altra banda).
//   COOLDOWN : ha deixat anar; espera abans de tornar a perseguir.
//
// Histeresi: entra a TRACK si l'objectiu es a (abast - enterMargin) i en surt si
// s'allunya a (abast + exitMargin). Aixi no parpelleja quan es just al limit.
public class GrabStateMachine
{
    public enum State { Idle, Track, Closing, Hold, Assist, Cooldown }
    public enum GripCommand { Relax, Open, Close }

    // ---------------- Parametres ----------------
    public float enterMargin = 0.3f;     // m
    public float exitMargin = 0.3f;      // m
    public float grabDistance = 0.15f;   // m: punta -> punt d'agafada per comencar a tancar
    public float escapeDistance = 0.8f;  // m: si s'allunya mes mentre tanquem, tornem a TRACK
    public float closingTimeout = 1.0f;  // s
    public float holdTime = 4.0f;        // s (<= 0 = no el deixa anar mai)
    public float cooldownTime = 2.0f;    // s
    public bool allowAssist = true;      // un segon brac pot agafar-lo tambe
    public int minFingersInContact = 1;  // para dar el agarre por bueno (si no, ha cerrado en el aire)
    public float retryDelay = 0.35f;     // s en TRACK tras cerrar en el aire (la pinza se reabre)

    private bool justFailed = false;

    // ---------------- Entrades / sortides ----------------
    public struct Input
    {
        public MyVector3 basePosition;   // base del brac
        public MyVector3 tipPosition;    // punta actual
        public float maxReach;           // abast maxim del brac
        public MyVector3 aimPoint;       // on ha d'anar la punta per agafar-lo
        public MyVector3 restPoint;      // on va la punta en repos
        public MyVector3 holdPoint;      // on porta l'objectiu un cop agafat
        public bool targetAvailable;     // existeix i es pot agafar (no esta en cooldown)
        public bool targetHeld;          // algun brac l'aguanta
        public bool heldByMe;            // l'aguanta AQUEST brac
        public bool gripperClosed;       // la pinca ja s'ha tancat (o toca l'objectiu)
        public int fingersInContact;     // dedos que tocan el objetivo
    }

    public struct Output
    {
        public MyVector3 desired;        // punt cap on ha d'anar la punta (abans del TargetTracker)
        public GripCommand grip;
        public bool attach;              // enganxar l'objectiu a aquest brac
        public bool release;             // deixar anar l'objectiu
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