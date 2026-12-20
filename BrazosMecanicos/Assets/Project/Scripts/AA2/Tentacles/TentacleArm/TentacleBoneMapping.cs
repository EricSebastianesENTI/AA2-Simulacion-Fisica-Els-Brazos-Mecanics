// Hace que TODOS los huesos de un brazo del modelo (p. ej. 52) sigan una cadena IK
// de pocas articulaciones (p. ej. 6 segmentos).  C# puro: solo calcula; quien escribe
// en los Transform es TentacleArm.
//
// IDEA
//   El IK solo conoce N+1 puntos de control (los "huesos de calculo"). Los demas
//   huesos se colocan sobre una curva suave que pasa por ellos.
//
// POSICIONES
//   - Cada hueso b tiene un parametro u_b en [0, N]: en que segmento esta y en que
//     proporcion de su longitud (medido sobre la pose de reposo del modelo).
//   - Curva Catmull-Rom por los puntos de control actuales:  C(u_b)
//     reparametrizada por LONGITUD DE ARCO dentro de cada segmento: un hueso que en
//     reposo estaba al 30 % de la longitud de su segmento queda al 30 % de la longitud
//     de la curva. Sin esto, al doblarse, algunos huesos se estiraban hasta un 13 %.
//   - La pose de reposo del modelo no esta exactamente sobre la curva de reposo; esa
//     pequena diferencia (residuo) se guarda y se vuelve a sumar, girada con el brazo:
//         p_b = C(u_b) + D_b * residuo_b
//     Asi, con theta = 0, cada hueso vuelve EXACTAMENTE a su sitio original.
//
//   - Despues se impone a cada hueso su longitud original (la curva es algo mas larga
//     que la cuerda que usa el IK cuando el brazo se dobla mucho) y el pequeno error que
//     queda en la punta se reparte entre todos los huesos: la punta sigue en el IK.
//
// ROTACIONES
//   - Por cada segmento de control i:  D_i = R_i * inversa(R_i en reposo)   (cuanto ha girado)
//   - Cada hueso interpola el giro de los segmentos vecinos con SLERP:  D_b
//   - rot_b = D_b * rot_reposo_b, y una ultima correccion (FromToRotation) para que el
//     hueso apunte exactamente al siguiente.
//
// Todo en coordenadas relativas a la base, asi funciona aunque el cuerpo se mueva.
public class TentacleBoneMapping
{
    public readonly int boneCount;
    public readonly int[] controlIndices;     // que huesos son los puntos de control

    private readonly int N;                   // segmentos de control
    private readonly float[] u;               // parametro de cada hueso en [0, N]
    private readonly MyVector3[] residualBase; // residuo de reposo (en ejes de la base)
    private readonly MyQuaternion[] restRotBase; // rotacion de reposo de cada hueso (en ejes de la base)
    private readonly MyVector3[] dirLocal;     // direccion hacia el siguiente hueso, en ejes del propio hueso
    private readonly bool[] hasDir;
    private readonly float[] restLen;          // distancia de reposo al siguiente hueso
    private readonly float[] arcFrac;          // fraccion de longitud total hasta cada hueso

    // Salidas (coordenadas mundo)
    public readonly MyVector3[] bonePositions;
    public readonly MyQuaternion[] boneRotations;

    private readonly MyQuaternion[] D;        // giro de cada segmento de control
    private readonly MyVector3[] extended;    // puntos de control con extremos extrapolados

    // Tabla de longitud de arco: ArcSamples muestras por segmento
    private const int ArcSamples = 16;
    private readonly float[] arcTable;        // longitud acumulada dentro de cada segmento

    // restPos / restRot: pose de reposo de los huesos (mundo), en el mismo instante
    // en que la base estaba en (basePos, baseRot).
    public TentacleBoneMapping(MyVector3[] restPos, MyQuaternion[] restRot,
                               MyVector3 basePos, MyQuaternion baseRot, int controlSegments)
    {
        boneCount = restPos.Length;
        N = controlSegments;

        // Huesos de control repartidos uniformemente por la cadena
        controlIndices = new int[N + 1];
        for (int j = 0; j <= N; j++)
            controlIndices[j] = (int)System.Math.Round((double)j * (boneCount - 1) / N);

        // Longitud de arco acumulada en reposo
        float[] s = new float[boneCount];
        for (int b = 1; b < boneCount; b++) s[b] = s[b - 1] + MyVector3.Distance(restPos[b], restPos[b - 1]);

        restLen = new float[boneCount];
        arcFrac = new float[boneCount];
        for (int b = 0; b < boneCount; b++)
        {
            if (b + 1 < boneCount) restLen[b] = s[b + 1] - s[b];
            arcFrac[b] = s[boneCount - 1] > 0.0f ? s[b] / s[boneCount - 1] : 0.0f;
        }

        u = new float[boneCount];
        for (int i = 0; i < N; i++)
        {
            int a = controlIndices[i], c = controlIndices[i + 1];
            float len = MyMath.Max(s[c] - s[a], 1e-6f);
            for (int b = a; b <= c; b++) u[b] = i + (s[b] - s[a]) / len;
        }

        // Curva de reposo -> residuos
        MyVector3[] ctrl = new MyVector3[N + 1];
        for (int j = 0; j <= N; j++) ctrl[j] = restPos[controlIndices[j]];

        bonePositions = new MyVector3[boneCount];
        boneRotations = new MyQuaternion[boneCount];
        residualBase = new MyVector3[boneCount];
        restRotBase = new MyQuaternion[boneCount];
        dirLocal = new MyVector3[boneCount];
        hasDir = new bool[boneCount];
        D = new MyQuaternion[N];
        extended = new MyVector3[N + 3];
        arcTable = new float[N * (ArcSamples + 1)];
        BuildArcTable(ctrl);

        MyQuaternion invBase = MyQuaternion.Inverse(baseRot);
        for (int b = 0; b < boneCount; b++)
        {
            residualBase[b] = invBase * (restPos[b] - CurveAt(ctrl, u[b]));
            restRotBase[b] = MyQuaternion.NormalizeSafe(invBase * restRot[b]);

            int next = (b + 1 < boneCount) ? b + 1 : -1;
            if (next >= 0)
            {
                MyVector3 d = restPos[next] - restPos[b];
                hasDir[b] = d.Magnitude() > 1e-5f;
                if (hasDir[b]) dirLocal[b] = MyQuaternion.Inverse(restRot[b]) * d.Normalized();
            }
        }
    }

    // Puntos de control de reposo (para construir la TentacleChain con FromPoints).
    public static MyVector3[] ControlPoints(MyVector3[] restPos, int[] controlIndices)
    {
        MyVector3[] p = new MyVector3[controlIndices.Length];
        for (int j = 0; j < p.Length; j++) p[j] = restPos[controlIndices[j]];
        return p;
    }

    // ------------------------------------------------------------------
    // jointPositions : posiciones actuales de la cadena IK (N+1)
    // segRotations   : rotaciones actuales de cada segmento (N)
    // segRestRotations: rotaciones de cada segmento con theta = 0 y la base actual (N)
    // baseRot        : rotacion actual de la base
    // extension      : factor telescopico de la cadena (1 = reposo)
    // ------------------------------------------------------------------
    public void Update(MyVector3[] jointPositions, MyQuaternion[] segRotations,
                       MyQuaternion[] segRestRotations, MyQuaternion baseRot, float extension = 1.0f)
    {
        for (int i = 0; i < N; i++)
            D[i] = MyQuaternion.NormalizeSafe(segRotations[i] * MyQuaternion.Inverse(segRestRotations[i]));

        // 1) Posiciones
        BuildArcTable(jointPositions);
        for (int b = 0; b < boneCount; b++)
        {
            MyQuaternion Db = GiroEn(u[b]);
            bonePositions[b] = CurveAt(jointPositions, u[b]) + Db * (baseRot * residualBase[b]);
            boneRotations[b] = MyQuaternion.NormalizeSafe(Db * baseRot * restRotBase[b]);
        }

        // 1b) Longitudes: cada hueso a su distancia de reposo (escalada por el telescopio)...
        for (int b = 0; b < boneCount - 1; b++)
        {
            MyVector3 d = bonePositions[b + 1] - bonePositions[b];
            float m = d.Magnitude();
            if (m < 1e-6f || restLen[b] < 1e-6f) continue;
            bonePositions[b + 1] = bonePositions[b] + d * (restLen[b] * extension / m);
        }
        // ...y el error que queda en la punta se reparte a lo largo del brazo
        MyVector3 tipErr = jointPositions[N] - bonePositions[boneCount - 1];
        for (int b = 1; b < boneCount; b++) bonePositions[b] = bonePositions[b] + tipErr * arcFrac[b];

        // 2) Correccion: cada hueso apunta exactamente al siguiente
        for (int b = 0; b < boneCount - 1; b++)
        {
            if (!hasDir[b]) continue;
            MyVector3 want = bonePositions[b + 1] - bonePositions[b];
            if (want.Magnitude() < 1e-6f) continue;
            MyVector3 now = boneRotations[b] * dirLocal[b];
            boneRotations[b] = MyQuaternion.NormalizeSafe(MyQuaternion.FromToRotation(now, want) * boneRotations[b]);
        }
    }

    // Giro interpolado en el parametro u: en el centro de cada segmento es su giro,
    // y en las articulaciones es la media de los dos segmentos (transicion suave).
    MyQuaternion GiroEn(float uu)
    {
        float v = uu - 0.5f;
        int i0 = (int)System.Math.Floor(v);
        if (i0 < 0) i0 = 0;
        if (i0 > N - 1) i0 = N - 1;
        int i1 = (i0 + 1 < N) ? i0 + 1 : N - 1;
        float f = MyMath.Clamp01(v - i0);
        if (i0 == i1) return D[i0];
        return MyQuaternion.NormalizeSafe(Interpolation.SLERP(D[i0], D[i1], f, true));
    }

    // Tabla de longitudes de arco de la curva por los puntos p (una por segmento).
    void BuildArcTable(MyVector3[] p)
    {
        for (int i = 0; i < N; i++)
        {
            int o = i * (ArcSamples + 1);
            arcTable[o] = 0.0f;
            MyVector3 prev = CatmullRom(p, i);
            for (int k = 1; k <= ArcSamples; k++)
            {
                MyVector3 cur = CatmullRom(p, i + (float)k / ArcSamples);
                arcTable[o + k] = arcTable[o + k - 1] + MyVector3.Distance(prev, cur);
                prev = cur;
            }
        }
    }

    // Punto de la curva en u, donde la parte fraccionaria de u es la FRACCION DE LONGITUD
    // del segmento (no el parametro t de la spline). Usa la tabla de BuildArcTable.
    MyVector3 CurveAt(MyVector3[] p, float uu)
    {
        int i = (int)System.Math.Floor(uu);
        if (i < 0) i = 0;
        if (i > N - 1) i = N - 1;
        float frac = MyMath.Clamp01(uu - i);

        int o = i * (ArcSamples + 1);
        float targetLen = frac * arcTable[o + ArcSamples];
        int k = 1;
        while (k < ArcSamples && arcTable[o + k] < targetLen) k++;
        float a = arcTable[o + k - 1], b = arcTable[o + k];
        float local = (b - a) > 1e-9f ? (targetLen - a) / (b - a) : 0.0f;
        float t = ((k - 1) + local) / ArcSamples;
        return CatmullRom(p, i + t);
    }

    // Catmull-Rom por los puntos p[0..N], evaluada en u en [0, N].
    // Los extremos se extrapolan (p[-1] = 2p[0] - p[1], p[N+1] = 2p[N] - p[N-1]).
    MyVector3 CatmullRom(MyVector3[] p, float uu)
    {
        int n = p.Length - 1;
        extended[0] = p[0] * 2.0f - p[1];
        for (int j = 0; j <= n; j++) extended[j + 1] = p[j];
        extended[n + 2] = p[n] * 2.0f - p[n - 1];

        int i = (int)System.Math.Floor(uu);
        if (i < 0) i = 0;
        if (i > n - 1) i = n - 1;
        float t = uu - i;

        MyVector3 P0 = extended[i], P1 = extended[i + 1], P2 = extended[i + 2], P3 = extended[i + 3];
        float t2 = t * t, t3 = t2 * t;
        return (P1 * 2.0f
              + (P2 - P0) * t
              + (P0 * 2.0f - P1 * 5.0f + P2 * 4.0f - P3) * t2
              + (P1 * 3.0f - P0 - P2 * 3.0f + P3) * t3) * 0.5f;
    }
}