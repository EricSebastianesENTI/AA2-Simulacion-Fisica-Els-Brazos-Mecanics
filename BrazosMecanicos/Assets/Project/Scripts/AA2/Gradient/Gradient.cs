using UnityEngine;

public class Gradient : MonoBehaviour
{
    public Transform Joint0;
    public Transform Joint1;
    public Transform Joint2;
    public Transform endFactor;
    public Transform target;


    public float alpha = 0.1f;
    private float tolerance = 1f;
    private float costFunction; 
    private MyVector3 gradient;
    private MyVector3 theta; 


    private float l1;
    private float l2;
    private float l3;

    // Start is called before the first frame update
    void Start()
    {
        l1 = MyVector3.Distance(Joint0.Pos(), Joint1.Pos());
        l2 = MyVector3.Distance(Joint1.Pos(), Joint2.Pos());
        l3 = MyVector3.Distance(Joint2.Pos(), endFactor.Pos());

        float d = MyVector3.Distance(endFactor.Pos(), target.Pos());
        costFunction = d * d;
        theta = MyVector3.Zero;
    }

    // Update is called once per frame
    void Update()
    {
       
        if (costFunction > tolerance) {

            gradient = CalculateGradient();
            theta += -alpha * gradient;
            endFactor.SetPos(GetEndFactorPosition());
            

            Joint1.SetPos(GetJoint1Position());
            Joint2.SetPos(GetJoint2Position());
        }

        float d = MyVector3.Distance(endFactor.Pos(), target.Pos());
        costFunction = d * d;

    }


    MyVector3 CalculateGradient() {

        MyVector3 gradientVector = MyVector3.Zero;

        MyVector3 coeff = 2 * (endFactor.Pos() - target.Pos());

        gradientVector.x = -coeff.x * (l1 * MyMath.Sin(theta.x) 
            + l2 * MyMath.Sin(theta.x + theta.y) 
            + l3 * MyMath.Sin(theta.x + theta.y + theta.z)) 
            + coeff.y * (l1 * MyMath.Cos(theta.x) + 
            l2 * MyMath.Cos(theta.x + theta.y) +
            l3 * MyMath.Cos(theta.x + theta.y + theta.z));

        gradientVector.y = -coeff.x * (l2 * MyMath.Sin(theta.x + theta.y)
            + l3 * MyMath.Sin(theta.x + theta.y + theta.z))
            + coeff.y * (l2 * MyMath.Cos(theta.x + theta.y) +
            l3 * MyMath.Cos(theta.x + theta.y + theta.z));

        gradientVector.z = -coeff.x * (l3 * MyMath.Sin(theta.x + theta.y + theta.z))  
                         + coeff.y * ( l3 * MyMath.Cos(theta.x + theta.y + theta.z));


        gradientVector.Normalize();

        return gradientVector;
    
            
    }


    MyVector3 GetEndFactorPosition() 
    {
        MyVector3 j0 = Joint0.Pos();
        MyVector3 newPosition = MyVector3.Zero;

        newPosition.x = j0.x + l1 * MyMath.Cos(theta.x) 
                       + l2 * MyMath.Cos(theta.x + theta.y)
                       + l3*MyMath.Cos(theta.x + theta.y + theta.z); 
        newPosition.y = j0.y + l1 * MyMath.Sin(theta.x)
                       + l2 * MyMath.Sin(theta.x + theta.y)
                       + l3 * MyMath.Sin(theta.x + theta.y + theta.z);

        newPosition.z = 0;

        return newPosition;
    }

    MyVector3 GetJoint2Position()
    {
        MyVector3 j0 = Joint0.Pos();
        MyVector3 newPosition = MyVector3.Zero;

        newPosition.x = j0.x + l1 * MyMath.Cos(theta.x)
                       + l2 * MyMath.Cos(theta.x + theta.y);
        newPosition.y = j0.y + l1 * MyMath.Sin(theta.x)
                       + l2 * MyMath.Sin(theta.x + theta.y);

        newPosition.z = 0;

        return newPosition;
    }

    MyVector3 GetJoint1Position()
    {
        MyVector3 j0 = Joint0.Pos();
        MyVector3 newPosition = MyVector3.Zero;

        newPosition.x = j0.x + l1 * MyMath.Cos(theta.x);
        newPosition.y = j0.y + l1 * MyMath.Sin(theta.x);

        newPosition.z = 0;

        return newPosition;
    }


}
