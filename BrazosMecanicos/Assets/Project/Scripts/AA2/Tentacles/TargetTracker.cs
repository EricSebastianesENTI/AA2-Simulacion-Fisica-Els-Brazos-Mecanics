public class TargetTracker
{
    // ---------------- Parametros ----------------
    public bool useSpring = true;
    public float stiffness = 12.0f;           // w (1/s): como mas grande, mas rapido reacciona
    public float maxSpeed = 6.0f;             // m/s: velocidad maxima del proxy

    public bool usePrediction = true;
    public float maxLookahead = 0.5f;         // s
    public bool compensateSpringLag = true;   // agrega 2/w a la anticipacion (vegeu a sota)
    public float velocityFilterTime = 0.1f;   // s: constant de temps del filtre de velocitat
    public float teleportSpeed = 30.0f;       // m/s: per sobre d'aixo es considera un teletransport

    // ---------------- Salidas ----------------
    public MyVector3 Position { get; private set; }         // proxy: el que es passa al solver
    public MyVector3 Velocity { get; private set; }         // velocidad del proxy
    public MyVector3 TargetVelocity { get; private set; }   // velocidad estimada del objetivo (para predecir donde estará)
    public MyVector3 PredictedTarget { get; private set; }  // donde creemos que estará el objetivo

    private MyVector3 lastTargetPos;
    private bool initialized = false;

    // Coloca el proxy en un punto (p. ej. la punta del brazo) sin velocidad.
    public void Reset(MyVector3 position)
    {
        Position = position;
        Velocity = MyVector3.Zero;
        TargetVelocity = MyVector3.Zero;
        PredictedTarget = position;
        initialized = false;
    }

    // targetPos: posicion real del objectivo.  tipPos: punta actual del brazo.
    // Devuelve el punto que se ha de pasar al solver.
    public MyVector3 Update(MyVector3 targetPos, MyVector3 tipPos, float dt)
    {
        if (dt <= 0.0f) return Position;

        // Estimacion de velocidad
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
                TargetVelocity = MyVector3.Zero;   // salto brusco
            }
            else
            {
                float a = 1.0f - (float)System.Math.Exp(-dt / velocityFilterTime);
                TargetVelocity = TargetVelocity + (raw - TargetVelocity) * a;
            }
            lastTargetPos = targetPos;
        }

        // Prediccion
        if (usePrediction)
        {
            float tau = MyMath.Clamp(MyVector3.Distance(tipPos, targetPos) / maxSpeed, 0.0f, maxLookahead);

            if (useSpring && compensateSpringLag) tau += 2.0f / stiffness;
            PredictedTarget = targetPos + TargetVelocity * tau;
        }
        else
        {
            PredictedTarget = targetPos;
        }

        if (!useSpring)
        {
            Position = PredictedTarget;
            Velocity = MyVector3.Zero;
            return Position;
        }

        // Subpasos de como mucho 1/120 s: Euler semimplicito es estable
        // encara que haya un frame lento.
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