using UnityEngine;

// Posa aquest component a l'Home Aranya (o a qualsevol cosa que es pugui agafar).
//
// - Els bracos el troben i l'agafen sols (GrabArmController).
// - Mentre esta agafat (IsHeld), aquest component l'enganxa a la punta del brac cada frame.
//   EL VOSTRE SCRIPT DE MOVIMENT HAURIA DE PARAR-SE MENTRE IsHeld:
//
//       Grabbable grab = GetComponent<Grabbable>();
//       void Update() {
//           if (grab.IsHeld) return;
//           ... moviment normal ...
//       }
//
//   (o subscriure's als events Grabbed / Released).
// - Si te un Rigidbody, es posa kinematic mentre esta agafat.
// - Despres de deixar-lo anar, no es pot tornar a agafar durant regrabCooldown segons.
[DefaultExecutionOrder(200)]
public class Grabbable : MonoBehaviour
{
    [Tooltip("Radi de la part que agafa la pinca (tors, cama...). La pinca s'hi tanca al voltant.")]
    public float gripRadius = 0.15f;
    [Tooltip("Desplacament del punt d'agafada respecte del pivot (en coordenades locals d'aquest objecte).")]
    public Vector3 gripCenterOffset = Vector3.zero;
    public float regrabCooldown = 2.0f;
    [Tooltip("Distancia maxima del centre a la punta del brac mentre esta agafat.")]
    public float maxHoldOffset = 0.5f;
    [Tooltip("Segundos que tarda en encajarse dentro de la pinza al ser agarrado.")]
    public float snapTime = 0.15f;

    public bool IsHeld { get { return Holder != null; } }
    public TentacleArm Holder { get; private set; }
    public bool CanBeGrabbed { get { return !IsHeld && Time.time >= cooldownUntil; } }

    public event System.Action<TentacleArm> Grabbed;
    public event System.Action Released;

    private MyVector3 localOffset;     // posicio respecte de la punta, en l'espai de la punta
    private MyVector3 snapFromOffset;  // encaje: de donde estaba...
    private MyVector3 snapToOffset;    // ...a donde queda centrado en la pinza
    private float snapT = 1.0f;
    private float cooldownUntil = 0.0f;
    private Rigidbody rb;
    private bool wasKinematic;

    // Centre de la part que s'agafa (en coordenades mon).
    public MyVector3 GripCenter
    {
        get { return transform.Pos() + transform.Rot() * gripCenterOffset.ToMy(); }
    }

    // Retorna false si ja l'aguanta un altre brac o encara esta en cooldown.
    // graspCenter (opcional): punto de la pinza donde debe quedar GripCenter; el objeto
    // se desliza hasta ahi en snapTime segundos (encaje).
    public bool Attach(TentacleArm arm) { return Attach(arm, null); }

    public bool Attach(TentacleArm arm, MyVector3? graspCenter)
    {
        if (IsHeld || Time.time < cooldownUntil) return false;

        Holder = arm;

        // Guardem on es respecte de la punta, per no fer un salt en enganxar-lo
        MyVector3 offset = transform.Pos() - arm.TipPosition;
        float m = offset.Magnitude();
        if (m > maxHoldOffset) offset = offset * (maxHoldOffset / m);
        MyQuaternion invTip = MyQuaternion.Inverse(arm.TipRotation);
        localOffset = invTip * offset;

        snapFromOffset = localOffset;
        snapToOffset = localOffset;
        snapT = 1.0f;
        if (graspCenter.HasValue)
        {
            // posicion del pivote para que GripCenter caiga en graspCenter
            MyVector3 pivotWanted = graspCenter.Value + (transform.Pos() - GripCenter);
            snapToOffset = invTip * (pivotWanted - arm.TipPosition);
            snapT = 0.0f;
        }

        rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            wasKinematic = rb.isKinematic;
            rb.isKinematic = true;
        }

        if (Grabbed != null) Grabbed(arm);
        return true;
    }

    public void Release()
    {
        if (!IsHeld) return;

        Holder = null;
        cooldownUntil = Time.time + regrabCooldown;
        if (rb != null) rb.isKinematic = wasKinematic;

        if (Released != null) Released();
    }

    // Despres dels bracos i de la pinca: l'enganxem a la punta del brac que l'aguanta.
    void LateUpdate()
    {
        if (!IsHeld) return;
        if (snapT < 1.0f)
        {
            snapT = MyMath.Min(1.0f, snapT + Time.deltaTime / MyMath.Max(snapTime, 1e-3f));
            float k = snapT * snapT * (3.0f - 2.0f * snapT);   // smoothstep
            localOffset = MyVector3.Lerp(snapFromOffset, snapToOffset, k);
        }
        transform.SetPos(Holder.TipPosition + Holder.TipRotation * localOffset);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1, 0.3f, 0.3f, 0.5f);
        Gizmos.DrawWireSphere(transform.TransformPoint(gripCenterOffset), gripRadius);
    }
}