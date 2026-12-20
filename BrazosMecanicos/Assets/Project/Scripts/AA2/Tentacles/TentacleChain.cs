// Cadena 3D de N segments per a un tentacle del Dr. Octopus.
//
// C# PUR: no depen de Unity. Aixo ens permet cridar la FK milers de cops per frame
// (gradient numeric, diverses iteracions d'Adam...) sense tocar cap Transform.
//
// CONVENI
//  - Cada segment, en repos, apunta en la direccio local +Y (igual que un cilindre de Unity).
//  - Cada articulacio te 2 graus de llibertat de flexio:
//        theta[2*i]     -> gir al voltant de l'eix local X
//        theta[2*i + 1] -> gir al voltant de l'eix local Z
//    (el gir al voltant de Y seria un "twist" sobre el propi os: no mou la punta, no cal).
//  - Tots els angles en RADIANS.
//
// FK:
//    R_{-1} = baseRotation          p_0 = basePosition
//    q_i    = rest_i * AngleAxis(thX, X) * AngleAxis(thZ, Z)
//             (rest_i = rotacion de reposo del segmento; identidad = cadena recta.
//              Con FromPoints, theta = 0 reproduce exactamente la pose del modelo 3D.)
//    R_i    = R_{i-1} * q_i
//    p_{i+1}= p_i + R_i * (Up * L_i * extension)
public class TentacleChain
{
    public readonly int segmentCount;

    public MyVector3 basePosition = MyVector3.Zero;
    public MyQuaternion baseRotation = MyQuaternion.IdentityQuaternion();

    // Longitud de REPOS de cada segment.
    public float[] lengths;

    // Factor telescopic: tots els segments mesuren lengths[i] * extension.
    // 1 = repos, > 1 = estirat, < 1 = retret. El pot optimitzar GradientIKSolver.
    public float extension = 1.0f;

    // Rotacion de REPOSO de cada segmento respecto del anterior (null = todas identidad).
    // Con theta = 0 la cadena adopta esta pose; los angulos se miden a partir de ella.
    public MyQuaternion[] restRotations;

    // Buffers interns per no reservar memoria a cada crida.
    private readonly MyVector3[] scratchPositions;
    private readonly MyVector3[] scratchAxes;

    public TentacleChain(int segmentCount, float segmentLength)
    {
        this.segmentCount = segmentCount;

        lengths = new float[segmentCount];
        for (int i = 0; i < segmentCount; i++) lengths[i] = segmentLength;

        scratchPositions = new MyVector3[segmentCount + 1];
        scratchAxes = new MyVector3[2 * segmentCount];
    }

    // ------------------------------------------------------------------
    // Crea una cadena que, con theta = 0, pasa EXACTAMENTE por los puntos dados
    // (p. ej. unos pocos huesos de control de un modelo 3D).
    //   points[0] = base, points[N] = punta.   baseRotation = rotacion actual de la base.
    // Para cada segmento se elige la rotacion minima que lleva la direccion del
    // segmento anterior (+Y) a la direccion del nuevo: asi no se introduce giro (twist).
    // ------------------------------------------------------------------
    public static TentacleChain FromPoints(MyVector3[] points, MyQuaternion baseRotation)
    {
        int n = points.Length - 1;
        TentacleChain chain = new TentacleChain(n, 1.0f);
        chain.basePosition = points[0];
        chain.baseRotation = baseRotation;
        chain.restRotations = new MyQuaternion[n];

        MyQuaternion Rprev = baseRotation;
        for (int i = 0; i < n; i++)
        {
            MyVector3 seg = points[i + 1] - points[i];
            chain.lengths[i] = seg.Magnitude();

            MyVector3 currentDir = Rprev * MyVector3.Up;
            MyQuaternion Ri = MyQuaternion.NormalizeSafe(MyQuaternion.FromToRotation(currentDir, seg) * Rprev);
            chain.restRotations[i] = MyQuaternion.NormalizeSafe(MyQuaternion.Inverse(Rprev) * Ri);
            Rprev = Ri;
        }
        return chain;
    }

    // Nombre de parametres (angles) de la cadena: 2 per articulacio.
    public int ParameterCount { get { return 2 * segmentCount; } }

    public float[] CreateParameters() { return new float[ParameterCount]; }

    // Longitud total de repos (sense extensio).
    public float RestLength()
    {
        float sum = 0.0f;
        for (int i = 0; i < segmentCount; i++) sum += lengths[i];
        return sum;
    }

    // Longitud total actual (amb l'extensio aplicada).
    public float TotalLength() { return RestLength() * extension; }

    // Longitud actual del segment i.
    public float SegmentLength(int i) { return lengths[i] * extension; }

    // ------------------------------------------------------------------
    // FK completa.
    //   outPositions : mida segmentCount + 1  (p_0 = base ... p_N = punta)
    //   outRotations : mida segmentCount      (rotacio MON de cada segment)  [opcional]
    //   outAxes      : mida 2 * segmentCount  (eix MON de cada angle)       [opcional]
    //
    // L'eix mon de cada angle es el que fa servir el gradient analitic:
    //   eix de thX_i = R_{i-1} * rest_i * X
    //   eix de thZ_i = R_{i-1} * rest_i * qX_i * Z
    // i el pivot dels dos es p_i.
    // ------------------------------------------------------------------
    public void ComputeFK(float[] theta,
                          MyVector3[] outPositions,
                          MyQuaternion[] outRotations = null,
                          MyVector3[] outAxes = null)
    {
        MyQuaternion R = baseRotation;
        MyVector3 p = basePosition;
        outPositions[0] = p;

        for (int i = 0; i < segmentCount; i++)
        {
            // Pose de reposo del segmento (los ejes de flexion se miden desde ella)
            if (restRotations != null) R = R * restRotations[i];

            MyQuaternion qX = MyQuaternion.AngleAxis(theta[2 * i], MyVector3.Right);
            MyQuaternion qZ = MyQuaternion.AngleAxis(theta[2 * i + 1], MyVector3.Forward);

            if (outAxes != null)
            {
                outAxes[2 * i] = R * MyVector3.Right;
                outAxes[2 * i + 1] = (R * qX) * MyVector3.Forward;
            }

            // Normalitzem per evitar que l'error numeric s'acumuli al llarg de la cadena.
            R = MyQuaternion.NormalizeSafe(R * qX * qZ);
            if (outRotations != null) outRotations[i] = R;

            p = p + R * (MyVector3.Up * (lengths[i] * extension));
            outPositions[i + 1] = p;
        }
    }

    // Posicio de la punta (efector final). Es la funcio que avaluara el cost.
    public MyVector3 EndEffector(float[] theta)
    {
        ComputeFK(theta, scratchPositions);
        return scratchPositions[segmentCount];
    }

    // ------------------------------------------------------------------
    // Jacobia de la punta respecte de cada angle (una columna per parametre):
    //   d p_punta / d theta_k = eix_k  x  (p_punta - pivot_k)
    // outColumns: mida 2 * segmentCount.
    // Ho farem servir al pas seguent: grad C = 2 * J^T (p_punta - objectiu).
    // ------------------------------------------------------------------
    public void EndEffectorJacobian(float[] theta, MyVector3[] outColumns)
    {
        ComputeFK(theta, scratchPositions, null, scratchAxes);
        MyVector3 end = scratchPositions[segmentCount];

        for (int k = 0; k < ParameterCount; k++)
        {
            MyVector3 pivot = scratchPositions[k / 2];
            outColumns[k] = MyVector3.Cross(scratchAxes[k], end - pivot);
        }
    }
}