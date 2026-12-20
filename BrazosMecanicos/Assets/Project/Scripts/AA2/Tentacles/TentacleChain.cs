public class TentacleChain
{
    public readonly int segmentCount;

    public MyVector3 basePosition = MyVector3.Zero;
    public MyQuaternion baseRotation = MyQuaternion.IdentityQuaternion();

    // Longitud de REPOS de cada segment.
    public float[] lengths;

    // Factor telescopico: todos los segmentos miden lengths[i] * extension.
    // 1 = reposo, > 1 = estirado, < 1 = retrae. Lo puede optimizar GradientIKSolver.
    public float extension = 1.0f;

    // Rotacion de REPOSO de cada segmento respecto del anterior (null = todas identidad).
    // Con theta = 0 la cadena adopta esta pose; los angulos se miden a partir de ella.
    public MyQuaternion[] restRotations;

    // Buffers internos para no reservar memoria en cada llamada.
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

    // Nombre de parametros (angles) de la cadena: 2 por articulacion.
    public int ParameterCount { get { return 2 * segmentCount; } }

    public float[] CreateParameters() { return new float[ParameterCount]; }

    // Longitud total de repos (sin extension).
    public float RestLength()
    {
        float sum = 0.0f;
        for (int i = 0; i < segmentCount; i++) sum += lengths[i];
        return sum;
    }

    // Longitud total actual (con la extensión aplicada).
    public float TotalLength() { return RestLength() * extension; }

    // Longitud actual del segment i.
    public float SegmentLength(int i) { return lengths[i] * extension; }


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

            // Normalizamos para evitar que el error numerico  se acumule a lo largo de la cadena.
            R = MyQuaternion.NormalizeSafe(R * qX * qZ);
            if (outRotations != null) outRotations[i] = R;

            p = p + R * (MyVector3.Up * (lengths[i] * extension));
            outPositions[i + 1] = p;
        }
    }

    // Posicion de la punta (efector final). Es la funcion que avaluara el coste.
    public MyVector3 EndEffector(float[] theta)
    {
        ComputeFK(theta, scratchPositions);
        return scratchPositions[segmentCount];
    }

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