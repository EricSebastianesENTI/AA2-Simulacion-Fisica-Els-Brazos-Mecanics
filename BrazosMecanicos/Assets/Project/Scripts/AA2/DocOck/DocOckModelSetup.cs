using System.Collections.Generic;
using UnityEngine;

// Monta el Dr. Octopus sobre el MODELO 3D. Ponlo en la RAIZ del modelo (el prefab del FBX).
//
// Al empezar:
//  1) Encuentra los 4 brazos: cadenas largas de huesos que empiezan en un hueso "Bone"
//     (en el FBX: Armature, Armature.002, .003, .004, hijos de mixamorig:Spine2).
//     Los 2 cuyas puntas quedan mas abajo son PATAS; los otros 2, PINZAS.
//     (O arrastralos tu a las listas si prefieres elegirlos a mano.)
//  2) Encuentra las 4 pinzas ("pince ...") y asigna a cada brazo la mas cercana a su punta.
//  3) Crea "BodyFrame": un hijo de la raiz mirando hacia delante (Z) con Y arriba,
//     que usan los controladores como referencia del cuerpo.
//  4) Anade a cada brazo: TentacleArm (modo huesos) + ModelGripper, y a las pinzas
//     GrabArmController.
//
// Tambien desactiva la camara que trae el FBX (de Blender), que taparia a la Main Camera.
//
// Cada frame: si NO hay DocOckController, mantiene los pies de las patas en su sitio.
// (Con DocOckController, las patas caminan.)
public class DocOckModelSetup : MonoBehaviour
{
    [Header("Brazos (vacio = deteccion automatica)")]
    [Tooltip("Nodo padre del primer hueso de cada brazo (p. ej. 'Armature', 'Armature.004').")]
    public List<Transform> grabArmRoots = new List<Transform>();
    public List<Transform> legArmRoots = new List<Transform>();
    public int minBonesPerArm = 20;
    public int controlSegments = 6;

    [Header("Cuerpo")]
    [Tooltip("Hueso de referencia del pecho (vacio = se busca 'Spine2').")]
    public Transform chestBone;
    public bool flipForward = false;
    [Tooltip("Donde llevan las pinzas al Home Aranya (en BodyFrame: X derecha, Y arriba, Z delante).")]
    public Vector3 holdPointLocal = new Vector3(0.0f, 1.7f, 1.3f);

    [Header("Objetivo")]
    public Grabbable target;
    public Vector3 aimOffsetArmA = new Vector3(0.0f, 0.25f, 0.0f);    // tronco
    public Vector3 aimOffsetArmB = new Vector3(0.0f, -0.35f, 0.0f);   // piernas

    [Header("Suelo y patas")]
    public bool autoFloor = true;          // suelo = altura de la raiz del modelo
    public float floorY = 0.0f;
    public bool plantFeet = true;

    public Transform BodyFrame { get; private set; }
    public List<TentacleArm> GrabArms { get; private set; }
    public List<TentacleArm> LegArms { get; private set; }

    private readonly List<MyVector3> footholds = new List<MyVector3>();

    void Start()
    {
        // El FBX trae la camara de la escena de Blender ("Camera"). Unity la importa dentro
        // del modelo y puede tapar a la Main Camera: la desactivamos.
        foreach (Camera c in GetComponentsInChildren<Camera>())
        {
            c.enabled = false;
            Debug.Log("DocOckModelSetup: desactivada la camara '" + c.name + "' que venia dentro del modelo.");
        }

        if (autoFloor) floorY = transform.position.y;
        if (target == null) target = FindFirstObjectByType<Grabbable>();

        if (grabArmRoots.Count == 0 && legArmRoots.Count == 0) DetectArms();
        CreateBodyFrame();

        List<Transform> pinces = FindPinces();
        GrabArms = new List<TentacleArm>();
        LegArms = new List<TentacleArm>();

        for (int i = 0; i < grabArmRoots.Count; i++)
        {
            TentacleArm arm = SetupArm(grabArmRoots[i], TentacleArm.ArmRole.Grab, pinces);
            GrabArmController c = arm.gameObject.AddComponent<GrabArmController>();
            c.target = target;
            c.body = BodyFrame;
            c.holdPointLocal = holdPointLocal;
            c.aimOffset = (i == 0) ? aimOffsetArmA : aimOffsetArmB;
            GrabArms.Add(arm);
        }

        for (int i = 0; i < legArmRoots.Count; i++)
        {
            TentacleArm arm = SetupArm(legArmRoots[i], TentacleArm.ArmRole.Leg, pinces);
            LegArms.Add(arm);
            MyVector3 tip = arm.RestTipPosition;
            footholds.Add(new MyVector3(tip.x, floorY, tip.z));
        }
    }

    // ---------------- Deteccion ----------------

    void DetectArms()
    {
        List<Transform> roots = new List<Transform>();
        foreach (Transform t in GetComponentsInChildren<Transform>())
        {
            if (t.childCount == 0) continue;
            Transform first = t.GetChild(0);
            if (!first.name.StartsWith("Bone")) continue;
            if (t.name.StartsWith("Bone")) continue;          // queremos el nodo padre, no un hueso
            if (ChainLength(first) >= minBonesPerArm) roots.Add(t);
        }

        // Ordenar por la altura de la punta: las 2 mas bajas son patas
        roots.Sort((a, b) => TipOf(a.GetChild(0)).position.y.CompareTo(TipOf(b.GetChild(0)).position.y));
        for (int i = 0; i < roots.Count; i++)
        {
            if (i < 2) legArmRoots.Add(roots[i]);
            else grabArmRoots.Add(roots[i]);
        }
        Debug.Log("DocOckModelSetup: " + roots.Count + " brazos encontrados. Patas: " + Names(legArmRoots) +
                  "  Pinzas: " + Names(grabArmRoots));
    }

    static int ChainLength(Transform t)
    {
        int n = 0;
        for (; t != null; t = t.childCount > 0 ? t.GetChild(0) : null) n++;
        return n;
    }

    static Transform TipOf(Transform t)
    {
        while (t.childCount > 0) t = t.GetChild(0);
        return t;
    }

    static string Names(List<Transform> list)
    {
        string s = "";
        foreach (Transform t in list) s += "'" + t.name + "' ";
        return s;
    }

    List<Transform> FindPinces()
    {
        List<Transform> list = new List<Transform>();
        foreach (Transform t in GetComponentsInChildren<Transform>())
            if (t.name.Trim().ToLower().StartsWith("pince")) list.Add(t);
        return list;
    }

    void CreateBodyFrame()
    {
        if (chestBone == null)
            foreach (Transform t in GetComponentsInChildren<Transform>())
                if (t.name.EndsWith("Spine2")) { chestBone = t; break; }

        // Delante = desde las bases de los brazos (espalda) hacia el pecho, en horizontal
        MyVector3 bases = MyVector3.Zero;
        int n = 0;
        foreach (Transform r in grabArmRoots) { bases = bases + r.GetChild(0).Pos(); n++; }
        foreach (Transform r in legArmRoots) { bases = bases + r.GetChild(0).Pos(); n++; }

        MyVector3 forward = transform.Rot() * MyVector3.Forward;
        if (chestBone != null && n > 0)
        {
            MyVector3 d = chestBone.Pos() - bases / n;
            d = new MyVector3(d.x, 0.0f, d.z);
            if (d.Magnitude() > 1e-4f) forward = d.Normalized();
        }
        if (flipForward) forward = -forward;

        GameObject go = new GameObject("BodyFrame");
        go.transform.SetParent(transform, false);
        go.transform.position = transform.position;
        // Giro alrededor de Y que lleva +Z a "forward" (los dos son horizontales)
        go.transform.rotation = MyQuaternion.FromToRotation(MyVector3.Forward, forward).ToUnity();
        BodyFrame = go.transform;
    }

    TentacleArm SetupArm(Transform armRoot, TentacleArm.ArmRole role, List<Transform> pinces)
    {
        TentacleArm arm = armRoot.gameObject.AddComponent<TentacleArm>();
        arm.role = role;
        arm.boneChainRoot = armRoot.GetChild(0);
        arm.controlSegments = controlSegments;
        arm.settings = (role == TentacleArm.ArmRole.Leg) ? TentacleArmSettings.Leg() : TentacleArmSettings.Grab();
        arm.settings.floorY = floorY;

        // Pinza mas cercana a la punta (en la pose del modelo)
        MyVector3 tip = arm.RestTipPosition;
        Transform best = null;
        float bestD = float.MaxValue;
        foreach (Transform p in pinces)
        {
            float d = MyVector3.Distance(p.Pos(), tip);
            if (d < bestD) { bestD = d; best = p; }
        }
        if (best != null)
        {
            pinces.Remove(best);
            ModelGripper g = armRoot.gameObject.AddComponent<ModelGripper>();
            g.pince = best;
            g.Init();   // ahora, con brazo y pinza todavia en la pose del modelo
        }
        return arm;
    }

    // ---------------- Cada frame ----------------

    void Update()
    {
        // Si hay DocOckController, las patas las mueve el (andando)
        if (!plantFeet || LegArms == null || GetComponent<DocOckController>() != null) return;
        float dt = Time.deltaTime;
        for (int i = 0; i < LegArms.Count; i++) LegArms[i].Step(footholds[i], dt);
    }

    void OnGUI()
    {
        if (GrabArms == null) return;
        float y = 10;
        foreach (TentacleArm a in GrabArms)
        {
            GrabArmController c = a.GetComponent<GrabArmController>();
            ModelGripper g = a.GetComponent<ModelGripper>();
            GUI.Label(new Rect(10, y, 600, 22), a.name + "  estado: " + (c != null ? c.State.ToString() : "-") +
                      "   dedos en contacto: " + (g != null ? g.FingersInContact : 0) + "/3   extension: " + a.Extension.ToString("F2"));
            y += 20;
        }
        for (int i = 0; i < LegArms.Count; i++, y += 20)
            GUI.Label(new Rect(10, y, 600, 22), LegArms[i].name + "  deslizamiento del pie: " +
                      (MyVector3.Distance(LegArms[i].TipPosition, footholds[i]) * 100.0f).ToString("F1") + " cm");
        if (target != null)
            GUI.Label(new Rect(10, y, 600, 22), "Home Aranya: " + (target.IsHeld ? "AGARRADO por " + target.Holder.name : "libre"));
    }

    void OnDrawGizmos()
    {
        Gizmos.color = Color.green;
        foreach (MyVector3 f in footholds) Gizmos.DrawWireSphere(f.ToUnity(), 0.12f);
        if (BodyFrame != null)
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(BodyFrame.TransformPoint(holdPointLocal), 0.2f);
            Gizmos.color = Color.blue;
            Gizmos.DrawLine(BodyFrame.position + Vector3.up, BodyFrame.position + Vector3.up + BodyFrame.forward);
        }
    }
}