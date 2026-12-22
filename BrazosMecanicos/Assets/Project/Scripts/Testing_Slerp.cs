using UnityEngine;

public class Testing_Slerp : MonoBehaviour
{

    public Transform objectA;

    private float time = 0.0f;
    public float dt = 0.02f;

    public float angleRotation = MyMath.PI / 2;
    public MyVector3 RotationAxis = new MyVector3(0.0f, 0.0f, 1.0f);

    MyQuaternion initialQuaternion;

    MyVector3 initialPosition;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        initialQuaternion = MyQuaternion.IdentityQuaternion();
        initialPosition = objectA.Pos();
    }

    // Update is called once per frame
    void Update()
    {   
        if (time < 1.0f)
        {
            //MyQuaternion currentQuaternion = Interpolation.SLERP(initialQuaternion, finalQuaternion, time);
            MyQuaternion currentQuaternion = Interpolation.SLERP(initialQuaternion, angleRotation, RotationAxis, time);
            MyVector3 pA = Rotation3D.QuaternionRot(initialPosition, currentQuaternion);

            objectA.SetPos(pA);

            time = MyMath.Min(time + dt, 1.0f);


        }
        
        /* MyVector3 pA = Rotation3D.QuaternionRot(initialPosition, finalQuaternion);
        objectA.SetPos(pA);
        */
    }

}
