using System.Collections.Generic;
using UnityEngine;

#region Information
// Moviment de l'Home Aranya (de moment una capsula) per posar a prova la IK dels bracos.
//
// Enunciat: "Moure's de manera impredictible per posar a prova la capacitat de resposta
// del sistema d'IK" amb moviments simples: corre, saltar i balancejar-se.
//
// Maquina d'estats aleatoria:
//   Quiet       -> pausa curta de durada aleatoria i despres tria el seguent moviment (amb pesos).
//   Corrent     -> va cap a un punt aleatori de la sala; de tant en tant canvia de direccio de cop
//                  o salta per sorpresa. Si topa amb una plataforma, hi salta a sobre.
//   Saltant     -> tir parabolic calculat perque aterri exactament al punt triat.
//   Balancejant -> llanca una teranyina al sostre i fa de pendol (gravetat + restriccio de corda,
//                  la corda es recull per no tocar a terra). Al final es deixa anar.
//   Caient      -> caiguda lliure (despres de deixar la teranyina o de sortir d'una plataforma).
//                  En plena caiguda pot tornar a llancar una teranyina.
//
// Tots els calculs amb MyVector3 / MyQuaternion / MyMath; Unity nomes per llegir/escriure Transforms
// (via UnityBridge) i per a la part visual (teranyina, gizmos, text).
//
// US: posa aquest script a la capsula. Omple "platforms" amb Transforms de cubs (escalats) que
// facin de plataformes: es llegeixen un cop a Start a partir de posicio + escala.
#endregion
public class SpidermanMovement : MonoBehaviour
{
    public enum Moviment { Quiet, Corrent, Saltant, Balancejant, Caient }

    [Header("Sala (limits del moviment)")]
    public Transform roomCenter;               // null -> origen
    public float roomHalfSizeX = 5.5f;
    public float roomHalfSizeZ = 5.5f;
    public float floorY = 0.0f;
    public float ceilingY = 7.0f;              // on s'enganxen les teranyines
    public List<Transform> platforms = new List<Transform>();

    [Header("Cos")]
    public float bodyHalfHeight = 0.9f;        // capsula d'1.8 m
    public float bodyRadius = 0.3f;
    public float stepHeight = 0.3f;            // diferencies d'alcada mes petites es pugen caminant

    [Header("Aleatorietat")]
    public int seed = 0;                       // 0 = diferent a cada Play
    public float minPause = 0.1f;
    public float maxPause = 0.8f;
    public float weightRun = 1.0f;
    public float weightJump = 1.0f;
    public float weightSwing = 1.0f;
    public float changeMindPerSecond = 0.5f;   // probabilitat/s de canviar de pla mentre corre
    public float airWebPerSecond = 0.6f;       // probabilitat/s de llancar teranyina mentre cau

    [Header("Correr")]
    public float runSpeed = 5.0f;
    public float runAccel = 18.0f;
    public float maxRunTime = 4.0f;

    [Header("Saltar")]
    public float gravity = 9.81f;
    public float jumpMinDist = 1.5f;
    public float jumpMaxDist = 5.0f;
    public float jumpMinApex = 0.8f;           // alcada extra del punt mes alt del salt
    public float jumpMaxApex = 2.5f;

    [Header("Balancejar")]
    public float swingMinTime = 1.5f;
    public float swingMaxTime = 3.0f;
    public float swingKick = 5.0f;             // impuls inicial cap a l'ancoratge
    public float reelSpeed = 3.0f;             // m/s que es recull la corda
    public float minRope = 1.5f;

    [Header("Debug")]
    public bool showState = true;
    public Color webColor = Color.white;

    public Moviment State { get; private set; }
    public MyVector3 Position { get { return position; } }
    public MyVector3 Velocity { get { return velocity; } }

    // Plataforma = caixa alineada amb els eixos (nomes cal el seu "sostre" i la seva planta).
    private struct Box { public float minX, maxX, minZ, maxZ, topY; }

    private readonly List<Box> boxes = new List<Box>();
    private System.Random rng;
    private MyVector3 center;

    private MyVector3 position;
    private MyVector3 velocity;
    private MyQuaternion facing;

    private float stateTimer;
    private MyVector3 runTarget;
    private MyVector3 anchor;
    private float ropeLength;
    private float ropeTarget;

    private LineRenderer web;

    // ------------------------------------------------------------------
    void Start()
    {
        rng = seed == 0 ? new System.Random() : new System.Random(seed);
        center = roomCenter != null ? roomCenter.Pos() : MyVector3.Zero;

        foreach (Transform t in platforms)
        {
            if (t == null) continue;
            MyVector3 p = t.Pos();
            MyVector3 h = t.lossyScale.ToMy() * 0.5f;
            boxes.Add(new Box { minX = p.x - h.x, maxX = p.x + h.x, minZ = p.z - h.z, maxZ = p.z + h.z, topY = p.y + h.y });
        }

        position = transform.Pos();
        position.y = SurfaceBelow(position.x, position.z, float.MaxValue) + bodyHalfHeight;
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
            case Moviment.Quiet:       UpdateIdle(dt);     break;
            case Moviment.Corrent:     UpdateRun(dt);      break;
            case Moviment.Saltant:
            case Moviment.Caient:      UpdateAirborne(dt); break;
            case Moviment.Balancejant: UpdateSwing(dt);    break;
        }

        ApplyWalls();
        transform.SetPos(position);
        UpdateFacing(dt);
        UpdateWeb();
    }

    // ---------------------------- Estats -------------------------------

    void EnterIdle()
    {
        State = Moviment.Quiet;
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
        float total = weightRun + weightJump + weightSwing;
        float r = Rand(0.0f, total);
        if (r < weightRun) StartRun();
        else if (r < weightRun + weightJump) StartRandomJump();
        else StartSwing();
    }

    // ---- Correr ----
    void StartRun()
    {
        State = Moviment.Corrent;
        runTarget = RandomPointInRoom(0.8f);
        stateTimer = maxRunTime;
    }

    void UpdateRun(float dt)
    {
        stateTimer -= dt;

        MyVector3 toTarget = runTarget - position;
        toTarget.y = 0.0f;
        float dist = toTarget.Magnitude();

        if (dist < 0.2f || stateTimer <= 0.0f) { EnterIdle(); return; }

        // Canvi de pla sobtat: nova direccio o salt sorpresa
        if (Rand01() < changeMindPerSecond * dt)
        {
            if (Rand01() < 0.35f) { StartRandomJump(); return; }
            runTarget = RandomPointInRoom(0.8f);
        }

        // "Seek" amb frenada a l'arribar i acceleracio limitada (canvis de direccio no instantanis)
        float desiredSpeed = runSpeed * MyMath.Min(1.0f, dist / 1.5f);
        MyVector3 desired = toTarget.Normalized() * desiredSpeed;
        MyVector3 dv = desired - velocity;
        float maxDv = runAccel * dt;
        if (dv.Magnitude() > maxDv) dv = dv.Normalized() * maxDv;
        velocity = velocity + dv;
        velocity.y = 0.0f;

        MyVector3 next = position + velocity * dt;

        // Plataforma davant: hi salta a sobre
        int blocking = BlockingBox(next);
        if (blocking >= 0)
        {
            Box b = boxes[blocking];
            MyVector3 onTop = new MyVector3(MyMath.Clamp(next.x, b.minX + bodyRadius, b.maxX - bodyRadius),
                                            b.topY + bodyHalfHeight,
                                            MyMath.Clamp(next.z, b.minZ + bodyRadius, b.maxZ - bodyRadius));
            JumpTo(onTop, Rand(jumpMinApex, jumpMaxApex) * 0.5f);
            return;
        }

        position = next;

        // Si surt d'una plataforma, cau
        float ground = SurfaceBelow(position.x, position.z, Feet() + stepHeight);
        if (Feet() > ground + 0.05f) { State = Moviment.Caient; return; }
        position.y = ground + bodyHalfHeight;
    }

    // ---- Saltar ----
    void StartRandomJump()
    {
        float a = Rand(0.0f, 2.0f * MyMath.PI);
        float d = Rand(jumpMinDist, jumpMaxDist);
        MyVector3 t = ClampToRoom(position + new MyVector3(MyMath.Cos(a), 0.0f, MyMath.Sin(a)) * d, 0.8f);
        t.y = SurfaceBelow(t.x, t.z, float.MaxValue) + bodyHalfHeight;
        JumpTo(t, Rand(jumpMinApex, jumpMaxApex));
    }

    // Tir parabolic que passa per un apex a (max(y0, yt) + apexExtra) i aterra a "target":
    //   vy0 = sqrt(2 g (apex - y0))       t_pujada = vy0 / g
    //   t_baixada = sqrt(2 (apex - yt) / g)   T = t_pujada + t_baixada
    //   v_horitzontal = (target - p0)_xz / T
    void JumpTo(MyVector3 target, float apexExtra)
    {
        float y0 = position.y;
        float apex = MyMath.Max(y0, target.y) + apexExtra;
        float vy = MyMath.Sqrt(2.0f * gravity * (apex - y0));
        float T = vy / gravity + MyMath.Sqrt(2.0f * (apex - target.y) / gravity);

        MyVector3 d = target - position;
        velocity = new MyVector3(d.x / T, vy, d.z / T);
        State = Moviment.Saltant;
    }

    // Saltant i Caient comparteixen la mateixa fisica (Euler semi-implicit).
    void UpdateAirborne(float dt)
    {
        float prevFeet = Feet();
        velocity.y -= gravity * dt;

        MyVector3 next = position + velocity * dt;
        if (BlockingBox(next) >= 0)
        {
            // Xoca contra el lateral d'una plataforma: perd la velocitat horitzontal
            velocity.x = 0.0f; velocity.z = 0.0f;
            next = position + new MyVector3(0.0f, velocity.y * dt, 0.0f);
        }
        position = next;

        // Aterratge (nomes sobre superficies que eren per sota dels peus)
        float ground = SurfaceBelow(position.x, position.z, prevFeet + 0.05f);
        if (velocity.y <= 0.0f && Feet() <= ground)
        {
            position.y = ground + bodyHalfHeight;
            EnterIdle();
            return;
        }

        // Teranyina en plena caiguda
        if (velocity.y < 0.0f && Rand01() < airWebPerSecond * dt) StartSwing();
    }

    // ---- Balancejar ----
    void StartSwing()
    {
        float a = Rand(0.0f, 2.0f * MyMath.PI);
        MyVector3 dir = new MyVector3(MyMath.Cos(a), 0.0f, MyMath.Sin(a));
        anchor = ClampToRoom(position + dir * Rand(1.5f, 3.5f), 1.0f);
        anchor.y = ceilingY;

        ropeLength = MyVector3.Distance(position, anchor);

        // La corda s'escurca fins que el punt mes baix del pendol passi per sobre de totes les plataformes
        float highestTop = floorY;
        foreach (Box b in boxes) highestTop = MyMath.Max(highestTop, b.topY);
        ropeTarget = ceilingY - (highestTop + bodyHalfHeight + 0.3f);

        if (ropeLength < minRope || ropeTarget < minRope) { StartRandomJump(); return; }

        MyVector3 toAnchor = anchor - position;
        toAnchor.y = 0.0f;
        velocity = velocity + toAnchor.Normalized() * swingKick + MyVector3.Up * 2.0f;

        stateTimer = Rand(swingMinTime, swingMaxTime);
        State = Moviment.Balancejant;
    }

    // Pendol per posicions: integrem la gravetat i despres projectem sobre l'esfera de radi = corda.
    void UpdateSwing(float dt)
    {
        stateTimer -= dt;
        ropeLength = MyMath.Max(ropeTarget, ropeLength - reelSpeed * dt);

        velocity.y -= gravity * dt;
        MyVector3 prev = position;
        position = position + velocity * dt;

        MyVector3 d = position - anchor;
        float len = d.Magnitude();
        if (len > ropeLength)
        {
            MyVector3 n = d / len;
            position = anchor + n * ropeLength;
            float radial = MyVector3.Dot(velocity, n);
            if (radial > 0.0f) velocity = velocity - n * radial;   // la corda nomes estira
        }

        // No travessar el lateral de les plataformes: tornem a la x,z anterior i perdem la velocitat horitzontal
        if (BlockingBox(position) >= 0)
        {
            position.x = prev.x; position.z = prev.z;
            velocity.x = 0.0f; velocity.z = 0.0f;
        }

        // No travessar terra ni sostre de les plataformes
        float ground = SurfaceBelow(position.x, position.z, Feet() + stepHeight);
        if (Feet() < ground)
        {
            position.y = ground + bodyHalfHeight;
            if (velocity.y < 0.0f) velocity.y = 0.0f;
        }

        if (stateTimer <= 0.0f)
        {
            velocity.y += 2.0f;      // petit impuls en deixar anar
            State = Moviment.Caient;
        }
    }

    // ---------------------------- Utilitats ----------------------------

    float Feet() { return position.y - bodyHalfHeight; }

    // Superficie mes alta (terra o sostre d'una plataforma) sota (x, z) que no estigui per sobre de maxY.
    float SurfaceBelow(float x, float z, float maxY)
    {
        float h = floorY;
        foreach (Box b in boxes)
            if (x >= b.minX && x <= b.maxX && z >= b.minZ && z <= b.maxZ && b.topY <= maxY && b.topY > h)
                h = b.topY;
        return h;
    }

    // Index de la plataforma amb la qual xocaria el cos a "p" (-1 si cap).
    int BlockingBox(MyVector3 p)
    {
        float feet = p.y - bodyHalfHeight;
        for (int i = 0; i < boxes.Count; i++)
        {
            Box b = boxes[i];
            bool inside = p.x > b.minX - bodyRadius && p.x < b.maxX + bodyRadius &&
                          p.z > b.minZ - bodyRadius && p.z < b.maxZ + bodyRadius;
            if (inside && b.topY > feet + stepHeight) return i;
        }
        return -1;
    }

    void ApplyWalls()
    {
        float minX = center.x - roomHalfSizeX + bodyRadius, maxX = center.x + roomHalfSizeX - bodyRadius;
        float minZ = center.z - roomHalfSizeZ + bodyRadius, maxZ = center.z + roomHalfSizeZ - bodyRadius;
        float bounce = State == Moviment.Corrent ? 0.0f : -0.3f;

        if (position.x < minX) { position.x = minX; if (velocity.x < 0) velocity.x *= bounce; }
        if (position.x > maxX) { position.x = maxX; if (velocity.x > 0) velocity.x *= bounce; }
        if (position.z < minZ) { position.z = minZ; if (velocity.z < 0) velocity.z *= bounce; }
        if (position.z > maxZ) { position.z = maxZ; if (velocity.z > 0) velocity.z *= bounce; }

        float maxY = ceilingY - bodyHalfHeight;
        if (position.y > maxY) { position.y = maxY; if (velocity.y > 0) velocity.y = 0.0f; }
    }

    MyVector3 RandomPointInRoom(float margin)
    {
        MyVector3 p = new MyVector3(center.x + Rand(-roomHalfSizeX + margin, roomHalfSizeX - margin), position.y,
                                    center.z + Rand(-roomHalfSizeZ + margin, roomHalfSizeZ - margin));
        return p;
    }

    MyVector3 ClampToRoom(MyVector3 p, float margin)
    {
        p.x = MyMath.Clamp(p.x, center.x - roomHalfSizeX + margin, center.x + roomHalfSizeX - margin);
        p.z = MyMath.Clamp(p.z, center.z - roomHalfSizeZ + margin, center.z + roomHalfSizeZ - margin);
        return p;
    }

    // Mira cap on es mou (gir nomes al voltant de Y), suavitzat amb SLERP.
    void UpdateFacing(float dt)
    {
        MyVector3 flat = new MyVector3(velocity.x, 0.0f, velocity.z);
        if (flat.Magnitude() > 0.3f)
        {
            float yaw = MyMath.Atan2(flat.x, flat.z);
            MyQuaternion target = MyQuaternion.AngleAxis(yaw, MyVector3.Up);
            facing = MyQuaternion.NormalizeSafe(Interpolation.SLERP(facing, target, MyMath.Min(1.0f, 10.0f * dt), true));
        }
        transform.SetRot(facing);
    }

    float Rand01() { return (float)rng.NextDouble(); }
    float Rand(float a, float b) { return a + (b - a) * Rand01(); }

    // ---------------------------- Visual -------------------------------

    void CreateWeb()
    {
        GameObject go = new GameObject("Teranyina");
        go.transform.SetParent(transform, false);
        web = go.AddComponent<LineRenderer>();
        web.positionCount = 2;
        web.startWidth = 0.03f;
        web.endWidth = 0.03f;
        web.useWorldSpace = true;
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        Material mat = new Material(sh);
        mat.color = webColor;
        web.material = mat;
        web.enabled = false;
    }

    void UpdateWeb()
    {
        bool on = State == Moviment.Balancejant;
        web.enabled = on;
        if (!on) return;
        web.SetPosition(0, (position + MyVector3.Up * (bodyHalfHeight * 0.7f)).ToUnity());
        web.SetPosition(1, anchor.ToUnity());
    }

    void OnDrawGizmos()
    {
        MyVector3 c = roomCenter != null ? roomCenter.Pos() : MyVector3.Zero;
        Gizmos.color = new Color(0.2f, 1.0f, 0.2f, 0.4f);
        Gizmos.DrawWireCube(new MyVector3(c.x, (floorY + ceilingY) * 0.5f, c.z).ToUnity(),
                            new Vector3(roomHalfSizeX * 2.0f, ceilingY - floorY, roomHalfSizeZ * 2.0f));

        if (!Application.isPlaying) return;
        if (State == Moviment.Corrent)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(runTarget.ToUnity(), 0.2f);
        }
        if (State == Moviment.Balancejant)
        {
            Gizmos.color = Color.white;
            Gizmos.DrawWireSphere(anchor.ToUnity(), 0.15f);
        }
    }
}
