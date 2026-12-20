using System.Collections.Generic;
using UnityEngine;

// Controlador del Dr. Octopus para moverlo tu por la escena.
//   WASD / flechas : moverse (relativo a la camara)
//   Shift          : correr
//   Q / E          : girar sobre si mismo
//
// Ponlo en la RAIZ del modelo, junto a DocOckModelSetup.
//
// Cada frame:
//  1) Velocidad deseada segun las teclas y la camara; se acelera / frena suavemente.
//  2) El cuerpo gira hacia donde se mueve (velocidad de giro limitada).
//  3) Al moverse, los tentaculos-pata lo LEVANTAN un poco (hoverHeight): asi sus pies
//     humanos no arrastran por el suelo. Mientras una pata da un paso, el cuerpo sube un
//     poco (bob), como si se impulsara.
//  4) Patas (LegStepper): cada pie se queda clavado hasta que se aleja de su "casa";
//     entonces da un paso en arco hacia donde ESTARA su casa (prediccion con avance y giro).
//     Una pata no despega hasta que la otra lleva la mitad de su paso.
//  5) La IK de cada pata lleva su punta al pie (TentacleArm.Step).
[DefaultExecutionOrder(-50)]   // antes que los controladores de las pinzas
[RequireComponent(typeof(DocOckModelSetup))]
public class DocOckController : MonoBehaviour
{
    [Header("Movimiento")]
    public float walkSpeed = 1.5f;        // m/s
    public float runSpeed = 3.5f;         // m/s
    public float acceleration = 6.0f;     // m/s^2
    public float turnSpeed = 150.0f;      // grados/s
    public Transform cameraTransform;     // vacio = Camera.main

    [Header("Cuerpo")]
    public float hoverHeight = 0.3f;      // cuanto lo levantan las patas al andar
    public float bobAmount = 0.05f;       // subida extra durante cada paso
    public float heightSmoothing = 5.0f;

    [Header("Pasos")]
    public float stepThreshold = 0.55f;
    public float stepHeight = 0.35f;
    public float minStepDuration = 0.22f;
    public float maxStepDuration = 0.45f;
    [Tooltip("Una pata despega cuando la otra ha hecho esta fraccion de su paso.")]
    [Range(0, 1)] public float overlap = 0.5f;
    [Tooltip("Separacion lateral / hacia atras de los pies (0 = la del modelo, reflejada).")]
    public float footSideDistance = 0.0f;
    public float footBackDistance = 0.0f;

    [Header("Animator (opcional)")]
    [Tooltip("Si hay un Animator con un parametro float con este nombre, se le pasa la velocidad.")]
    public string speedParameter = "Speed";

    public float Speed { get { return new MyVector3(velocity.x, 0.0f, velocity.z).Magnitude(); } }

    private DocOckModelSetup setup;
    private Transform body;                       // BodyFrame (Z delante, Y arriba)
    private Animator animator;
    private bool hasSpeedParam = false;

    private readonly List<TentacleArm> legs = new List<TentacleArm>();
    private readonly List<LegStepper> steppers = new List<LegStepper>();
    private readonly List<MyVector3> homeLocal = new List<MyVector3>();   // en ejes del cuerpo
    private bool ready = false;

    private MyVector3 velocity = MyVector3.Zero;
    private float yawRate = 0.0f;                 // grados/s del ultimo frame
    private float lift = 0.0f;
    private float floorY;

    void Start()
    {
        setup = GetComponent<DocOckModelSetup>();
        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;

        animator = GetComponentInChildren<Animator>();
        if (animator != null)
        {
            animator.applyRootMotion = false;   // el movimiento lo decide este script
            foreach (AnimatorControllerParameter p in animator.parameters)
                if (p.name == speedParameter && p.type == AnimatorControllerParameterType.Float) hasSpeedParam = true;
        }
    }

    // DocOckModelSetup crea los brazos en su Start: esperamos a que esten
    void TryInit()
    {
        if (ready || setup == null || setup.LegArms == null || setup.BodyFrame == null) return;

        body = setup.BodyFrame;
        floorY = setup.floorY;
        MyQuaternion invRot = MyQuaternion.Inverse(body.Rot());
        MyVector3 bodyPos = body.Pos();

        // Casas de los pies: puntas de reposo, en ejes del cuerpo, reflejadas y promediadas
        List<MyVector3> rest = new List<MyVector3>();
        foreach (TentacleArm leg in setup.LegArms)
        {
            MyVector3 local = invRot * (leg.RestTipPosition - bodyPos);
            rest.Add(new MyVector3(local.x, 0.0f, local.z));
        }
        float side = 0.0f, back = 0.0f;
        foreach (MyVector3 r in rest) { side += MyMath.Abs(r.x); back += r.z; }
        side /= MyMath.Max(rest.Count, 1);
        back /= MyMath.Max(rest.Count, 1);
        if (footSideDistance > 0.0f) side = footSideDistance;
        if (footBackDistance != 0.0f) back = -MyMath.Abs(footBackDistance);

        for (int i = 0; i < setup.LegArms.Count; i++)
        {
            float sign = rest[i].x >= 0.0f ? 1.0f : -1.0f;
            MyVector3 h = new MyVector3(sign * side, 0.0f, back);
            legs.Add(setup.LegArms[i]);
            homeLocal.Add(h);
            steppers.Add(new LegStepper(HomeWorld(i, body.Rot(), bodyPos)));
        }
        ready = true;
    }

    MyVector3 HomeWorld(int i, MyQuaternion rot, MyVector3 pos)
    {
        MyVector3 p = pos + rot * homeLocal[i];
        return new MyVector3(p.x, floorY, p.z);
    }

    void Update()
    {
        TryInit();
        if (!ready) return;
        float dt = Time.deltaTime;
        if (dt <= 0.0f) return;

        // ---------- 1) Velocidad deseada (relativa a la camara) ----------
        MyVector2 input = PlayerInput.Move();
        MyVector3 camFwd = cameraTransform != null ? cameraTransform.forward.ToMy() : body.Rot() * MyVector3.Forward;
        camFwd = new MyVector3(camFwd.x, 0.0f, camFwd.z).Normalized();
        MyVector3 camRight = MyVector3.Cross(MyVector3.Up, camFwd);   // en Unity: derecha
        MyVector3 dir = camFwd * input.y + camRight * input.x;

        float maxSpeed = PlayerInput.Run() ? runSpeed : walkSpeed;
        MyVector3 desired = dir * maxSpeed;
        MyVector3 dv = desired - velocity;
        float maxDv = acceleration * dt;
        if (dv.Magnitude() > maxDv) dv = dv.Normalized() * maxDv;
        velocity = velocity + dv;

        // ---------- 2) Giro ----------
        MyVector3 fwd = body.Rot() * MyVector3.Forward;
        float currentYaw = MyMath.Atan2(fwd.x, fwd.z) * MyMath.Rad2Deg;
        float turn = 0.0f;
        if (dir.Magnitude() > 0.01f)
        {
            float wantYaw = MyMath.Atan2(dir.x, dir.z) * MyMath.Rad2Deg;
            turn = DeltaAngle(currentYaw, wantYaw);
        }
        turn += PlayerInput.Turn() * turnSpeed * dt;
        turn = MyMath.Clamp(turn, -turnSpeed * dt, turnSpeed * dt);
        yawRate = turn / dt;

        // Giramos la raiz alrededor del eje vertical que pasa por el cuerpo
        MyQuaternion q = MyQuaternion.AngleAxis(turn * MyMath.Deg2Rad, MyVector3.Up);
        MyVector3 pivot = body.Pos();
        transform.SetPos(pivot + q * (transform.Pos() - pivot));
        transform.SetRot(MyQuaternion.NormalizeSafe(q * transform.Rot()));

        // ---------- 3) Avance y altura ----------
        float speed = Speed;
        float bob = 0.0f;
        foreach (LegStepper s in steppers)
            if (s.IsStepping) bob += bobAmount * MyMath.Sin(MyMath.PI * s.StepProgress);

        float targetLift = hoverHeight * MyMath.Clamp01(speed / MyMath.Max(walkSpeed, 0.01f));
        lift += (targetLift - lift) * MyMath.Min(1.0f, heightSmoothing * dt);

        MyVector3 p = transform.Pos() + velocity * dt;
        transform.SetPos(new MyVector3(p.x, floorY + lift + bob, p.z));

        // ---------- 4) Pasos ----------
        MyQuaternion bodyRot = body.Rot();
        MyVector3 bodyPos = body.Pos();
        int best = -1;
        float bestErr = 0.0f;
        for (int i = 0; i < steppers.Count; i++)
        {
            LegStepper s = steppers[i];
            ApplyStepSettings(s);
            bool othersReady = true;
            for (int j = 0; j < steppers.Count; j++)
                if (j != i && steppers[j].IsStepping && steppers[j].StepProgress < overlap) othersReady = false;

            MyVector3 home = HomeWorld(i, bodyRot, bodyPos);
            if (othersReady && s.WantsStep(home, FootSpeed(i, speed), dt))
            {
                float e = s.Error(home);
                if (e > bestErr) { bestErr = e; best = i; }
            }
        }
        if (best >= 0)
        {
            // Donde estara la casa cuando el pie aterrice (avance + giro)
            float fs = FootSpeed(best, speed);
            float T = steppers[best].LookaheadFor(fs);
            MyQuaternion futureRot = MyQuaternion.AngleAxis(yawRate * T * MyMath.Deg2Rad, MyVector3.Up) * bodyRot;
            MyVector3 target = bodyPos + velocity * T + futureRot * homeLocal[best];
            steppers[best].StartStep(target, floorY, fs);
        }

        // ---------- 5) IK de las patas ----------
        for (int i = 0; i < steppers.Count; i++)
        {
            steppers[i].Update(dt);
            legs[i].Step(steppers[i].FootPosition, dt);
        }

        if (animator != null && hasSpeedParam) animator.SetFloat(speedParameter, speed);
    }

    // Velocidad a la que se aleja la casa del pie: avance + giro (v = w * r)
    float FootSpeed(int i, float speed)
    {
        return speed + MyMath.Abs(yawRate) * MyMath.Deg2Rad * homeLocal[i].Magnitude();
    }

    void ApplyStepSettings(LegStepper s)
    {
        s.stepThreshold = stepThreshold;
        s.stepHeight = stepHeight;
        s.minStepDuration = minStepDuration;
        s.maxStepDuration = maxStepDuration;
    }

    static float DeltaAngle(float from, float to)
    {
        float d = to - from;
        while (d > 180.0f) d -= 360.0f;
        while (d < -180.0f) d += 360.0f;
        return d;
    }

    void OnGUI()
    {
        GUI.Label(new Rect(10, Screen.height - 50, 700, 22),
                  "WASD: mover   Shift: correr   Q/E: girar   Clic derecho + raton: camara   Rueda: zoom");
        GUI.Label(new Rect(10, Screen.height - 30, 700, 22),
                  "Velocidad: " + Speed.ToString("F1") + " m/s   Pasos: " +
                  (steppers.Count > 0 ? steppers[0].StepCount + " + " + (steppers.Count > 1 ? steppers[1].StepCount : 0) : "-"));
    }

    void OnDrawGizmos()
    {
        if (!ready) return;
        for (int i = 0; i < steppers.Count; i++)
        {
            Gizmos.color = steppers[i].IsStepping ? Color.yellow : Color.green;
            Gizmos.DrawWireSphere(steppers[i].FootPosition.ToUnity(), 0.12f);
            Gizmos.color = new Color(0, 1, 0, 0.3f);
            Gizmos.DrawWireSphere(HomeWorld(i, body.Rot(), body.Pos()).ToUnity(), 0.08f);
        }
    }
}