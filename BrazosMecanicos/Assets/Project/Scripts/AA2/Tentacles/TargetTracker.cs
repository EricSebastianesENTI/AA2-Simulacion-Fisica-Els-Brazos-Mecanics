// Decideix CAP ON apunta un brac: transforma la posicio real de l'objectiu
// (l'Home Aranya) en el punt que es passa al GradientIKSolver.  C# pur.
//
// 1) PREDICCIO
//    Velocitat de l'objectiu estimada per diferencies finites i filtrada
//    (filtre exponencial) perque els sorolls i salts no la facin bogejar:
//        v_raw = (p - p_anterior) / dt
//        vS   += (v_raw - vS) * (1 - e^(-dt / velocityFilterTime))
//    Si v_raw es absurda (teletransport) la velocitat es posa a 0.
//    Punt predit:   objectiu = p + vS * tau,   tau = clamp(distancia_punta / maxSpeed, 0, maxLookahead)
//    (de lluny anticipa mes; de prop gairebe gens, perque el toqui de veritat)
//
// 2) OBJECTIU INTERMEDI (proxy) AMB MOLLA CRITICAMENT AMORTIDA
//        a  = w^2 (objectiu - x) - 2 w v
//        v += a dt          (limitant |v| <= maxSpeed)
//        x += v dt
//    Arriba a l'objectiu sense oscil.lar, accelerant i frenant suaument
//    (mateixa idea que Mathf.SmoothDamp de Unity).
public class TargetTracker
{
    // ---------------- Parametres ----------------
    public bool useSpring = true;
    public float stiffness = 12.0f;           // w (1/s): com mes gran, mes rapid reacciona
    public float maxSpeed = 6.0f;             // m/s: velocitat maxima del proxy

    public bool usePrediction = true;
    public float maxLookahead = 0.5f;         // s
    public bool compensateSpringLag = true;   // afegeix 2/w a l'anticipacio (vegeu a sota)
    public float velocityFilterTime = 0.1f;   // s: constant de temps del filtre de velocitat
    public float teleportSpeed = 30.0f;       // m/s: per sobre d'aixo es considera un teletransport

    // ---------------- Sortides ----------------
    public MyVector3 Position { get; private set; }         // proxy: el que es passa al solver
    public MyVector3 Velocity { get; private set; }         // velocitat del proxy
    public MyVector3 TargetVelocity { get; private set; }   // velocitat estimada de l'objectiu
    public MyVector3 PredictedTarget { get; private set; }  // on creiem que sera l'objectiu

    private MyVector3 lastTargetPos;
    private bool initialized = false;

    // Col.loca el proxy en un punt (p. ex. la punta del brac) sense velocitat.
    public void Reset(MyVector3 position)
    {
        Position = position;
        Velocity = MyVector3.Zero;
        TargetVelocity = MyVector3.Zero;
        PredictedTarget = position;
        initialized = false;
    }

    // targetPos: posicio real de l'objectiu.  tipPos: punta actual del brac.
    // Retorna el punt que s'ha de passar al solver.
    public MyVector3 Update(MyVector3 targetPos, MyVector3 tipPos, float dt)
    {
        if (dt <= 0.0f) return Position;

        // ---------- 1) Estimacio de velocitat ----------
        if (!initialized)
        {
            lastTargetPos = targetPos;
            TargetVelocity = MyVector3.Zero;
            initialized = true;
        }
        else
        {
            MyVector3 raw = (targetPos - lastTargetPos) / dt;
            if (raw.Magnitude() > teleportSpeed)
            {
                TargetVelocity = MyVector3.Zero;   // salt brusc: no el fem servir per predir
            }
            else
            {
                float a = 1.0f - (float)System.Math.Exp(-dt / velocityFilterTime);
                TargetVelocity = TargetVelocity + (raw - TargetVelocity) * a;
            }
            lastTargetPos = targetPos;
        }

        // ---------- 2) Prediccio ----------
        if (usePrediction)
        {
            float tau = MyMath.Clamp(MyVector3.Distance(tipPos, targetPos) / maxSpeed, 0.0f, maxLookahead);

            // Una molla criticament amortida que persegueix un punt que es mou a velocitat
            // constant v hi va sempre 2v/w per darrere. Si apuntem 2/w segons endavant,
            // aquest retard es cancel.la.
            if (useSpring && compensateSpringLag) tau += 2.0f / stiffness;
            PredictedTarget = targetPos + TargetVelocity * tau;
        }
        else
        {
            PredictedTarget = targetPos;
        }

        // ---------- 3) Molla criticament amortida ----------
        if (!useSpring)
        {
            Position = PredictedTarget;
            Velocity = MyVector3.Zero;
            return Position;
        }

        // Subpassos de com a molt 1/120 s: l'Euler semi-implicit es estable
        // encara que hi hagi un frame lent.
        int substeps = (int)System.Math.Ceiling(dt / (1.0f / 120.0f));
        float h = dt / substeps;
        MyVector3 x = Position;
        MyVector3 vel = Velocity;

        for (int i = 0; i < substeps; i++)
        {
            MyVector3 acc = (PredictedTarget - x) * (stiffness * stiffness) - vel * (2.0f * stiffness);
            vel = vel + acc * h;

            float speed = vel.Magnitude();
            if (speed > maxSpeed) vel = vel * (maxSpeed / speed);

            x = x + vel * h;
        }

        Position = x;
        Velocity = vel;
        return Position;
    }
}