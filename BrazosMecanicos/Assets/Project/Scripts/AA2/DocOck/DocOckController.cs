using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-50)]   // antes que los controladores de las pinzas
[RequireComponent(typeof(DocOckModelSetup))]
public class DocOckController : MonoBehaviour
{
    [Header("Movimiento")]
    public float walkSpeed = 1.5f;              // m/s
    public float runSpeed = 3.5f;               // m/s
    public float acceleration = 6.0f;           // m/s^2
    public float turnSpeedDegrees = 150.0f;     // grados/s
    public Transform cameraTransform;           // vacio = Camera.main

    [Header("Cuerpo")]
    public float hoverHeight = 0.3f;            // cuanto lo levantan las patas al andar
    public float stepBobHeight = 0.05f;         // subida extra durante cada paso
    public float heightSmoothingRate = 5.0f;

    [Header("Pasos")]
    public float stepTriggerDistance = 0.55f;
    public float stepHeight = 0.35f;
    public float minStepDuration = 0.22f;
    public float maxStepDuration = 0.45f;
    [Tooltip("Una pata despega cuando la otra ha hecho esta fraccion de su paso.")]
    [Range(0, 1)] public float secondLegStartProgress = 0.5f;
    [Tooltip("Separacion lateral / hacia atras de los pies (0 = la del modelo, reflejada).")]
    public float footSideOffset = 0.0f;
    public float footBackOffset = 0.0f;

    private DocOckModelSetup setup;
    private Transform bodyFrame;
    private float floorHeight;
    private bool initialized = false;

    private readonly List<TentacleArm> legArms = new List<TentacleArm>();
    private readonly List<LegStepper> legSteppers = new List<LegStepper>();
    private readonly List<MyVector3> footHomesInBody = new List<MyVector3>();   // en ejes del cuerpo

    private MyVector3 velocity = MyVector3.Zero;
    private float turnRateDegrees = 0.0f;       // grados/s en el ultimo frame
    private float currentLift = 0.0f;

    void Start()
    {
        setup = GetComponent<DocOckModelSetup>();
        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;

        // El movimiento lo decide este script, no la animacion
        Animator animator = GetComponentInChildren<Animator>();
        if (animator != null) animator.applyRootMotion = false;
    }

    // DocOckModelSetup crea los brazos en su Start: esperamos a que esten
    void TryInitialize()
    {
        if (initialized || setup.LegArms == null || setup.BodyFrame == null) return;

        bodyFrame = setup.BodyFrame;
        floorHeight = setup.FloorHeight;
        MyQuaternion inverseBodyRotation = MyQuaternion.Inverse(bodyFrame.Rot());
        MyVector3 bodyPosition = bodyFrame.Pos();

        // Casa de cada pie: punta de reposo de la pata en ejes del cuerpo,
        // con la separacion media de las dos patas (asi quedan simetricas)
        List<MyVector3> restTipsInBody = new List<MyVector3>();
        foreach (TentacleArm leg in setup.LegArms)
        {
            MyVector3 tipInBody = inverseBodyRotation * (leg.RestTipPosition - bodyPosition);
            restTipsInBody.Add(new MyVector3(tipInBody.x, 0.0f, tipInBody.z));
        }

        float sideDistance = 0.0f, backDistance = 0.0f;
        foreach (MyVector3 tip in restTipsInBody)
        {
            sideDistance += MyMath.Abs(tip.x);
            backDistance += tip.z;
        }
        sideDistance /= MyMath.Max(restTipsInBody.Count, 1);
        backDistance /= MyMath.Max(restTipsInBody.Count, 1);
        if (footSideOffset > 0.0f) sideDistance = footSideOffset;
        if (footBackOffset != 0.0f) backDistance = -MyMath.Abs(footBackOffset);

        for (int i = 0; i < setup.LegArms.Count; i++)
        {
            float side = restTipsInBody[i].x >= 0.0f ? 1.0f : -1.0f;
            legArms.Add(setup.LegArms[i]);
            footHomesInBody.Add(new MyVector3(side * sideDistance, 0.0f, backDistance));
            legSteppers.Add(new LegStepper(FootHomeInWorld(i, bodyFrame.Rot(), bodyPosition)));
        }
        initialized = true;
    }

    void Update()
    {
        TryInitialize();
        if (!initialized) return;
        float deltaTime = Time.deltaTime;
        if (deltaTime <= 0.0f) return;

        MyVector3 moveDirection = ReadMoveDirection();
        UpdateVelocity(moveDirection, deltaTime);
        UpdateTurning(moveDirection, deltaTime);

        float speed = HorizontalSpeed();
        UpdateBodyPosition(speed, deltaTime);
        StartNextStep(speed, deltaTime);

        for (int i = 0; i < legSteppers.Count; i++)
        {
            legSteppers[i].Update(deltaTime);
            legArms[i].Step(legSteppers[i].FootPosition, deltaTime);
        }
    }

    // WASD relativo a la camara (en horizontal)
    MyVector3 ReadMoveDirection()
    {
        MyVector2 input = PlayerInput.GetMoveInput();

        MyVector3 cameraForward;
        if (cameraTransform != null)
        {
            cameraForward = cameraTransform.forward.ToMy();
        }
        else
        {
            cameraForward = bodyFrame.Rot() * MyVector3.Forward;
        }
        cameraForward = new MyVector3(cameraForward.x, 0.0f, cameraForward.z).Normalized();
        MyVector3 cameraRight = MyVector3.Cross(MyVector3.Up, cameraForward);

        return cameraForward * input.y + cameraRight * input.x;
    }

    // Acelera o frena hacia la velocidad deseada, como mucho "acceleration" m/s^2
    void UpdateVelocity(MyVector3 moveDirection, float deltaTime)
    {
        float maxSpeed = PlayerInput.IsRunHeld() ? runSpeed : walkSpeed;
        MyVector3 velocityChange = moveDirection * maxSpeed - velocity;
        float maxChange = acceleration * deltaTime;
        if (velocityChange.Magnitude() > maxChange) velocityChange = velocityChange.Normalized() * maxChange;
        velocity = velocity + velocityChange;
    }

    // Gira hacia donde se mueve (y con Q/E), como mucho turnSpeedDegrees
    void UpdateTurning(MyVector3 moveDirection, float deltaTime)
    {
        MyVector3 bodyForward = bodyFrame.Rot() * MyVector3.Forward;
        float currentYaw = MyMath.Atan2(bodyForward.x, bodyForward.z) * MyMath.Rad2Deg;

        float turnDegrees = 0.0f;
        if (moveDirection.Magnitude() > 0.01f)
        {
            float wantedYaw = MyMath.Atan2(moveDirection.x, moveDirection.z) * MyMath.Rad2Deg;
            turnDegrees = SignedAngleDifference(currentYaw, wantedYaw);
        }
        turnDegrees += PlayerInput.GetTurnInput() * turnSpeedDegrees * deltaTime;
        turnDegrees = MyMath.Clamp(turnDegrees, -turnSpeedDegrees * deltaTime, turnSpeedDegrees * deltaTime);
        turnRateDegrees = turnDegrees / deltaTime;

        // Giramos la raiz alrededor del eje vertical que pasa por el cuerpo
        MyQuaternion turn = MyQuaternion.AngleAxis(turnDegrees * MyMath.Deg2Rad, MyVector3.Up);
        MyVector3 pivot = bodyFrame.Pos();
        transform.SetPos(pivot + turn * (transform.Pos() - pivot));
        transform.SetRot(MyQuaternion.NormalizeSafe(turn * transform.Rot()));
    }

    // Avanza y ajusta la altura: las patas lo levantan al andar y sube un poco en cada paso
    void UpdateBodyPosition(float speed, float deltaTime)
    {
        float bob = 0.0f;
        foreach (LegStepper stepper in legSteppers)
        {
            if (stepper.IsStepping) bob += stepBobHeight * MyMath.Sin(MyMath.PI * stepper.StepProgress);
        }

        float targetLift = hoverHeight * MyMath.Clamp01(speed / MyMath.Max(walkSpeed, 0.01f));
        currentLift += (targetLift - currentLift) * MyMath.Min(1.0f, heightSmoothingRate * deltaTime);

        MyVector3 newPosition = transform.Pos() + velocity * deltaTime;
        transform.SetPos(new MyVector3(newPosition.x, floorHeight + currentLift + bob, newPosition.z));
    }

    // Elige la pata que mas lejos tiene el pie de su casa y le hace dar un paso hacia
    // donde estara su casa cuando aterrice (teniendo en cuenta avance y giro)
    void StartNextStep(float speed, float deltaTime)
    {
        MyQuaternion bodyRotation = bodyFrame.Rot();
        MyVector3 bodyPosition = bodyFrame.Pos();

        int legToStep = -1;
        float largestDistance = 0.0f;
        for (int i = 0; i < legSteppers.Count; i++)
        {
            LegStepper stepper = legSteppers[i];
            ApplyStepSettings(stepper);

            bool otherLegsReady = true;
            for (int j = 0; j < legSteppers.Count; j++)
            {
                if (j != i && legSteppers[j].IsStepping && legSteppers[j].StepProgress < secondLegStartProgress)
                    otherLegsReady = false;
            }

            MyVector3 home = FootHomeInWorld(i, bodyRotation, bodyPosition);
            if (otherLegsReady && stepper.WantsToStep(home, HomeSpeed(i, speed), deltaTime))
            {
                float distance = stepper.DistanceToHome(home);
                if (distance > largestDistance) { largestDistance = distance; legToStep = i; }
            }
        }

        if (legToStep < 0) return;

        float homeSpeed = HomeSpeed(legToStep, speed);
        float predictionTime = legSteppers[legToStep].LandingPredictionTimeFor(homeSpeed);
        MyQuaternion futureBodyRotation = MyQuaternion.AngleAxis(turnRateDegrees * predictionTime * MyMath.Deg2Rad, MyVector3.Up) * bodyRotation;
        MyVector3 landingPoint = bodyPosition + velocity * predictionTime + futureBodyRotation * footHomesInBody[legToStep];
        legSteppers[legToStep].StartStep(landingPoint, floorHeight, homeSpeed);
    }

    MyVector3 FootHomeInWorld(int leg, MyQuaternion bodyRotation, MyVector3 bodyPosition)
    {
        MyVector3 home = bodyPosition + bodyRotation * footHomesInBody[leg];
        return new MyVector3(home.x, floorHeight, home.z);
    }

    // Velocidad a la que se aleja la casa del pie: avance + giro (v = w * r)
    float HomeSpeed(int leg, float speed)
    {
        return speed + MyMath.Abs(turnRateDegrees) * MyMath.Deg2Rad * footHomesInBody[leg].Magnitude();
    }

    float HorizontalSpeed()
    {
        return new MyVector3(velocity.x, 0.0f, velocity.z).Magnitude();
    }

    void ApplyStepSettings(LegStepper stepper)
    {
        stepper.stepTriggerDistance = stepTriggerDistance;
        stepper.stepHeight = stepHeight;
        stepper.minStepDuration = minStepDuration;
        stepper.maxStepDuration = maxStepDuration;
    }

    static float SignedAngleDifference(float fromDegrees, float toDegrees)
    {
        float difference = toDegrees - fromDegrees;
        while (difference > 180.0f) difference -= 360.0f;
        while (difference < -180.0f) difference += 360.0f;
        return difference;
    }
}