using System.Collections.Generic;
using UnityEngine;

// La pinza del MODELO 3D (nodo "pince ..." con 3 dedos de huesos).
//
// 1) En el modelo la pinza NO es hija de la punta del brazo (cuelga de la raiz), asi que
//    al importarlo se quedaria flotando. Este componente la pega a la punta cada frame,
//    manteniendo la posicion/orientacion relativa que tiene en el modelo.
// 2) Cierra los 3 dedos reales (ModelFingerRig: SLERP + Hinge2d + contacto).
//
// Va en el mismo GameObject que el TentacleArm del brazo. Se ejecuta despues de los
// brazos (que escriben los huesos en LateUpdate) y antes que Grabbable.
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(TentacleArm))]
public class ModelGripper : MonoBehaviour, IGripper
{
    [Tooltip("Nodo de la pinza en el modelo (p. ej. 'pince ', 'pince 4').")]
    public Transform pince;
    [Tooltip("Primer hueso de cada dedo. Vacio = se buscan los hijos 'Armature...' de la pinza.")]
    public Transform[] fingerRoots;

    [Header("Dedos")]
    public int firstBendBone = 1;
    public float openAngleDeg = -12.0f;
    public float closedAngleDeg = 32.0f;
    public float closeSpeed = 6.0f;
    public float openSpeed = 3.0f;

    public bool IsClosed { get { return rig != null && rig.IsClosed; } }
    public int FingersInContact { get { return rig != null ? rig.FingersInContact : 0; } }
    public float GraspStandoff { get { Init(); return rig != null ? rig.GraspStandoff : 0.2f; } }

    // Palma respecto de la punta del brazo (la pinza esta pegada con relPos / relRot)
    public MyVector3 GraspOffsetLocal(float radius)
    {
        Init();
        if (rig == null) return relPos;
        return relPos + relRot * (rig.PalmCenter + rig.PalmAxis * (radius + rig.GraspStandoff));
    }

    public MyVector3 PalmAxisLocal
    {
        get { Init(); return rig != null ? (relRot * rig.PalmAxis).Normalized() : MyVector3.Up; }
    }

    public MyVector3 GraspCenter(float radius)
    {
        Init();
        if (rig == null) return arm != null ? arm.TipPosition : pince.Pos();
        MyQuaternion r = pince.Rot();
        return pince.Pos() + r * rig.PalmCenter + (r * rig.PalmAxis) * (radius + rig.GraspStandoff);
    }

    private TentacleArm arm;
    private ModelFingerRig rig;
    private Transform[][] fingerBones;
    private MyVector3 relPos;          // pinza respecto de la punta (ejes de la punta en reposo)
    private MyQuaternion relRot;
    private bool initialized = false;

    // Hay que llamarlo con el brazo y la pinza aun en la pose del modelo
    // (DocOckModelSetup lo hace justo al anadir el componente).
    public void Init()
    {
        if (initialized || pince == null) return;
        arm = GetComponent<TentacleArm>();

        // Pinza relativa a la punta del brazo en reposo
        MyQuaternion tipRot = arm.RestTipRotation;
        MyVector3 tipPos = arm.RestTipPosition;
        MyQuaternion inv = MyQuaternion.Inverse(tipRot);
        relPos = inv * (pince.Pos() - tipPos);
        relRot = MyQuaternion.NormalizeSafe(inv * pince.Rot());

        // Dedos
        if (fingerRoots == null || fingerRoots.Length == 0) fingerRoots = FindFingerRoots(pince);
        fingerBones = new Transform[fingerRoots.Length][];
        MyVector3[][] fp = new MyVector3[fingerRoots.Length][];
        MyQuaternion[][] fr = new MyQuaternion[fingerRoots.Length][];
        for (int f = 0; f < fingerRoots.Length; f++)
        {
            List<Transform> chain = new List<Transform>();
            for (Transform t = fingerRoots[f]; t != null; t = t.childCount > 0 ? t.GetChild(0) : null) chain.Add(t);
            fingerBones[f] = chain.ToArray();
            fp[f] = new MyVector3[chain.Count];
            fr[f] = new MyQuaternion[chain.Count];
            for (int k = 0; k < chain.Count; k++) { fp[f][k] = chain[k].Pos(); fr[f][k] = chain[k].Rot(); }
        }

        if (fingerRoots.Length > 0)
        {
            rig = new ModelFingerRig(fp, fr, pince.Pos(), pince.Rot(), firstBendBone);
            ApplySettings();
        }
        initialized = true;
    }

    // Busca "Armature..." dentro de la pinza; su primer hijo es la raiz del dedo.
    static Transform[] FindFingerRoots(Transform root)
    {
        List<Transform> found = new List<Transform>();
        foreach (Transform t in root.GetComponentsInChildren<Transform>())
            if (t != root && t.name.StartsWith("Armature") && t.childCount > 0) found.Add(t.GetChild(0));
        return found.ToArray();
    }

    void ApplySettings()
    {
        rig.openAngleDeg = openAngleDeg;
        rig.closedAngleDeg = closedAngleDeg;
        rig.closeSpeed = closeSpeed;
        rig.openSpeed = openSpeed;
    }

    void Start() { Init(); }

    public void SetOpenness(float openness) { Init(); if (rig != null) rig.SetOpenness(openness); }
    public void CloseAround(MyVector3 center, float radius) { Init(); if (rig != null) rig.CloseAround(center, radius); }

    void LateUpdate()
    {
        Init();
        if (!initialized) return;

        // 1) Pegar la pinza a la punta
        MyQuaternion tipRot = arm.TipRotation;
        MyVector3 pincePos = arm.TipPosition + tipRot * relPos;
        MyQuaternion pinceRot = MyQuaternion.NormalizeSafe(tipRot * relRot);
        pince.SetPos(pincePos);
        pince.SetRot(pinceRot);

        // 2) Dedos (solo se escriben las rotaciones: las posiciones las arrastra la jerarquia)
        if (rig == null) return;
        ApplySettings();
        rig.Update(pincePos, pinceRot, Time.deltaTime);
        for (int f = 0; f < fingerBones.Length; f++)
            for (int k = firstBendBone; k < fingerBones[f].Length; k++)
                fingerBones[f][k].SetRot(rig.worldRot[f][k]);
    }
}