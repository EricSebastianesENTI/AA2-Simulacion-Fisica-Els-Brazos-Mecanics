using UnityEngine;

public class Simulation : MonoBehaviour
{

    public Transform objectA;
    public Transform objectB;
    public Transform objectC;
    public Transform objectD;



    public float time = 0.0f;
    public float dt = 0.1f;

    private MyVector2 initialPositionA;
    private MyVector2 initialPositionB;
    private MyVector3 initialPositionC;
    private MyVector3 initialPositionD;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    { 
        initialPositionA = objectA.position.ToMy2();
        initialPositionB = objectB.position.ToMy2();
        initialPositionC = objectC.Pos();
        initialPositionD = objectD.Pos();

    }

    // Update is called once per frame
    void Update()
    {
        float angle = time;

        MyVector2 pA = Rotation2D.MatrixRot(initialPositionA, angle);
        MyVector2 pB = Rotation2D.ComplexRot(initialPositionB, angle);
        MyVector3 pC = Rotation3D.MatrixRot(initialPositionC, angle, "z");

        MyVector3 axis = new MyVector3(0.0f, 0.0f, 1.0f);
        MyVector3 pD = Rotation3D.QuaternionRot(initialPositionD, angle, axis);

        objectA.position = pA.ToUnity();
        objectB.position = pB.ToUnity();
        objectC.SetPos(pC);
        objectD.SetPos(pD);

        time += dt;
        
    } 
}
