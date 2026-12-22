public class LegStepper
{
    public float stepTriggerDistance = 0.55f;   // m: andando, distancia a casa que provoca un paso
    public float idleTriggerDistance = 0.12f;   // m: parado, para recolocar el pie
    public float idleDelay = 0.25f;             // s parado antes de recolocar
    public float stepHeight = 0.35f;            // m: altura del arco
    public float minStepDuration = 0.22f;       // s (corriendo)
    public float maxStepDuration = 0.45f;       // s (andando despacio)
    public float landingLeadTime = 0.12f;       // s: cuanto se adelanta el pie al aterrizar

    public MyVector3 FootPosition { get; private set; }
    public bool IsStepping { get; private set; }
    public float StepProgress { get; private set; }   // 0..1 durante el paso

    private MyVector3 stepStart;
    private MyVector3 stepEnd;
    private float stepDuration;
    private float timeStopped = 0.0f;

    public LegStepper(MyVector3 startFootPosition)
    {
        FootPosition = startFootPosition;
    }

    // Distancia horizontal del pie a su casa
    public float DistanceToHome(MyVector3 home)
    {
        MyVector3 offset = home - FootPosition;
        return new MyVector3(offset.x, 0.0f, offset.z).Magnitude();
    }

    // Quiere dar un paso? (no lo empieza: eso lo decide DocOckController)
    public bool WantsToStep(MyVector3 home, float homeSpeed, float deltaTime)
    {
        if (IsStepping) return false;

        bool moving = homeSpeed > 0.05f;
        if (moving)
        {
            timeStopped = 0.0f;
        }
        else
        {
            timeStopped += deltaTime;
        }

        float triggerDistance;
        if (moving)
        {
            triggerDistance = stepTriggerDistance;
        }
        else if (timeStopped > idleDelay)
        {
            triggerDistance = idleTriggerDistance;
        }
        else
        {
            triggerDistance = float.PositiveInfinity;
        }
        return DistanceToHome(home) > triggerDistance;
    }

    // Pasos mas cortos cuanto mas rapido se mueve la casa
    public float StepDurationFor(float homeSpeed)
    {
        return MyMath.Clamp(maxStepDuration - homeSpeed * 0.06f, minStepDuration, maxStepDuration);
    }

    // Cuanto tiempo hacia el futuro hay que predecir la casa para elegir donde aterrizar
    public float LandingPredictionTimeFor(float homeSpeed)
    {
        return 0.5f * StepDurationFor(homeSpeed) + landingLeadTime;
    }

    public void StartStep(MyVector3 landingPoint, float floorHeight, float homeSpeed)
    {
        stepDuration = StepDurationFor(homeSpeed);
        stepStart = FootPosition;
        stepEnd = new MyVector3(landingPoint.x, floorHeight, landingPoint.z);
        StepProgress = 0.0f;
        IsStepping = true;
    }

    public void Update(float deltaTime)
    {
        if (!IsStepping) return;

        StepProgress = MyMath.Min(1.0f, StepProgress + deltaTime / stepDuration);
        float t = StepProgress;
        float easedT = t * t * (3.0f - 2.0f * t);                    // arranca y frena suave
        float arcHeight = stepHeight * 4.0f * t * (1.0f - t);         // parabola: 0 -> altura -> 0
        FootPosition = MyVector3.Lerp(stepStart, stepEnd, easedT) + MyVector3.Up * arcHeight;

        if (StepProgress >= 1.0f)
        {
            FootPosition = stepEnd;
            IsStepping = false;
        }
    }
}