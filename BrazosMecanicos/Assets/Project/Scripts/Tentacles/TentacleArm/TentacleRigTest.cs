using System.Collections.Generic;
using UnityEngine;

// Prova del PAS 5: 4 TentacleArm sobre un cos que es mou.
//   - 2 CAMES: el peu es queda clavat al terra mentre el cos es balanceja.
//   - 2 PINCES: persegueixen l'objectiu (amb TargetTracker) si es a l'abast;
//               si no, tornen a una postura de repos.
//
// US:
//  1. Crea una Capsule (el cos del Dr. Octopus) a uns 1.4 m d'altura,
//     mirant cap a +Z, i posa-hi aquest script.
//  2. Play. Si "autoCreateArms" esta activat, es creen 4 fills amb TentacleArm
//     a l'esquena (o fes-los tu i arrossega'ls a les llistes).
//  3. Mou l'objectiu (Manual) o deixa'l en Orbit.
public class TentacleRigTest : MonoBehaviour
{
    public enum TargetMode { Manual, Orbit }

    [Header("Bracos")]
    public bool autoCreateArms = true;
    public List<TentacleArm> grabArms = new List<TentacleArm>();
    public List<TentacleArm> legArms = new List<TentacleArm>();

    [Header("Objectiu de les pinces")]
    public Transform target;
    public TargetMode targetMode = TargetMode.Orbit;
    public float orbitRadius = 2.5f;
    public float orbitSpeed = 0.8f;
    public float grabSideOffset = 0.3f;   // cada pinca apunta una mica a un costat

    [Header("Moviment del cos (per provar les cames)")]
    public bool moveBody = true;
    public float swayAmplitude = 0.3f;    // m, de costat a costat
    public float bobAmplitude = 0.15f;    // m, amunt i avall
    public float bodyFrequency = 1.0f;    // Hz

    [Header("Cames")]
    public float floorY = 0.0f;
    public float footSideDistance = 1.6f;
    public float footBackDistance = 0.6f;

    private readonly List<TargetTracker> trackers = new List<TargetTracker>();
    private readonly List<MyVector3> footholds = new List<MyVector3>();
    private MyVector3 bodyStart;
    private float time = 0.0f;

    void Start()
    {
        bodyStart = transform.Pos();

        if (autoCreateArms && grabArms.Count == 0 && legArms.Count == 0) CreateArms();

        if (target == null)
        {
            GameObject t = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            t.name = "Target";
            Destroy(t.GetComponent<Collider>());
            t.transform.localScale = Vector3.one * 0.4f;
            t.transform.position = transform.position + transform.forward * 2.0f + Vector3.up;
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            Material m = new Material(sh);
            m.color = Color.red;
            t.GetComponent<Renderer>().material = m;
            target = t.transform;
        }

        // Un tracker per pinca
        foreach (TentacleArm arm in grabArms)
        {
            TargetTracker tr = new TargetTracker();
            tr.Reset(arm.TipPosition);
            trackers.Add(tr);
        }

        // Punts de recolzament fixos de les cames, al terra, al costat i una mica enrere
        MyQuaternion bodyRot = transform.Rot();
        for (int i = 0; i < legArms.Count; i++)
        {
            float side = (legArms[i].transform.localPosition.x >= 0.0f) ? 1.0f : -1.0f;
            MyVector3 local = new MyVector3(side * footSideDistance, 0.0f, -footBackDistance);
            MyVector3 p = bodyStart + bodyRot * local;
            footholds.Add(new MyVector3(p.x, floorY, p.z));
        }
    }

    // ---------------- Creacio automatica ----------------

    void CreateArms()
    {
        // Esquena = -Z local. Pinces a dalt, cames a baix.
        grabArms.Add(CreateArm("Arm_Grab_L", new MyVector3(-0.3f, 0.5f, -0.35f), new MyVector3(-0.5f, 0.7f, -0.5f), TentacleArm.ArmRole.Grab));
        grabArms.Add(CreateArm("Arm_Grab_R", new MyVector3(0.3f, 0.5f, -0.35f), new MyVector3(0.5f, 0.7f, -0.5f), TentacleArm.ArmRole.Grab));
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

        // 2) Objectiu
        if (targetMode == TargetMode.Orbit)
        {
            float a = time * orbitSpeed;
            MyVector3 c = bodyStart + new MyVector3(0.0f, 0.5f, 0.0f);
            target.SetPos(c + new MyVector3(orbitRadius * MyMath.Sin(a),
                                            0.8f * MyMath.Sin(2.0f * a),
                                            orbitRadius * MyMath.Cos(a)));
        }

        // 3) Cames: el peu al punt de recolzament
        for (int i = 0; i < legArms.Count; i++)
            legArms[i].Step(footholds[i], dt);

        // 4) Pinces: perseguir si es a l'abast; si no, repos
        MyVector3 spidey = target.Pos();
        MyVector3 right = transform.Rot() * MyVector3.Right;

        for (int i = 0; i < grabArms.Count; i++)
        {
            TentacleArm arm = grabArms[i];
            float side = (arm.transform.localPosition.x >= 0.0f) ? 1.0f : -1.0f;
            MyVector3 aim = spidey + right * (side * grabSideOffset);

            MyVector3 desired;
            if (arm.IsReachable(aim, 0.2f))
            {
                desired = aim;
            }
            else
            {
                // Repos: a mig abast en la direccio de la base
                MyVector3 baseDir = arm.transform.Rot() * MyVector3.Up;
                desired = arm.BasePosition + baseDir * (0.5f * arm.Chain.RestLength());
            }

            MyVector3 goal = trackers[i].Update(desired, arm.TipPosition, dt);
            arm.Step(goal, dt);
        }
    }

    void OnGUI()
    {
        float y = 10;
        for (int i = 0; i < legArms.Count && i < footholds.Count; i++, y += 20)
            GUI.Label(new Rect(10, y, 500, 22), legArms[i].name + "  lliscament del peu: " +
                      (MyVector3.Distance(legArms[i].TipPosition, footholds[i]) * 100.0f).ToString("F1") + " cm");
        for (int i = 0; i < grabArms.Count; i++, y += 20)
            GUI.Label(new Rect(10, y, 500, 22), grabArms[i].name + "  distancia a l'objectiu: " +
                      MyVector3.Distance(grabArms[i].TipPosition, target.Pos()).ToString("F2") + " m   extensio: " +
                      grabArms[i].Extension.ToString("F2"));
    }

    void OnDrawGizmos()
    {
        Gizmos.color = Color.green;
        foreach (MyVector3 f in footholds) Gizmos.DrawWireSphere(f.ToUnity(), 0.12f);
    }
}