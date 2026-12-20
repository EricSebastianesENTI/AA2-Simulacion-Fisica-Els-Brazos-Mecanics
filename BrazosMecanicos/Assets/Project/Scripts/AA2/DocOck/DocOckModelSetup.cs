using System.Collections.Generic;
using UnityEngine;

public class DocOckModelSetup : MonoBehaviour
{
    [Header("Brazos (vacio = deteccion automatica)")]
    [Tooltip("Nodo padre del primer hueso de cada brazo (p. ej. 'Armature', 'Armature.004').")]
    public List<Transform> grabArmRoots = new List<Transform>();
    public List<Transform> legArmRoots = new List<Transform>();
    public int minBonesPerArm = 20;
    public int controlSegments = 6;

    [Header("Cuerpo")]
    [Tooltip("Hueso del pecho (vacio = se busca 'Spine2').")]
    public Transform chestBone;
    public bool flipForward = false;
    [Tooltip("Donde llevan las pinzas al Home Aranya (en BodyFrame: X derecha, Y arriba, Z delante).")]
    public Vector3 holdPointInBody = new Vector3(0.0f, 1.7f, 1.3f);

    [Header("Objetivo")]
    public Grabbable target;
    public Vector3 firstGrabArmAimOffset = new Vector3(0.0f, 0.25f, 0.0f);    // tronco
    public Vector3 secondGrabArmAimOffset = new Vector3(0.0f, -0.35f, 0.0f);  // piernas

    public Transform BodyFrame { get; private set; }       // Z delante, Y arriba
    public List<TentacleArm> GrabArms { get; private set; }
    public List<TentacleArm> LegArms { get; private set; }
    public float FloorHeight { get; private set; }

    void Start()
    {
        DisableModelCameras();

        FloorHeight = transform.position.y;
        if (target == null) target = FindFirstObjectByType<Grabbable>();

        if (grabArmRoots.Count == 0 && legArmRoots.Count == 0) DetectArms();
        CreateBodyFrame();

        List<Transform> pincerNodes = FindPincerNodes();
        GrabArms = new List<TentacleArm>();
        LegArms = new List<TentacleArm>();

        for (int i = 0; i < grabArmRoots.Count; i++)
        {
            TentacleArm arm = SetupArm(grabArmRoots[i], TentacleArm.ArmRole.Grab, pincerNodes);
            GrabArmController controller = arm.gameObject.AddComponent<GrabArmController>();
            controller.target = target;
            controller.body = BodyFrame;
            controller.holdPointLocal = holdPointInBody;
            controller.aimOffset = (i == 0) ? firstGrabArmAimOffset : secondGrabArmAimOffset;
            GrabArms.Add(arm);
        }

        for (int i = 0; i < legArmRoots.Count; i++)
        {
            LegArms.Add(SetupArm(legArmRoots[i], TentacleArm.ArmRole.Leg, pincerNodes));
        }
    }

    // El FBX trae la camara de la escena de Blender: taparia a la Main Camera
    void DisableModelCameras()
    {
        foreach (Camera modelCamera in GetComponentsInChildren<Camera>())
        {
            modelCamera.enabled = false;
        }
    }

    // ---------------- Deteccion ----------------

    // Brazos = nodos cuyo primer hijo es una cadena larga de huesos "Bone...".
    // Los 2 con la punta mas baja son patas; el resto, pinzas.
    void DetectArms()
    {
        List<Transform> armRoots = new List<Transform>();
        foreach (Transform node in GetComponentsInChildren<Transform>())
        {
            if (node.childCount == 0) continue;
            if (node.name.StartsWith("Bone")) continue;            // queremos el nodo padre, no un hueso
            Transform firstBone = node.GetChild(0);
            if (!firstBone.name.StartsWith("Bone")) continue;
            if (CountChainBones(firstBone) >= minBonesPerArm) armRoots.Add(node);
        }

        armRoots.Sort((a, b) => LastBoneOf(a.GetChild(0)).position.y.CompareTo(LastBoneOf(b.GetChild(0)).position.y));
        for (int i = 0; i < armRoots.Count; i++)
        {
            if (i < 2)
            {
                legArmRoots.Add(armRoots[i]);
            }
            else
            {
                grabArmRoots.Add(armRoots[i]);
            }
        }
    }

    static int CountChainBones(Transform bone)
    {
        int count = 0;
        for (; bone != null; bone = bone.childCount > 0 ? bone.GetChild(0) : null) count++;
        return count;
    }

    static Transform LastBoneOf(Transform bone)
    {
        while (bone.childCount > 0) bone = bone.GetChild(0);
        return bone;
    }

    List<Transform> FindPincerNodes()
    {
        List<Transform> pincerNodes = new List<Transform>();
        foreach (Transform node in GetComponentsInChildren<Transform>())
        {
            if (node.name.Trim().ToLower().StartsWith("pince")) pincerNodes.Add(node);
        }
        return pincerNodes;
    }

    // Delante = desde las bases de los brazos (espalda) hacia el pecho, en horizontal
    void CreateBodyFrame()
    {
        if (chestBone == null)
        {
            foreach (Transform node in GetComponentsInChildren<Transform>())
            {
                if (node.name.EndsWith("Spine2")) { chestBone = node; break; }
            }
        }

        MyVector3 armBasesSum = MyVector3.Zero;
        int armCount = 0;
        foreach (Transform root in grabArmRoots) { armBasesSum = armBasesSum + root.GetChild(0).Pos(); armCount++; }
        foreach (Transform root in legArmRoots) { armBasesSum = armBasesSum + root.GetChild(0).Pos(); armCount++; }

        MyVector3 forward = transform.Rot() * MyVector3.Forward;
        if (chestBone != null && armCount > 0)
        {
            MyVector3 backToChest = chestBone.Pos() - armBasesSum / armCount;
            backToChest = new MyVector3(backToChest.x, 0.0f, backToChest.z);
            if (backToChest.Magnitude() > 1e-4f) forward = backToChest.Normalized();
        }
        if (flipForward) forward = -forward;

        GameObject frameObject = new GameObject("BodyFrame");
        frameObject.transform.SetParent(transform, false);
        frameObject.transform.position = transform.position;
        frameObject.transform.rotation = MyQuaternion.FromToRotation(MyVector3.Forward, forward).ToUnity();
        BodyFrame = frameObject.transform;
    }

    TentacleArm SetupArm(Transform armRoot, TentacleArm.ArmRole role, List<Transform> pincerNodes)
    {
        TentacleArm arm = armRoot.gameObject.AddComponent<TentacleArm>();
        arm.role = role;
        arm.boneChainRoot = armRoot.GetChild(0);
        arm.controlSegments = controlSegments;
        if (role == TentacleArm.ArmRole.Leg)
        {
            arm.settings = TentacleArmSettings.Leg();
        }
        else
        {
            arm.settings = TentacleArmSettings.Grab();
        }
        arm.settings.floorHeight = FloorHeight;

        // La pinza mas cercana a la punta (en la pose del modelo) es la de este brazo
        MyVector3 restTip = arm.RestTipPosition;
        Transform closestPincer = null;
        float closestDistance = float.MaxValue;
        foreach (Transform pincer in pincerNodes)
        {
            float distance = MyVector3.Distance(pincer.Pos(), restTip);
            if (distance < closestDistance) { closestDistance = distance; closestPincer = pincer; }
        }
        if (closestPincer != null)
        {
            pincerNodes.Remove(closestPincer);
            ModelGripper gripper = armRoot.gameObject.AddComponent<ModelGripper>();
            gripper.pince = closestPincer;
            gripper.Init();   // ahora, con brazo y pinza todavia en la pose del modelo
        }
        return arm;
    }

    // Esfera magenta: donde lleva al Home Aranya. Linea azul: hacia donde mira el cuerpo.
    void OnDrawGizmos()
    {
        if (BodyFrame == null) return;
        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(BodyFrame.TransformPoint(holdPointInBody), 0.2f);
        Gizmos.color = Color.blue;
        Gizmos.DrawLine(BodyFrame.position + Vector3.up, BodyFrame.position + Vector3.up + BodyFrame.forward);
    }
}