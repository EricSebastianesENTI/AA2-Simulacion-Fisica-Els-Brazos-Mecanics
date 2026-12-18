// Pinca de N dits (per defecte 3) a la punta d'un tentacle.  C# pur.
//
// GEOMETRIA (en l'espai local de la punta, on +Y = direccio del tentacle)
//   - Els dits surten d'un "palmell" circular: dit i a l'angle phi_i = 2*pi*i/N,
//       radial_i = (cos phi_i, 0, sin phi_i),   base_i = punta + R_punta * radial_i * palmRadius
//   - Cada dit te 2 falanges que giren al voltant de l'eix  axis_i = radial_i x Up
//     (angle positiu = el dit es tanca cap al centre).
//
// OBRIR / TANCAR
//   Cada dit te un grau de tancament c en [0, 1]. La rotacio de cada falange s'obte
//   amb SLERP entre la postura oberta i la tancada (com FK1):
//       q1 = SLERP( AngleAxis(open, axis),  AngleAxis(closed1, axis), c )
//       q2 = SLERP( identitat,              AngleAxis(closed2, axis), c )   (relativa a la falange 1)
//   Els angles tancats es limiten amb Hinge2d.
//
// CONTACTE ("tancar-se al voltant")
//   Amb CloseAround(centre, radi), cada dit avanca mentre ni la seva punta ni la seva
//   articulacio mitjana entrin dins l'esfera de l'objectiu. Si entrarien, el dit s'atura:
//   aixi cada dit s'adapta a la forma del que agafa.
public class GripperRig
{
    public readonly int fingerCount;

    // Valors ajustats perque, tancada del tot, les puntes es trobin al centre
    // sense creuar-se, i perque abraci una esfera de ~0.15 m de radi.
    public float palmRadius = 0.15f;
    public float phalanxLength = 0.25f;
    public float openAngleDeg = -35.0f;     // obert: dits separats cap a fora
    public float closedAngle1Deg = 5.0f;    // falange 1 tancada
    public float closedAngle2Deg = 30.0f;   // falange 2 tancada (relativa a la 1)
    public float closeSpeed = 4.0f;         // unitats de c per segon (0 -> 1 en 0.25 s)
    public float openSpeed = 3.0f;

    // Limits articulars de les falanges (graus).  OJO: Hinge2d(maxAngle, minAngle)
    public Hinge2d hinge1 = new Hinge2d(75.0f, -45.0f);
    public Hinge2d hinge2 = new Hinge2d(90.0f, 0.0f);

    // ---------------- Postura (sortida) ----------------
    public readonly MyVector3[] fingerBase;
    public readonly MyVector3[] fingerMid;
    public readonly MyVector3[] fingerTip;
    public readonly MyQuaternion[] phalanx1Rot;   // rotacio MON de la falange 1 (+Y al llarg)
    public readonly MyQuaternion[] phalanx2Rot;
    public MyVector3 PalmPosition { get; private set; }
    public MyQuaternion PalmRotation { get; private set; }

    // ---------------- Estat ----------------
    private readonly float[] closure;
    private readonly bool[] blocked;
    private float targetClosure = 0.0f;
    private bool contactMode = false;
    private MyVector3 contactCenter;
    private float contactRadius;

    public GripperRig(int fingerCount = 3)
    {
        this.fingerCount = fingerCount;
        closure = new float[fingerCount];
        blocked = new bool[fingerCount];
        fingerBase = new MyVector3[fingerCount];
        fingerMid = new MyVector3[fingerCount];
        fingerTip = new MyVector3[fingerCount];
        phalanx1Rot = new MyQuaternion[fingerCount];
        phalanx2Rot = new MyQuaternion[fingerCount];
        PalmRotation = MyQuaternion.IdentityQuaternion();
    }

    // Distancia recomanada del palmell a la SUPERFICIE de l'objectiu per agafar-lo:
    // els dits s'hi tanquen al voltant (punta sobre la superficie, falanges envoltant-lo).
    public float GraspStandoff { get { return 0.8f * phalanxLength; } }

    // ---------------- Ordres ----------------

    // 1 = totalment oberta, 0 = tancada (sense contacte).
    public void SetOpenness(float openness)
    {
        targetClosure = 1.0f - MyMath.Clamp01(openness);
        contactMode = false;
    }

    // Tanca fins tocar l'esfera (centre, radi). Es pot cridar cada frame per actualitzar el centre.
    public void CloseAround(MyVector3 center, float radius)
    {
        targetClosure = 1.0f;
        contactMode = true;
        contactCenter = center;
        contactRadius = radius;
    }

    // Tots els dits han arribat al seu tancament, o s'han aturat en tocar l'objectiu.
    public bool IsClosed
    {
        get
        {
            if (targetClosure < 0.99f) return false;
            for (int i = 0; i < fingerCount; i++)
                if (!blocked[i] && closure[i] < 0.99f) return false;
            return true;
        }
    }

    public int FingersInContact
    {
        get { int n = 0; for (int i = 0; i < fingerCount; i++) if (blocked[i]) n++; return n; }
    }

    public float Closure(int finger) { return closure[finger]; }

    // ---------------- Actualitzacio ----------------

    public void Update(MyVector3 palmPos, MyQuaternion palmRot, float dt)
    {
        PalmPosition = palmPos;
        PalmRotation = palmRot;

        for (int i = 0; i < fingerCount; i++)
        {
            float c = closure[i];
            float speed = (targetClosure > c) ? closeSpeed : openSpeed;
            float candidate = MoveTowards(c, targetClosure, speed * dt);

            blocked[i] = false;
            if (contactMode && candidate > c)
            {
                ComputeFinger(i, candidate, palmPos, palmRot);
                if (Touches(i))
                {
                    blocked[i] = true;   // tocaria l'objectiu: el dit s'atura aqui
                    candidate = c;
                }
            }

            closure[i] = candidate;
            ComputeFinger(i, candidate, palmPos, palmRot);
        }
    }

    bool Touches(int i)
    {
        return MyVector3.Distance(fingerTip[i], contactCenter) <= contactRadius
            || MyVector3.Distance(fingerMid[i], contactCenter) <= contactRadius;
    }

    // FK d'un dit amb tancament c.
    void ComputeFinger(int i, float c, MyVector3 palmPos, MyQuaternion palmRot)
    {
        float phi = 2.0f * MyMath.PI * i / fingerCount;
        MyVector3 radial = new MyVector3(MyMath.Cos(phi), 0.0f, MyMath.Sin(phi));
        MyVector3 axis = MyVector3.Cross(radial, MyVector3.Up);

        float open = openAngleDeg * MyMath.Deg2Rad;
        float closed1 = hinge1.AngleConstraint(closedAngle1Deg) * MyMath.Deg2Rad;
        float closed2 = hinge2.AngleConstraint(closedAngle2Deg) * MyMath.Deg2Rad;

        MyQuaternion q1 = Interpolation.SLERP(new MyQuaternion(axis, open), new MyQuaternion(axis, closed1), c);
        MyQuaternion q2 = Interpolation.SLERP(MyQuaternion.IdentityQuaternion(), new MyQuaternion(axis, closed2), c);

        MyVector3 b = palmPos + palmRot * (radial * palmRadius);
        MyQuaternion R1 = MyQuaternion.NormalizeSafe(palmRot * q1);
        MyVector3 mid = b + R1 * (MyVector3.Up * phalanxLength);
        MyQuaternion R2 = MyQuaternion.NormalizeSafe(R1 * q2);
        MyVector3 tip = mid + R2 * (MyVector3.Up * phalanxLength);

        fingerBase[i] = b;
        fingerMid[i] = mid;
        fingerTip[i] = tip;
        phalanx1Rot[i] = R1;
        phalanx2Rot[i] = R2;
    }

    static float MoveTowards(float current, float target, float maxDelta)
    {
        if (MyMath.Abs(target - current) <= maxDelta) return target;
        return current + (target > current ? maxDelta : -maxDelta);
    }
}