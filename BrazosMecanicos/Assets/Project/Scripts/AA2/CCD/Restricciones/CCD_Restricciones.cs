using UnityEngine;

public class CCD_Restricciones : MonoBehaviour
{
    public Transform Joint0;
    public Transform Joint1;
    public Transform Joint2;
    public Transform endEffector;

    private int index = 2;
    private MyVector3[] Joints = new MyVector3[3];
    private MyVector3[] Links = new MyVector3[3];

    public Transform target;

    public float tolerance = 1.0f;
    public float maxIterations = 100000;
    private int countIterations = 0;
    private float distance;

    private float angleRotation;
    private MyVector3 axisRotation;
    MyVector3[] referenceVectors = new MyVector3[2];

    private int bounceVariable;
    private int newIndex;

    // Limites en GRADOS (mas comodo en el Inspector). Se pasan a radianes al usarlos.
    public float[] maxTwist = { 10.0f, 10.0f, 10.0f };
    public float[] maxSwing = { 30.0f, 30.0f, 30.0f };

    private MyVector3[] restLinks;
    private MyQuaternion[] linkRotations;

    void Start()
    {
        Joints[0] = Joint0.Pos();
        Joints[1] = Joint1.Pos();
        Joints[2] = Joint2.Pos();

        getLinks();

        restLinks = (MyVector3[])Links.Clone();

        linkRotations = new MyQuaternion[3];

        for (int i = 0; i < 3; i++)
        {
            linkRotations[i] = MyQuaternion.IdentityQuaternion();
        }

        distance = MyVector3.Magnitude(Links[2]);

        bounceVariable = 0;
        newIndex = index - bounceVariable;
    }

    void Update()
    {
        for (int i = newIndex; i <= index; i++)
        {
            distance = MyVector3.Magnitude(endEffector.Pos() - target.Pos());

            if (countIterations < maxIterations && distance > tolerance)
            {
                MyVector3 currentJoint = Joints[i];
                getVectors(currentJoint);
                angleRotation = getAngleRotation(referenceVectors);
                axisRotation = getAxisRotation(referenceVectors);
                
                // Radianes directamente
                MyQuaternion rotation = MyQuaternion.AngleAxis(angleRotation, axisRotation);

                rotation = applyConstraints(i, rotation);
                UpdatePosition(i, rotation);
                updateLinkRotations(i, rotation);

                countIterations++;
            }
        }

        bounceVariable++;
        if (bounceVariable > 2) { bounceVariable = 0; }
        newIndex = index - bounceVariable;
    }


    void getLinks()
    {
        for (int i = 0; i < index; i++)
        {
            Links[i] = Joints[i+1] - Joints[i];
        }
        Links[index] = endEffector.Pos() - Joints[index];
    }

    void  getVectors(MyVector3 joint)
    {
        referenceVectors[0] = MyVector3.Normalize(endEffector.Pos() - joint);
        referenceVectors[1] = MyVector3.Normalize(target.Pos() - joint);
    }

    float getAngleRotation(MyVector3[] vectors)
    {
        float angle;
        angle = MyMath.Acos(MyMath.Clamp(MyVector3.Dot(vectors[0], vectors[1]), -1.0f, 1.0f));
        return angle;
    }

    MyVector3 getAxisRotation(MyVector3[] vectors)
    {
        MyVector3 axis = MyVector3.Cross(vectors[0], vectors[1]);
        axis.Normalize();
        return axis;
    }

    void UpdatePosition(int JointIndex, MyQuaternion q)
    {
        if (JointIndex < 2)
        {
            for (int i = JointIndex; i < index; i++)
            {
                Joints[i + 1] = Joints[i] + q * Links[i];
            }        
        }

        endEffector.SetPos(Joints[index] + q * Links[index]);

        Joint0.SetPos(Joints[0]);
        Joint1.SetPos(Joints[1]);
        Joint2.SetPos(Joints[2]);

        getLinks();
    }

    // Guardamos la rotacion acumulada de cada link respecto a la pose inicial.
    // Al girar la articulacion jointIndex giran todos los links que cuelgan de ella,
    // asi que a todos les aplicamos la misma rotacion. Sin esto applyConstraints
    // solo limitaria el giro de cada paso y no el angulo total de la articulacion.
    void updateLinkRotations(int jointIndex, MyQuaternion q)
    {
        for (int i = jointIndex; i <= index; i++)
        {
            linkRotations[i] = MyQuaternion.NormalizeSafe(q * linkRotations[i]);
        }
    }

    MyQuaternion applyConstraints(int jointIndex, MyQuaternion q)
    {    
        MyQuaternion parent = MyQuaternion.IdentityQuaternion();

        if (jointIndex > 0) { parent = linkRotations[jointIndex - 1]; }

        MyQuaternion local = MyQuaternion.Inverse(parent) * q * linkRotations[jointIndex];

        MyVector3 twistAxis = MyVector3.Normalize(restLinks[jointIndex]);

        MyQuaternion qTwist = getTwist(local, twistAxis);
        MyQuaternion qSwing = MyQuaternion.Inverse(qTwist) * local;

        qTwist = clampRotation(qTwist, maxTwist[jointIndex] * MyMath.Deg2Rad);
        qSwing = clampRotation(qSwing, maxSwing[jointIndex] * MyMath.Deg2Rad);

        local = qTwist * qSwing;

        return MyQuaternion.NormalizeSafe(parent * local * MyQuaternion.Inverse(linkRotations[jointIndex]));
    }

    // Descomposicion swing-twist: la parte "twist" es la proyeccion de la parte
    // vectorial del quaternion sobre el eje del link.
    MyQuaternion getTwist(MyQuaternion q, MyVector3 twistAxis)
    {    
        MyVector3 v = new MyVector3(q.x, q.y, q.z);
        MyVector3 p = MyVector3.Project(v, twistAxis);
        // OJO: nuestro constructor es (w, x, y, z)
        MyQuaternion twist = new MyQuaternion(q.w, p.x, p.y, p.z);
        return MyQuaternion.NormalizeSafe(twist);
    }

    // maxAngle en RADIANES
    MyQuaternion clampRotation(MyQuaternion q, float maxAngle) {

        float angle = MyQuaternion.Angle(MyQuaternion.IdentityQuaternion(), q);

        if (angle > maxAngle)
        {
            q = Interpolation.SLERP(MyQuaternion.IdentityQuaternion(), q, maxAngle / angle, true);
        }
        return q;
    }
}