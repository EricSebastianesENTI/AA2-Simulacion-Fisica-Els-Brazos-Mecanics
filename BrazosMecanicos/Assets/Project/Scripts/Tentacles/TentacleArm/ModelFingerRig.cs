// Los dedos de la pinza del MODELO 3D (C# puro). Equivalente a GripperRig, pero en vez
// de inventar la geometria usa la de los huesos de cada dedo.
//
// Todo se guarda RELATIVO a la pinza (nodo "pince"): si la pinza se mueve o gira,
// los dedos van con ella.
//
// CERRAR UN DEDO
//   - Eje de la pinza (palmAxis): de la palma (media de las raices de los dedos) hacia
//     la media de las puntas.
//   - radial_f: hacia donde "se abre" el dedo f (perpendicular al eje).
//   - Eje de flexion: axis_f = radial_f x palmAxis  (angulo positivo = hacia el centro).
//   - Cada hueso doblable k gira con  q_k = SLERP(AngleAxis(open), AngleAxis(closed), c)
//     (limitado con Hinge2d), y el giro se acumula hacia la punta como en FK1:
//         C_k = C_{k-1} * q_k,    p_{k+1} = p_k + C_k * (reposo_{k+1} - reposo_k)
//
// CONTACTO: como en GripperRig, cada dedo avanza mientras ninguna de sus articulaciones
// entre en la esfera del objetivo; si entraria, se para ahi.
public class ModelFingerRig
{
    public readonly int fingerCount;
    public int firstBendBone = 1;          // los huesos anteriores no se doblan (conector a la palma)
    public float openAngleDeg = -12.0f;
    public float closedAngleDeg = 32.0f;   // por articulacion
    public float closeSpeed = 6.0f;
    public float openSpeed = 3.0f;
    public Hinge2d hinge = new Hinge2d(60.0f, -30.0f);   // OJO: Hinge2d(maxAngle, minAngle)

    // Reposo (relativo a la pinza)
    private readonly MyVector3[][] restPos;
    private readonly MyQuaternion[][] restRot;
    private readonly MyVector3[] axis;
    public MyVector3 PalmCenter { get; private set; }   // relativo a la pinza
    public MyVector3 PalmAxis { get; private set; }     // relativo a la pinza
    public float FingerLength { get; private set; }

    // Estado
    private readonly float[] closure;
    private readonly bool[] blocked;
    private float targetClosure = 0.35f;
    private bool contactMode = false;
    private MyVector3 contactCenter;
    private float contactRadius;

    // Salida: pose actual (mundo) de cada hueso de cada dedo
    public readonly MyVector3[][] worldPos;
    public readonly MyQuaternion[][] worldRot;

    // fingerPos/fingerRot: pose de reposo (mundo) de los huesos de cada dedo (raiz -> punta)
    // pincePos/pinceRot: pose de la pinza en ese mismo instante.
    public ModelFingerRig(MyVector3[][] fingerPos, MyQuaternion[][] fingerRot,
                          MyVector3 pincePos, MyQuaternion pinceRot, int firstBendBone = 1)
    {
        this.firstBendBone = firstBendBone;
        fingerCount = fingerPos.Length;
        restPos = new MyVector3[fingerCount][];
        restRot = new MyQuaternion[fingerCount][];
        worldPos = new MyVector3[fingerCount][];
        worldRot = new MyQuaternion[fingerCount][];
        axis = new MyVector3[fingerCount];
        closure = new float[fingerCount];
        blocked = new bool[fingerCount];

        MyQuaternion inv = MyQuaternion.Inverse(pinceRot);
        MyVector3 palm = MyVector3.Zero, tips = MyVector3.Zero;
        float len = 0.0f;
        for (int f = 0; f < fingerCount; f++)
        {
            int n = fingerPos[f].Length;
            restPos[f] = new MyVector3[n];
            restRot[f] = new MyQuaternion[n];
            worldPos[f] = new MyVector3[n];
            worldRot[f] = new MyQuaternion[n];
            for (int k = 0; k < n; k++)
            {
                restPos[f][k] = inv * (fingerPos[f][k] - pincePos);
                restRot[f][k] = MyQuaternion.NormalizeSafe(inv * fingerRot[f][k]);
            }
            palm = palm + restPos[f][0];
            tips = tips + restPos[f][n - 1];
            for (int k = firstBendBone; k < n - 1; k++) len += MyVector3.Distance(restPos[f][k + 1], restPos[f][k]);
        }
        PalmCenter = palm / fingerCount;
        PalmAxis = (tips / fingerCount - PalmCenter).Normalized();
        FingerLength = len / fingerCount;

        for (int f = 0; f < fingerCount; f++)
        {
            MyVector3 tip = restPos[f][restPos[f].Length - 1] - PalmCenter;
            MyVector3 radial = (tip - PalmAxis * MyVector3.Dot(tip, PalmAxis)).Normalized();
            axis[f] = MyVector3.Cross(radial, PalmAxis).Normalized();
        }

        // Empezamos exactamente en la pose del modelo (angulo 0)
        targetClosure = RestClosure;
        for (int f = 0; f < fingerCount; f++) closure[f] = targetClosure;
    }

    public float GraspStandoff { get { return 0.6f * FingerLength; } }   // deja margen si la punta va algo retrasada

    // Cierre c en el que el angulo es 0 (pose original del modelo).
    public float RestClosure
    {
        get { return MyMath.Clamp01(-openAngleDeg / (closedAngleDeg - openAngleDeg)); }
    }

    public void SetOpenness(float openness)
    {
        targetClosure = 1.0f - MyMath.Clamp01(openness);
        contactMode = false;
    }

    public void CloseAround(MyVector3 center, float radius)
    {
        targetClosure = 1.0f;
        contactMode = true;
        contactCenter = center;
        contactRadius = radius;
    }

    public bool IsClosed
    {
        get
        {
            if (targetClosure < 0.99f) return false;
            for (int f = 0; f < fingerCount; f++)
                if (!blocked[f] && closure[f] < 0.99f) return false;
            return true;
        }
    }

    public int FingersInContact
    {
        get { int n = 0; for (int f = 0; f < fingerCount; f++) if (blocked[f]) n++; return n; }
    }

    public float Closure(int f) { return closure[f]; }

    public void Update(MyVector3 pincePos, MyQuaternion pinceRot, float dt)
    {
        for (int f = 0; f < fingerCount; f++)
        {
            float c = closure[f];
            float speed = (targetClosure > c) ? closeSpeed : openSpeed;
            float cand = MoveTowards(c, targetClosure, speed * dt);

            blocked[f] = false;
            if (contactMode && cand > c)
            {
                ComputeFinger(f, cand, pincePos, pinceRot);
                if (Touches(f)) { blocked[f] = true; cand = c; }
            }
            closure[f] = cand;
            ComputeFinger(f, cand, pincePos, pinceRot);
        }
    }

    bool Touches(int f)
    {
        for (int k = firstBendBone + 1; k < worldPos[f].Length; k++)
            if (MyVector3.Distance(worldPos[f][k], contactCenter) <= contactRadius) return true;
        return false;
    }

    void ComputeFinger(int f, float c, MyVector3 pincePos, MyQuaternion pinceRot)
    {
        float open = hinge.AngleConstraint(openAngleDeg) * MyMath.Deg2Rad;
        float closed = hinge.AngleConstraint(closedAngleDeg) * MyMath.Deg2Rad;
        MyQuaternion q = Interpolation.SLERP(new MyQuaternion(axis[f], open), new MyQuaternion(axis[f], closed), c);

        MyVector3[] rp = restPos[f];
        MyQuaternion C = MyQuaternion.IdentityQuaternion();
        MyVector3 p = rp[0];
        for (int k = 0; k < rp.Length; k++)
        {
            if (k >= firstBendBone && k < rp.Length - 1) C = MyQuaternion.NormalizeSafe(C * q);
            worldPos[f][k] = pincePos + pinceRot * p;
            worldRot[f][k] = MyQuaternion.NormalizeSafe(pinceRot * C * restRot[f][k]);
            if (k + 1 < rp.Length) p = p + C * (rp[k + 1] - rp[k]);
        }
    }

    static float MoveTowards(float current, float target, float maxDelta)
    {
        if (MyMath.Abs(target - current) <= maxDelta) return target;
        return current + (target > current ? maxDelta : -maxDelta);
    }
}