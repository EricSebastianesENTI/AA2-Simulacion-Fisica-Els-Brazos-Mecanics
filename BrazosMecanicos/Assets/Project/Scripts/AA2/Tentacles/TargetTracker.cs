public class TargetTracker
{
    // ---------------- Parametros ----------------
    public float springStiffness = 12.0f;       // w (1/s): mas grande = reacciona mas rapido
    public float maxProxySpeed = 6.0f;          // m/s
    public float maxPredictionTime = 0.5f;      // s
    public float velocitySmoothingTime = 0.1f;  // s
    public float teleportSpeedThreshold = 30.0f;    // m/s: por encima se considera un salto

    private const float MaxSubstepTime = 1.0f / 120.0f;   // s: estabilidad del muelle

    // Velocidad estimada del objetivo (la usa GrabArmController al cerrar la pinza)
    public MyVector3 EstimatedTargetVelocity { get; private set; }

    private MyVector3 proxyPosition;
    private MyVector3 proxyVelocity;
    private MyVector3 previousTargetPosition;
    private bool hasPreviousTarget = false;

    // Coloca el proxy en un punto (p. ej. la punta del brazo) sin velocidad.
    public void Reset(MyVector3 startPosition)
    {
        proxyPosition = startPosition;
        proxyVelocity = MyVector3.Zero;
        EstimatedTargetVelocity = MyVector3.Zero;
        hasPreviousTarget = false;
    }

    // targetPosition: posicion real del objetivo.  armTipPosition: punta actual del brazo.
    // Devuelve el punto que hay que pasar al solver.
    public MyVector3 Update(MyVector3 targetPosition, MyVector3 armTipPosition, float deltaTime)
    {
        if (deltaTime <= 0.0f) return proxyPosition;

        // ---------- 1) Velocidad del objetivo ----------
        if (!hasPreviousTarget)
        {
            EstimatedTargetVelocity = MyVector3.Zero;
            hasPreviousTarget = true;
        }
        else
        {
            MyVector3 measuredVelocity = (targetPosition - previousTargetPosition) / deltaTime;
            if (measuredVelocity.Magnitude() > teleportSpeedThreshold)
            {
                EstimatedTargetVelocity = MyVector3.Zero;   // salto brusco: no sirve para predecir
            }
            else
            {
                float blend = 1.0f - (float)System.Math.Exp(-deltaTime / velocitySmoothingTime);
                EstimatedTargetVelocity = EstimatedTargetVelocity + (measuredVelocity - EstimatedTargetVelocity) * blend;
            }
        }
        previousTargetPosition = targetPosition;

        // ---------- 2) Prediccion ----------
        float predictionTime = MyMath.Clamp(MyVector3.Distance(armTipPosition, targetPosition) / maxProxySpeed,
                                            0.0f, maxPredictionTime);
        predictionTime += 2.0f / springStiffness;
        MyVector3 predictedTarget = targetPosition + EstimatedTargetVelocity * predictionTime;

        // ---------- 3) Muelle (Euler semi-implicito en subpasos pequenos) ----------
        int substeps = (int)System.Math.Ceiling(deltaTime / MaxSubstepTime);
        float substepTime = deltaTime / substeps;

        for (int i = 0; i < substeps; i++)
        {
            MyVector3 acceleration = (predictedTarget - proxyPosition) * (springStiffness * springStiffness)
                                   - proxyVelocity * (2.0f * springStiffness);
            proxyVelocity = proxyVelocity + acceleration * substepTime;

            float speed = proxyVelocity.Magnitude();
            if (speed > maxProxySpeed) proxyVelocity = proxyVelocity * (maxProxySpeed / speed);

            proxyPosition = proxyPosition + proxyVelocity * substepTime;
        }

        return proxyPosition;
    }
}