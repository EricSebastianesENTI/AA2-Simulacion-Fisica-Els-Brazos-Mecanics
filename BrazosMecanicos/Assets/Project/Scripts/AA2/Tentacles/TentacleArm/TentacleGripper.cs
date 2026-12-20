using UnityEngine;

// Pinca visual a la punta d'un TentacleArm. Tota la logica es a GripperRig (C# pur).
// S'executa despres dels bracos (DefaultExecutionOrder) per llegir la punta ja actualitzada.
//
// Ordres (les dona GrabArmController):
//   SetOpenness(1)          -> oberta
//   SetOpenness(0.35)       -> mig tancada (repos)
//   CloseAround(centre, r)  -> es tanca fins tocar l'esfera
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(TentacleArm))]
public class TentacleGripper : MonoBehaviour, IGripper
{
    [Header("Geometria")]
    public int fingerCount = 3;
    public float palmRadius = 0.15f;
    public float phalanxLength = 0.25f;
    public float fingerThickness = 0.06f;

    [Header("Angles (graus)")]
    public float openAngleDeg = -35.0f;
    public float closedAngle1Deg = 5.0f;
    public float closedAngle2Deg = 30.0f;

    [Header("Velocitat")]
    public float closeSpeed = 4.0f;
    public float openSpeed = 3.0f;

    [Header("Visual")]
    public Color palmColor = new Color(0.30f, 0.32f, 0.36f);
    public Color fingerColor = new Color(0.55f, 0.57f, 0.60f);

    public bool IsClosed { get { return rig != null && rig.IsClosed; } }
    public int FingersInContact { get { return rig != null ? rig.FingersInContact : 0; } }
    public float GraspStandoff { get { EnsureInit(); return rig.GraspStandoff; } }

    // La pinza procedural esta en la punta y mira en la direccion del ultimo segmento (+Y)
    public MyVector3 GraspOffsetLocal(float radius) { EnsureInit(); return MyVector3.Up * (radius + rig.GraspStandoff); }
    public MyVector3 PalmAxisLocal { get { return MyVector3.Up; } }

    public MyVector3 GraspCenter(float radius)
    {
        EnsureInit();
        return rig.PalmPosition + (rig.PalmRotation * MyVector3.Up) * (radius + rig.GraspStandoff);
    }

    private TentacleArm arm;
    private GripperRig rig;
    private Transform palm;
    private Transform[] phalanx1;
    private Transform[] phalanx2;

    void EnsureInit()
    {
        if (rig != null) return;

        arm = GetComponent<TentacleArm>();
        rig = new GripperRig(fingerCount);
        ApplySettings();
        rig.SetOpenness(0.65f);

        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        Material palmMat = new Material(sh); palmMat.color = palmColor;
        Material fingerMat = new Material(sh); fingerMat.color = fingerColor;

        Transform container = new GameObject(name + "_Gripper").transform;
        palm = CreatePart(PrimitiveType.Cylinder, "Palm", palmMat, container);
        phalanx1 = new Transform[fingerCount];
        phalanx2 = new Transform[fingerCount];
        for (int i = 0; i < fingerCount; i++)
        {
            phalanx1[i] = CreatePart(PrimitiveType.Cylinder, "Finger" + i + "_A", fingerMat, container);
            phalanx2[i] = CreatePart(PrimitiveType.Cylinder, "Finger" + i + "_B", fingerMat, container);
        }
    }

    static Transform CreatePart(PrimitiveType type, string partName, Material mat, Transform parent)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = partName;
        Destroy(go.GetComponent<Collider>());
        go.GetComponent<Renderer>().material = mat;
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    void ApplySettings()
    {
        rig.palmRadius = palmRadius;
        rig.phalanxLength = phalanxLength;
        rig.openAngleDeg = openAngleDeg;
        rig.closedAngle1Deg = closedAngle1Deg;
        rig.closedAngle2Deg = closedAngle2Deg;
        rig.closeSpeed = closeSpeed;
        rig.openSpeed = openSpeed;
    }

    void Start() { EnsureInit(); }

    // ---------------- Ordres ----------------
    public void SetOpenness(float openness) { EnsureInit(); rig.SetOpenness(openness); }
    public void CloseAround(MyVector3 center, float radius) { EnsureInit(); rig.CloseAround(center, radius); }

    void LateUpdate()
    {
        EnsureInit();
        ApplySettings();
        rig.Update(arm.TipPosition, arm.TipRotation, Time.deltaTime);

        // Palmell: disc pla a la punta, perpendicular al tentacle
        float d = 2.0f * palmRadius + fingerThickness;
        palm.SetPos(rig.PalmPosition);
        palm.SetRot(rig.PalmRotation);
        palm.localScale = new Vector3(d, 0.03f, d);

        for (int i = 0; i < fingerCount; i++)
        {
            PlaceSegment(phalanx1[i], rig.fingerBase[i], rig.fingerMid[i], rig.phalanx1Rot[i]);
            PlaceSegment(phalanx2[i], rig.fingerMid[i], rig.fingerTip[i], rig.phalanx2Rot[i]);
        }
    }

    void PlaceSegment(Transform seg, MyVector3 a, MyVector3 b, MyQuaternion rot)
    {
        seg.SetPos((a + b) * 0.5f);
        seg.SetRot(rot);
        seg.localScale = new Vector3(fingerThickness, phalanxLength * 0.5f, fingerThickness);
    }
}