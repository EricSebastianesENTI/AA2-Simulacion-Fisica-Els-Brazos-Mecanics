public class TentacleChain
{
    public readonly int segmentCount;

    public MyVector3 basePosition = MyVector3.Zero;
    public MyQuaternion baseRotation = MyQuaternion.IdentityQuaternion();

    // Longitud de cada segmento en reposo
    public readonly float[] restSegmentLengths;

    // Rotacion de reposo de cada segmento respecto del anterior
    public readonly MyQuaternion[] segmentRestRotations;

    // Factor telescopico: cada segmento mide restSegmentLengths[i] * telescopeFactor.
    // 1 = reposo, > 1 = estirado, < 1 = recogido. Lo ajusta GradientIKSolver.
    public float telescopeFactor = 1.0f;

    private readonly MyVector3[] tipScratch;   // para ComputeTipPosition (sin reservar memoria)

    private TentacleChain(int segmentCount)
    {
        this.segmentCount = segmentCount;
        restSegmentLengths = new float[segmentCount];
        segmentRestRotations = new MyQuaternion[segmentCount];
        tipScratch = new MyVector3[segmentCount + 1];
    }

    public static TentacleChain FromPoints(MyVector3[] points, MyQuaternion baseRotation)
    {
        TentacleChain chain = new TentacleChain(points.Length - 1);
        chain.basePosition = points[0];
        chain.baseRotation = baseRotation;

        MyQuaternion previousRotation = baseRotation;
        for (int i = 0; i < chain.segmentCount; i++)
        {
            MyVector3 segment = points[i + 1] - points[i];
            chain.restSegmentLengths[i] = segment.Magnitude();

            MyVector3 previousDirection = previousRotation * MyVector3.Up;
            MyQuaternion segmentRotation = MyQuaternion.NormalizeSafe(
                MyQuaternion.FromToRotation(previousDirection, segment) * previousRotation);

            chain.segmentRestRotations[i] = MyQuaternion.NormalizeSafe(
                MyQuaternion.Inverse(previousRotation) * segmentRotation);
            previousRotation = segmentRotation;
        }
        return chain;
    }

    // Numero de angulos de la cadena: 2 por articulacion
    public int AngleCount { get { return 2 * segmentCount; } }

    public float[] CreateAngleArray() { return new float[AngleCount]; }

    public float TotalRestLength()
    {
        float sum = 0.0f;
        for (int i = 0; i < segmentCount; i++) sum += restSegmentLengths[i];
        return sum;
    }

    public void ComputeForwardKinematics(float[] angles,
                                         MyVector3[] outJointPositions,
                                         MyQuaternion[] outSegmentRotations = null,
                                         MyVector3[] outRotationAxes = null)
    {
        MyQuaternion rotation = baseRotation;
        MyVector3 position = basePosition;
        outJointPositions[0] = position;

        for (int i = 0; i < segmentCount; i++)
        {
            rotation = rotation * segmentRestRotations[i];

            MyQuaternion bendX = MyQuaternion.AngleAxis(angles[2 * i], MyVector3.Right);
            MyQuaternion bendZ = MyQuaternion.AngleAxis(angles[2 * i + 1], MyVector3.Forward);

            if (outRotationAxes != null)
            {
                outRotationAxes[2 * i] = rotation * MyVector3.Right;
                outRotationAxes[2 * i + 1] = (rotation * bendX) * MyVector3.Forward;
            }

            // Normalizamos para que el error numerico no se acumule a lo largo de la cadena
            rotation = MyQuaternion.NormalizeSafe(rotation * bendX * bendZ);
            if (outSegmentRotations != null) outSegmentRotations[i] = rotation;

            position = position + rotation * (MyVector3.Up * (restSegmentLengths[i] * telescopeFactor));
            outJointPositions[i + 1] = position;
        }
    }

    // Posicion de la punta (efector final) para unos angulos dados.
    public MyVector3 ComputeTipPosition(float[] angles)
    {
        ComputeForwardKinematics(angles, tipScratch);
        return tipScratch[segmentCount];
    }
}