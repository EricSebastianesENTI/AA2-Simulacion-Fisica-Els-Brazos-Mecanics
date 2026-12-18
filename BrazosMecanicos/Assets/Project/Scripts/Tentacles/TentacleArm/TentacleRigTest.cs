using System.Collections.Generic;
using UnityEngine;

// Prova dels PASSOS 5 i 7: el Dr. Octopus amb 4 bracos.
//   - 2 CAMES: el peu es queda clavat al terra mentre el cos es balanceja.
//   - 2 PINCES: GrabArmController + TentacleGripper. Detecten l'objectiu, el persegueixen,
//               l'agafen, el porten davant del cos i el deixen anar.
//   - Objectiu de prova: una esfera amb Grabbable que creua per davant (i s'atura mentre
//     l'aguanten). Quan tingueu el vostre Home Aranya, poseu-li Grabbable i arrossegueu-lo
//     al camp "target" (i desactiveu "moveTestTarget").
//
// US:
//  1. Crea una Capsule (el cos del Dr. Octopus) a uns 1.4 m d'altura, mirant cap a +Z,
//     i posa-hi aquest script. Play.
//  2. A pantalla: estat de cada pinca i lliscament dels peus.
public class TentacleRigTest : MonoBehaviour
{
    [Header("Bracos")]
    public bool autoCreateArms = true;
    public List<TentacleArm> grabArms = new List<TentacleArm>();
    public List<TentacleArm> legArms = new List<TentacleArm>();

    [Header("Objectiu")]
    public Grabbable target;
    public bool moveTestTarget = true;
    public float targetSpeed = 2.0f;       // m/s
    public float targetRange = 9.0f;       // va i ve entre -range i +range (eix X local)
    public float targetDistance = 2.0f;    // per davant del cos (eix Z local)
    public float targetHeight = 0.6f;      // per sobre del cos
    public float targetWave = 0.6f;        // amplitud de l'ona vertical

    [Header("Moviment del cos (per provar les cames)")]
    public bool moveBody = true;
    public float swayAmplitude = 0.3f;
    public float bobAmplitude = 0.15f;
    public float bodyFrequency = 1.0f;

    [Header("Cames")]
    public float floorY = 0.0f;
    public float footSideDistance = 1.6f;
    public float footBackDistance = 0.6f;

    private readonly List<MyVector3> footholds = new List<MyVector3>();
    private MyVector3 bodyStart;
    private MyQuaternion bodyStartRot;
    private float time = 0.0f;
    private float targetDir = -1.0f;
    private float targetPhase = 0.0f;

    void Start()
    {
        bodyStart = transform.Pos();
        bodyStartRot = transform.Rot();

        if (target == null) target = CreateTestTarget();
        if (autoCreateArms && grabArms.Count == 0 && legArms.Count == 0) CreateArms();

        // Punts de recolzament fixos de les cames, al terra, al costat i una mica enrere
        for (int i = 0; i < legArms.Count; i++)
        {
            float side = (legArms[i].transform.localPosition.x >= 0.0f) ? 1.0f : -1.0f;
            MyVector3 p = bodyStart + bodyStartRot * new MyVector3(side * footSideDistance, 0.0f, -footBackDistance);
            footholds.Add(new MyVector3(p.x, floorY, p.z));
        }
    }

    // ---------------- Creacio automatica ----------------

    Grabbable CreateTestTarget()
    {
        GameObject t = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        t.name = "SpiderMan_Test";
        Destroy(t.GetComponent<Collider>());
        t.transform.localScale = new Vector3(0.4f, 0.5f, 0.4f);   // ~1 m d'alt
        t.transform.position = (bodyStart + bodyStartRot * new MyVector3(targetRange, targetHeight, targetDistance)).ToUnity();
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        Material m = new Material(sh);
        m.color = new Color(0.8f, 0.1f, 0.1f);
        t.GetComponent<Renderer>().material = m;
        return t.AddComponent<Grabbable>();
    }

    void CreateArms()
    {
        // Esquena = -Z local. Pinces a dalt, cames a baix.
        TentacleArm gl = CreateArm("Arm_Grab_L", new MyVector3(-0.3f, 0.5f, -0.35f), new MyVector3(-0.5f, 0.7f, -0.5f), TentacleArm.ArmRole.Grab);
        TentacleArm gr = CreateArm("Arm_Grab_R", new MyVector3(0.3f, 0.5f, -0.35f), new MyVector3(0.5f, 0.7f, -0.5f), TentacleArm.ArmRole.Grab);
        // Un agafa pel tors i l'altre per les cames
        gl.GetComponent<GrabArmController>().aimOffset = new Vector3(0.0f, 0.25f, 0.0f);
        gr.GetComponent<GrabArmController>().aimOffset = new Vector3(0.0f, -0.35f, 0.0f);
        grabArms.Add(gl);
        grabArms.Add(gr);

        legArms.Add(CreateArm("Arm_Leg_L", new MyVector3(-0.3f, 0.1f, -0.35f), new MyVector3(-0.7f, -0.5f, -0.5f), TentacleArm.ArmRole.Leg));
        legArms.Add(CreateArm("Arm_Leg_R", new MyVector3(0.3f, 0.1f, -0.35f), new MyVector3(0.7f, -0.5f, -0.5f), TentacleArm.ArmRole.Leg));
    }

    TentacleArm CreateArm(string armName, MyVector3 localPos, MyVector3 localDir, TentacleArm.ArmRole role)
    {
        GameObject go = new GameObject(armName);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPos.ToUnity();
        // El segment en repos apunta en +Y: girem +Y cap a la direccio desitjada
        go.transform.localRotation = MyQuaternion.FromToRotation(MyVector3.Up, localDir).ToUnity();

        TentacleArm arm = go.AddComponent<TentacleArm>();
        arm.role = role;
        if (role == TentacleArm.ArmRole.Leg)
        {
            arm.settings = TentacleArmSettings.Leg();
            arm.segmentColor = new Color(0.25f, 0.27f, 0.30f);
        }
        else
        {
            arm.settings = TentacleArmSettings.Grab();
            go.AddComponent<TentacleGripper>();
            GrabArmController c = go.AddComponent<GrabArmController>();
            c.target = target;
            c.body = transform;
            c.restBlend = 0.45f;   // brazo procedural: en reposo, a media longitud
        }
        arm.settings.floorY = floorY;
        return arm;
    }

    // ---------------- Cada frame ----------------

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0.0f) return;
        time += dt;

        // 1) Cos (els fills -bases dels bracos- el segueixen sols)
        if (moveBody)
        {
            float w = 2.0f * MyMath.PI * bodyFrequency;
            transform.SetPos(bodyStart + new MyVector3(swayAmplitude * MyMath.Sin(w * time),
                                                       bobAmplitude * MyMath.Sin(2.0f * w * time),
                                                       0.0f));
        }

        // 2) Objectiu de prova: creua per davant fent ones; quiet mentre l'aguanten.
        //    Es mou de manera continua des d'on es (com ho faria el vostre Home Aranya).
        if (moveTestTarget && target != null && !target.IsHeld)
        {
            MyVector3 local = MyQuaternion.Inverse(bodyStartRot) * (target.transform.Pos() - bodyStart);
            if (local.x < -targetRange) targetDir = 1.0f;
            if (local.x > targetRange) targetDir = -1.0f;
            targetPhase += dt;

            float desiredY = targetHeight + targetWave * MyMath.Sin(targetPhase * 3.0f);
            local.x += targetDir * targetSpeed * dt;
            local.y += MyMath.Clamp(desiredY - local.y, -targetSpeed * dt, targetSpeed * dt);
            local.z += MyMath.Clamp(targetDistance - local.z, -targetSpeed * dt, targetSpeed * dt);

            target.transform.SetPos(bodyStart + bodyStartRot * local);
        }

        // 3) Cames: el peu al punt de recolzament
        //    (les pinces les mou cadascuna el seu GrabArmController)
        for (int i = 0; i < legArms.Count; i++)
            legArms[i].Step(footholds[i], dt);
    }

    void OnGUI()
    {
        float y = 10;
        for (int i = 0; i < grabArms.Count; i++, y += 20)
        {
            GrabArmController c = grabArms[i].GetComponent<GrabArmController>();
            TentacleGripper g = grabArms[i].GetComponent<TentacleGripper>();
            GUI.Label(new Rect(10, y, 600, 22), grabArms[i].name + "  estat: " + (c != null ? c.State.ToString() : "-") +
                      "   dits en contacte: " + (g != null ? g.FingersInContact : 0) + "/3" +
                      "   extensio: " + grabArms[i].Extension.ToString("F2"));
        }
        for (int i = 0; i < legArms.Count && i < footholds.Count; i++, y += 20)
            GUI.Label(new Rect(10, y, 600, 22), legArms[i].name + "  lliscament del peu: " +
                      (MyVector3.Distance(legArms[i].TipPosition, footholds[i]) * 100.0f).ToString("F1") + " cm");
        if (target != null)
            GUI.Label(new Rect(10, y, 600, 22), "Home Aranya: " + (target.IsHeld ? "AGAFAT per " + target.Holder.name : "lliure"));
    }

    void OnDrawGizmos()
    {
        Gizmos.color = Color.green;
        foreach (MyVector3 f in footholds) Gizmos.DrawWireSphere(f.ToUnity(), 0.12f);
    }
}