using System.Collections.Generic;
using UnityEngine;
#region Information
// Moviment de l'Home Aranya per posar a prova la IK dels bracos.
//
// Enunciat: "Moure's de manera impredictible per posar a prova la capacitat de resposta
// del sistema d'IK" amb moviments simples: corre, saltar i balancejar-se.
//
// Maquina d'estats aleatoria:
//   Idle  -> pausa curta de durada aleatoria i despres tria el seguent moviment (amb pesos).
//   Run   -> va cap a un punt aleatori de la sala; de tant en tant canvia de direccio de cop
//            o salta per sorpresa. Si topa amb una plataforma, hi salta a sobre.
//   Jump  -> tir parabolic calculat perque aterri exactament al punt triat.
//   Swing -> llanca una teranyina al sostre i fa de pendol (gravetat + restriccio de corda,
//            la corda es recull per no tocar a terra). Al final es deixa anar.
//   Fall  -> caiguda lliure (despres de deixar la teranyina o de sortir d'una plataforma).
//            En plena caiguda pot tornar a llancar una teranyina.
//
// "position" es el punt dels PEUS del personatge.
// Tots els calculs amb MyVector3 / MyQuaternion / MyMath; Unity nomes per llegir/escriure Transforms
// (via UnityBridge) i per a la part visual (teranyina).
//
// US: posa aquest script al personatge.
//   - floorTransform: el terra (cub escalat); d'ell es treuen els limits de la sala i l'alcada del terra.
//   - platforms: Transforms de cubs (escalats) que fan de plataformes; es llegeixen un cop a Start.
//   - webStartPos: punt (la ma) d'on surt la teranyina.
#endregion
public class SpidermanMovement : MonoBehaviour
{
    public enum Movement { Idle, Run, Jump, Swing, Fall }
    public Movement State { get; private set; }
    public MyVector3 Velocity { get { return velocity; } }

    public Transform floorTransform;
    private float roomHalfSizeX;
    private float roomHalfSizeZ;
    private float floorY;
    public float ceilingY = 7.0f;  // Altura del techo
    public List<Transform> platforms = new List<Transform>();

    private float bodyRadius = 0.25f;

    public float minPause = 0.1f;
    public float maxPause = 0.15f;
    public float weightRun = 1.0f;
    public float weightJump = 1.0f;
    public float weightSwing = 1.0f;
    public float changeMindPerSecond = 0.5f;   // probabilitat/s de canviar de pla mentre corre
    public float airWebPerSecond = 0.6f;    // probabilitat/s de llancar teranyina mentre cau

    public float runSpeed = 5.0f;
    private float runAccel = 18.0f;
    private float maxRunTime = 4.0f;

    private float gravity = 9.81f;
    public float jumpMinDist = 1.5f;
    public float jumpMaxDist = 5.0f;
    public float jumpMinApex = 0.8f;  // alcada extra del punt mes alt del salt
    public float jumpMaxApex = 2.5f;

    public float swingMinTime = 1.5f;
    public float swingMaxTime = 3.0f;
    public float swingKick = 5.0f;  // impuls inicial cap a l'ancoratge
    public float reelSpeed = 3.0f;  // m/s que es recull la corda
    public float minRope = 1.5f;
    public Transform webStartPos;

    // Plataforma = caixa alineada amb els eixos (nomes cal la seva planta i el seu "sostre").
    private struct Box { public float minX, maxX, minZ, maxZ, topY; }

    private readonly List<Box> boxes = new List<Box>();
    private System.Random rng;
    private MyVector3 center;

    private MyVector3 position;
    private MyVector3 velocity;
    private MyQuaternion facing;

    private float stateTimer = 0;
    private MyVector3 runTarget;
    private MyVector3 anchor;
    private float ropeLength;
    private float ropeTarget;
    private LineRenderer web;

    void Start()
    {
        if (floorTransform != null)
        {
            center = floorTransform.Pos();
            MyVector3 floorHalfSize = floorTransform.lossyScale.ToMy() * 0.5f;
            roomHalfSizeX = floorHalfSize.x;
            roomHalfSizeZ = floorHalfSize.z;
            floorY = center.y + floorHalfSize.y;
        }

        rng = new System.Random();

        foreach (Transform platform in platforms)
        {
            if (platform == null) continue;
            MyVector3 platformCenter = platform.Pos();
            MyVector3 platformHalfSize = platform.lossyScale.ToMy() * 0.5f;
            boxes.Add(new Box
            {
                minX = platformCenter.x - platformHalfSize.x,
                maxX = platformCenter.x + platformHalfSize.x,
                minZ = platformCenter.z - platformHalfSize.z,
                maxZ = platformCenter.z + platformHalfSize.z,
                topY = platformCenter.y + platformHalfSize.y
            });
        }

        position = transform.Pos();
        position.y = SurfaceBelow(position.x, position.z, float.MaxValue);
        velocity = MyVector3.Zero;
        facing = transform.Rot();

        CreateWeb();
        EnterIdle();
    }
    void Update()
    {
        float dt = MyMath.Min(Time.deltaTime, 1.0f / 30.0f);

        switch (State)
        {
            case Movement.Idle:
                UpdateIdle(dt);
                break;
            case Movement.Run:
                UpdateRun(dt);
                break;
            case Movement.Jump:
            case Movement.Fall:
                UpdateAirborne(dt);
                break;
            case Movement.Swing:
                UpdateSwing(dt);
                break;
        }

        ApplyWalls();
        transform.SetPos(position);
        UpdateFacing(dt);
        UpdateWeb();
    }

    void EnterIdle()
    {
        State = Movement.Idle;
        velocity = MyVector3.Zero;
        stateTimer = Rand(minPause, maxPause);
    }
    void UpdateIdle(float dt)
    {
        stateTimer -= dt;
        if (stateTimer <= 0.0f) ChooseNextMove();
    }
    // Tria aleatoria amb pesos: com mes pes, mes probable.
    void ChooseNextMove()
    {
        float totalWeight = weightRun + weightJump + weightSwing;
        float roll = Rand(0.0f, totalWeight);
        if (roll < weightRun) StartRun();
        else if (roll < weightRun + weightJump) StartRandomJump();
        else StartSwing();
    }
    void StartRun()
    {
        State = Movement.Run;
        runTarget = RandomPointInRoom(0.8f);
        stateTimer = maxRunTime;
    }
    void UpdateRun(float dt)
    {
        stateTimer -= dt;

        MyVector3 toTarget = runTarget - position;
        toTarget.y = 0.0f;
        float distanceToTarget = toTarget.Magnitude();

        if (distanceToTarget < 0.2f || stateTimer <= 0.0f) { EnterIdle(); return; }

        // Canvi de pla sobtat: nova direccio o salt sorpresa
        if (Rand01() < changeMindPerSecond * dt)
        {
            if (Rand01() < 0.35f) { StartRandomJump(); return; }
            runTarget = RandomPointInRoom(0.8f);
        }

        // "Seek" amb frenada a l'arribar i acceleracio limitada (canvis de direccio no instantanis)
        float desiredSpeed = runSpeed * MyMath.Min(1.0f, distanceToTarget / 1.5f);
        MyVector3 desiredVelocity = toTarget.Normalized() * desiredSpeed;
        MyVector3 velocityChange = desiredVelocity - velocity;
        float maxVelocityChange = runAccel * dt;
        if (velocityChange.Magnitude() > maxVelocityChange) velocityChange = velocityChange.Normalized() * maxVelocityChange;
        velocity = velocity + velocityChange;
        velocity.y = 0.0f;

        MyVector3 nextPosition = position + velocity * dt;

        // Plataforma davant: hi salta a sobre
        int blockingIndex = BlockingBox(nextPosition);
        if (blockingIndex >= 0)
        {
            Box platform = boxes[blockingIndex];
            MyVector3 landingPoint = new MyVector3(MyMath.Clamp(nextPosition.x, platform.minX + bodyRadius, platform.maxX - bodyRadius),
                                                   platform.topY,
                                                   MyMath.Clamp(nextPosition.z, platform.minZ + bodyRadius, platform.maxZ - bodyRadius));
            JumpTo(landingPoint, Rand(jumpMinApex, jumpMaxApex) * 0.5f);
            return;
        }

        position = nextPosition;

        // Si surt d'una plataforma, cau
        float groundY = SurfaceBelow(position.x, position.z, position.y);
        if (position.y > groundY + 0.05f) { State = Movement.Fall; return; }
        position.y = groundY;
    }
    void StartRandomJump()
    {
        float angle = Rand(0.0f, 2.0f * MyMath.PI);
        float distance = Rand(jumpMinDist, jumpMaxDist);
        MyVector3 direction = new MyVector3(MyMath.Cos(angle), 0.0f, MyMath.Sin(angle));
        MyVector3 jumpTarget = ClampToRoom(position + direction * distance, 0.8f);
        jumpTarget.y = SurfaceBelow(jumpTarget.x, jumpTarget.z, float.MaxValue);
        JumpTo(jumpTarget, Rand(jumpMinApex, jumpMaxApex));
    }
    // Tir parabolic que passa per un apex a (max(startY, target.y) + apexExtra) i aterra a "target":
    //   verticalSpeed = sqrt(2 g (apexY - startY))
    //   flightTime    = verticalSpeed / g  +  sqrt(2 (apexY - target.y) / g)     (pujada + baixada)
    //   velocitat horitzontal = (target - position)_xz / flightTime
    void JumpTo(MyVector3 target, float apexExtra)
    {
        float startY = position.y;
        float apexY = MyMath.Max(startY, target.y) + apexExtra;
        float verticalSpeed = MyMath.Sqrt(2.0f * gravity * (apexY - startY));
        float flightTime = verticalSpeed / gravity + MyMath.Sqrt(2.0f * (apexY - target.y) / gravity);

        MyVector3 displacement = target - position;
        velocity = new MyVector3(displacement.x / flightTime, verticalSpeed, displacement.z / flightTime);
        State = Movement.Jump;
    }
    // Jump i Fall comparteixen la mateixa fisica (Euler semi-implicit).
    void UpdateAirborne(float dt)
    {
        float previousY = position.y;
        velocity.y -= gravity * dt;

        MyVector3 nextPosition = position + velocity * dt;
        if (BlockingBox(nextPosition) >= 0)
        {
            // Xoca contra el lateral d'una plataforma: perd la velocitat horitzontal
            velocity.x = 0.0f; velocity.z = 0.0f;
            nextPosition = position + new MyVector3(0.0f, velocity.y * dt, 0.0f);
        }
        position = nextPosition;

        // Aterratge (nomes sobre superficies que eren per sota dels peus)
        float groundY = SurfaceBelow(position.x, position.z, previousY + 0.05f);
        if (velocity.y <= 0.0f && position.y <= groundY)
        {
            position.y = groundY;
            EnterIdle();
            return;
        }

        // Teranyina en plena caiguda
        if (velocity.y < 0.0f && Rand01() < airWebPerSecond * dt) StartSwing();
    }
    void StartSwing()
    {
        float angle = Rand(0.0f, 2.0f * MyMath.PI);
        MyVector3 direction = new MyVector3(MyMath.Cos(angle), 0.0f, MyMath.Sin(angle));
        anchor = ClampToRoom(position + direction * Rand(1.5f, 3.5f), 1.0f);
        anchor.y = ceilingY;

        ropeLength = MyVector3.Distance(position, anchor);

        // La corda s'escurca fins que el punt mes baix del pendol passi per sobre de totes les plataformes
        float highestTop = floorY;
        foreach (Box platform in boxes) highestTop = MyMath.Max(highestTop, platform.topY);
        ropeTarget = ceilingY - (highestTop + 0.3f);

        if (ropeLength < minRope || ropeTarget < minRope) { StartRandomJump(); return; }

        MyVector3 toAnchor = anchor - position;
        toAnchor.y = 0.0f;
        velocity = velocity + toAnchor.Normalized() * swingKick + MyVector3.Up * 2.0f;

        stateTimer = Rand(swingMinTime, swingMaxTime);
        State = Movement.Swing;
    }
    // Pendol per posicions: integrem la gravetat i despres projectem sobre l'esfera de radi = corda.
    void UpdateSwing(float dt)
    {
        stateTimer -= dt;
        ropeLength = MyMath.Max(ropeTarget, ropeLength - reelSpeed * dt);

        velocity.y -= gravity * dt;
        MyVector3 previousPosition = position;
        position = position + velocity * dt;

        MyVector3 anchorToBody = position - anchor;
        float distanceToAnchor = anchorToBody.Magnitude();
        if (distanceToAnchor > ropeLength)
        {
            MyVector3 ropeDirection = anchorToBody / distanceToAnchor;
            position = anchor + ropeDirection * ropeLength;
            float radialSpeed = MyVector3.Dot(velocity, ropeDirection);
            if (radialSpeed > 0.0f) velocity = velocity - ropeDirection * radialSpeed;   // la corda nomes estira
        }

        // No travessar el lateral de les plataformes: tornem a la x,z anterior i perdem la velocitat horitzontal
        if (BlockingBox(position) >= 0)
        {
            position.x = previousPosition.x; position.z = previousPosition.z;
            velocity.x = 0.0f; velocity.z = 0.0f;
        }

        // No travessar terra ni sostre de les plataformes
        float groundY = SurfaceBelow(position.x, position.z, position.y);
        if (position.y < groundY)
        {
            position.y = groundY;
            if (velocity.y < 0.0f) velocity.y = 0.0f;
        }

        if (stateTimer <= 0.0f)
        {
            velocity.y += 2.0f;      // petit impuls en deixar anar
            State = Movement.Fall;
        }
    }
    // Superficie mes alta (terra o sostre d'una plataforma) sota (x, z) que no estigui per sobre de maxY.
    float SurfaceBelow(float x, float z, float maxY)
    {
        float highestSurfaceY = floorY;
        foreach (Box platform in boxes)
        {
            bool isUnder = x >= platform.minX && x <= platform.maxX && z >= platform.minZ && z <= platform.maxZ;
            if (isUnder && platform.topY <= maxY && platform.topY > highestSurfaceY)
                highestSurfaceY = platform.topY;
        }
        return highestSurfaceY;
    }
    // Index de la plataforma amb la qual xocaria el cos si els peus fossin a "feetPosition" (-1 si cap).
    int BlockingBox(MyVector3 feetPosition)
    {
        for (int i = 0; i < boxes.Count; i++)
        {
            Box platform = boxes[i];
            bool overlaps = feetPosition.x > platform.minX - bodyRadius && feetPosition.x < platform.maxX + bodyRadius &&
                            feetPosition.z > platform.minZ - bodyRadius && feetPosition.z < platform.maxZ + bodyRadius;
            if (overlaps && platform.topY > feetPosition.y) return i;
        }
        return -1;
    }
    void ApplyWalls()
    {
        float minX = center.x - roomHalfSizeX + bodyRadius, maxX = center.x + roomHalfSizeX - bodyRadius;
        float minZ = center.z - roomHalfSizeZ + bodyRadius, maxZ = center.z + roomHalfSizeZ - bodyRadius;
        float bounceFactor = State == Movement.Run ? 0.0f : -0.3f;

        if (position.x < minX) { position.x = minX; if (velocity.x < 0) velocity.x *= bounceFactor; }
        if (position.x > maxX) { position.x = maxX; if (velocity.x > 0) velocity.x *= bounceFactor; }
        if (position.z < minZ) { position.z = minZ; if (velocity.z < 0) velocity.z *= bounceFactor; }
        if (position.z > maxZ) { position.z = maxZ; if (velocity.z > 0) velocity.z *= bounceFactor; }

        if (position.y > ceilingY) { position.y = ceilingY; if (velocity.y > 0) velocity.y = 0.0f; }
    }
    MyVector3 RandomPointInRoom(float margin)
    {
        return new MyVector3(center.x + Rand(-roomHalfSizeX + margin, roomHalfSizeX - margin),
                             position.y,
                             center.z + Rand(-roomHalfSizeZ + margin, roomHalfSizeZ - margin));
    }
    MyVector3 ClampToRoom(MyVector3 point, float margin)
    {
        point.x = MyMath.Clamp(point.x, center.x - roomHalfSizeX + margin, center.x + roomHalfSizeX - margin);
        point.z = MyMath.Clamp(point.z, center.z - roomHalfSizeZ + margin, center.z + roomHalfSizeZ - margin);
        return point;
    }
    // Mira cap on es mou (gir nomes al voltant de Y), suavitzat amb SLERP.
    void UpdateFacing(float dt)
    {
        MyVector3 horizontalVelocity = new MyVector3(velocity.x, 0.0f, velocity.z);
        if (horizontalVelocity.Magnitude() > 0.3f)
        {
            float yaw = MyMath.Atan2(horizontalVelocity.x, horizontalVelocity.z);
            MyQuaternion targetRotation = MyQuaternion.AngleAxis(yaw, MyVector3.Up);
            facing = MyQuaternion.NormalizeSafe(Interpolation.SLERP(facing, targetRotation, MyMath.Min(1.0f, 10.0f * dt), true));
        }
        transform.SetRot(facing);
    }
    float Rand01() { return (float)rng.NextDouble(); }
    float Rand(float min, float max) { return min + (max - min) * Rand01(); }
    void CreateWeb()
    {
        GameObject webObject = new GameObject("Web");
        webObject.transform.SetParent(webStartPos, false);
        web = webObject.AddComponent<LineRenderer>();
        web.positionCount = 2;
        web.startWidth = 0.03f;
        web.endWidth = 0.03f;
        web.useWorldSpace = true;
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        Material webMaterial = new Material(shader);
        webMaterial.color = Color.white;
        web.material = webMaterial;
        web.enabled = false;
    }
    void UpdateWeb()
    {
        bool isSwinging = State == Movement.Swing;
        web.enabled = isSwinging;
        if (!isSwinging) return;
        web.SetPosition(0, webStartPos.position);
        web.SetPosition(1, anchor.ToUnity());
    }
}