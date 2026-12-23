using System.Collections.Generic;
using UnityEngine;
public class SpidermanMovement : MonoBehaviour
{
    public enum Movement { Idle, Run, Jump, Swing, Fall }
    public Movement State { get; private set; }
    public MyVector3 Velocity { get { return velocity; } }
    private float dt = 0.005f;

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
    public float airWebPerSecond = 0.4f;    // probabilidad de volver a lanzar telaraña en el aire

    public float runSpeed = 10.0f;
    private float runAccel = 18.0f;
    private float maxRunTime = 4.0f;

    private float gravity = 9.81f;
    public float jumpMinDist = 1.5f;
    public float jumpMaxDist = 5.0f;
    public float jumpMinApex = 0.8f;  
    public float jumpMaxApex = 2.5f;

    public float swingMinTime = 0.5f;
    public float swingMaxTime = 2.0f;
    public float swingKick = 5.0f;  // impulso del swing
    public float reelSpeed = 3.0f;  
    public float minRope = 1.5f;
    public Transform webStartPos;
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

    private Grabbable grabbable;

    private bool isCached = false;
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

        grabbable = GetComponent<Grabbable>();
        if (grabbable != null)
        {
            grabbable.Grabbed += OnGrabbed;
            grabbable.Released += Freed;
        }
    }
    void Update()
    {
        // Paso escalado por timeScale: asi se frena y se para con el resto del juego
        float step = dt * Time.timeScale;
        if (!isCached && step > 0.0f)
        {
            switch (State)
            {
                case Movement.Idle:
                    UpdateIdle(step);
                    break;
                case Movement.Run:
                    UpdateRun(step);
                    break;
                case Movement.Jump:
                case Movement.Fall:
                    UpdateAirborne(step);
                    break;
                case Movement.Swing:
                    UpdateSwing(step);
                    break;
            }
            ApplyWalls();
            transform.SetPos(position);
            UpdateFacing(step);
            UpdateWeb();
        }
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
                                                   platform.topY,MyMath.Clamp(nextPosition.z, platform.minZ + bodyRadius, platform.maxZ - bodyRadius));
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
    void UpdateAirborne(float dt)
    {
        float previousY = position.y;
        velocity.y -= gravity * dt;

        MyVector3 nextPosition = position + velocity * dt;
        if (BlockingBox(nextPosition) >= 0)
        {
            // Choca con una plataforma lateral
            velocity.x = 0.0f; velocity.z = 0.0f;
            nextPosition = position + new MyVector3(0.0f, velocity.y * dt, 0.0f);
        }
        position = nextPosition;

        // Toca el suelo
        float groundY = SurfaceBelow(position.x, position.z, previousY + 0.05f);
        if (velocity.y <= 0.0f && position.y <= groundY)
        {
            position.y = groundY;
            EnterIdle();
            return;
        }
        if (velocity.y < 0.0f && RandBetween01() < airWebPerSecond * dt) StartSwing();
    }
    void StartSwing()
    {
        // Ponemos el punto de anclaje dentro de un radio de 2.5 a 4.5 metros alrededor del cuerpo, y a la altura del techo.
        float angle = Rand(0.0f, 2.0f * MyMath.PI);
        MyVector3 direction = new MyVector3(MyMath.Cos(angle), 0.0f, MyMath.Sin(angle));
        anchor = ClampToRoom(position + direction * Rand(2.5f, 4.5f), 1.0f);
        anchor.y = ceilingY;

        ropeLength = MyVector3.Distance(position, anchor);

        // Miramos que no haya plataformas entre el cuerpo y el ancla 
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
            if (radialSpeed > 0.0f) velocity = velocity - ropeDirection * radialSpeed;   
        }   

        // Colisiona con los laterales
        if (BlockingBox(position) >= 0)
        {
            position.x = previousPosition.x; position.z = previousPosition.z;
            velocity.x = 0.0f; velocity.z = 0.0f;
        }

        // Miramos que no se pase del suelo
        float groundY = SurfaceBelow(position.x, position.z, position.y);
        if (position.y < groundY)
        {
            position.y = groundY;
            if (velocity.y < 0.0f) velocity.y = 0.0f;
        }

        if (stateTimer <= 0.0f)
        {
            velocity.y += 2.0f;      
            State = Movement.Fall;
        }
    }
    // Miramos si hay alguna plataforma debajo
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
    // Miramos si choca con alguna plataforma lateral y si la parte superior de la plataforma está por encima de los pies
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
    // Update de la rotación del personaje para que mire hacia la dirección de movimiento 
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
    float RandBetween01() { return (float)rng.NextDouble(); }
    float Rand(float min, float max) { return min + (max - min) * RandBetween01(); }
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

    public void Cached()
    {
        isCached = true;
        EnterIdle();
        web.enabled = false;
    }

    void OnGrabbed(TentacleArm arm)
    {
        Cached();
    }

    public void Freed()
    {
        isCached = false;
        position = transform.Pos();
        velocity = MyVector3.Zero;
        State = Movement.Fall;
    }
}