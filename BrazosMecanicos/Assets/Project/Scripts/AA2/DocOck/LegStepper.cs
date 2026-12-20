// Una pata que camina (C# puro). Decide CUANDO y ADONDE da un paso; la IK de la pata
// (TentacleArm) solo tiene que llevar la punta a FootPosition.
//
// - "Casa" (home): donde deberia estar el pie respecto del cuerpo (se calcula al empezar,
//   con la pose del modelo, y se mueve y gira con el cuerpo).
// - Mientras el pie esta apoyado NO se mueve (no resbala), aunque el cuerpo avance.
// - Cuando el pie se queda demasiado lejos de su casa (stepThreshold), da un paso.
//   El DESTINO lo calcula el coordinador: donde estara la casa dentro de
//   (duracion/2 + leadTime) segundos, teniendo en cuenta que el cuerpo avanza Y gira.
//   Asi el pie aterriza por delante y aguanta mas tiempo apoyado.
//       p(t) = lerp(desde, destino, suave(t)) + arriba * altura * 4 t (1 - t)   (arco)
//   La duracion del paso baja cuando se va mas rapido.
// - Parado: si al cabo de idleDelay el pie no esta en casa, da un pasito para recolocarse.
// - Quien coordina (DocOckController) no deja despegar una pata hasta que la otra
//   lleva al menos la mitad de su paso.
public class LegStepper
{
    public float stepThreshold = 0.55f;   // m: distancia a casa para dar un paso andando
    public float idleThreshold = 0.12f;   // m: parado, para recolocar el pie
    public float idleDelay = 0.25f;       // s parado antes de recolocar
    public float stepHeight = 0.35f;      // m: altura del arco
    public float minStepDuration = 0.22f; // s (corriendo)
    public float maxStepDuration = 0.45f; // s (andando despacio)
    public float leadTime = 0.12f;        // s: cuanto se adelanta el pie al aterrizar

    public MyVector3 FootPosition { get; private set; }
    public bool IsStepping { get; private set; }
    public float StepProgress { get; private set; }   // 0..1 durante el paso
    public int StepCount { get; private set; }

    private MyVector3 from, to;
    private float duration;
    private float idleTimer = 0.0f;

    public LegStepper(MyVector3 startFoot)
    {
        FootPosition = startFoot;
    }

    // Distancia horizontal del pie a su casa.
    public float Error(MyVector3 home)
    {
        MyVector3 d = home - FootPosition;
        return new MyVector3(d.x, 0.0f, d.z).Magnitude();
    }

    // Quiere dar un paso? (no lo empieza: eso lo decide el coordinador)
    public bool WantsStep(MyVector3 home, float speed, float dt)
    {
        if (IsStepping) return false;

        bool moving = speed > 0.05f;
        idleTimer = moving ? 0.0f : idleTimer + dt;

        float threshold = moving ? stepThreshold
                        : (idleTimer > idleDelay ? idleThreshold : float.PositiveInfinity);
        return Error(home) > threshold;
    }

    public float DurationFor(float speed)
    {
        return MyMath.Clamp(maxStepDuration - speed * 0.06f, minStepDuration, maxStepDuration);
    }

    // Tiempo hasta el punto medio del paso + adelanto: para predecir el destino.
    public float LookaheadFor(float speed) { return 0.5f * DurationFor(speed) + leadTime; }

    // Empieza un paso hacia "target" (ya predicho por el coordinador) a la altura del suelo.
    // speed: velocidad del pie a seguir (avance + giro); pasos mas rapidos si es alta.
    public void StartStep(MyVector3 target, float floorY, float speed)
    {
        duration = DurationFor(speed);
        from = FootPosition;
        to = new MyVector3(target.x, floorY, target.z);
        StepProgress = 0.0f;
        IsStepping = true;
        StepCount++;
    }

    public void Update(float dt)
    {
        if (!IsStepping) return;

        StepProgress = MyMath.Min(1.0f, StepProgress + dt / duration);
        float t = StepProgress;
        float s = t * t * (3.0f - 2.0f * t);                       // suave: arranca y frena
        FootPosition = MyVector3.Lerp(from, to, s) + MyVector3.Up * (stepHeight * 4.0f * t * (1.0f - t));

        if (StepProgress >= 1.0f)
        {
            FootPosition = to;
            IsStepping = false;
        }
    }

    // Para recolocar a mano (p. ej. al teletransportar al personaje).
    public void Place(MyVector3 foot)
    {
        FootPosition = foot;
        IsStepping = false;
        StepProgress = 0.0f;
    }
}