using UnityEngine;

public class CCD : MonoBehaviour
{
    // robot's arm
    public Transform Joint0;
    public Transform Joint1;
    public Transform Joint2;
    public Transform end;

    private int index = 2; ///
    private MyVector3[] Joints = new MyVector3[3];

    //target
    public Transform target;

    //method's parameters
    public float tolerance = 1.0f;
    public float maxIterations = 1e5f;
    private int countIterations = 0;
    private float distance;

    //rotation variables
    private float angleRotation;
    private MyVector3 axisRotation;

    //Conexions between Joints

    private MyVector3[] Links;

   

    // Start is called before the first frame update
    void Start()
    {
        Joints[0] = Joint0.Pos();
        Joints[1] = Joint1.Pos();
        Joints[2] = Joint2.Pos();

        getLinks();

        distance = MyVector3.Magnitude(Links[2]);
    }

    // Update is called once per frame
    void Update()
    {
        if (countIterations < maxIterations && distance > tolerance) { 
        
            MyVector3 currentJoint = Joints[index];
            MyVector3[] referenceVectors;
            referenceVectors = getVectors(currentJoint);
            angleRotation = getAngleRotation(referenceVectors);
            axisRotation = getAxisRotation(referenceVectors);
            // Nuestro AngleAxis trabaja en RADIANES (ya no hace falta pasar a grados)
            MyQuaternion rotation = MyQuaternion.AngleAxis(angleRotation, axisRotation);
            UpdatePosition(index, rotation);


            if (index == 0) {index = 2;
            }else { index--; }

            countIterations++;
        }

    }

    void getLinks() {

        Links = new MyVector3[3];
        for (int i = 0; i < 2; i++)
        {
            Links[i] = Joints[i + 1] - Joints[i];
        
        
        }

        Links[2] = end.Pos() - Joints[2];
    
    }

    MyVector3[] getVectors(MyVector3 joint)
    {
        MyVector3[] referenceVectors = new MyVector3[2];

        referenceVectors[0] = MyVector3.Normalize(end.Pos() - joint);
        referenceVectors[1] = MyVector3.Normalize(target.Pos() - joint);

        return referenceVectors;
    }

    float getAngleRotation(MyVector3[] vectors) {

        float angle;
        angle = MyMath.Acos(MyMath.Clamp(MyVector3.Dot(vectors[0], vectors[1]), -1.0f, 1.0f));
        return angle;
    }

    MyVector3 getAxisRotation(MyVector3[] vectors) {
        MyVector3 axis = MyVector3.Cross(vectors[0], vectors[1]);
        axis.Normalize();
        return axis;

    }

    void UpdatePosition(int index, MyQuaternion q) {

        if (index < 2) {

            for (int i = index; i < 2; i++)
            {
                Joints[i + 1] = Joints[i] + q * Links[i];
            }

        }

        end.SetPos(Joints[2] + q * Links[2]);

        Joint0.SetPos(Joints[0]);
        Joint1.SetPos(Joints[1]);
        Joint2.SetPos(Joints[2]);


        getLinks();
    }
    


}
