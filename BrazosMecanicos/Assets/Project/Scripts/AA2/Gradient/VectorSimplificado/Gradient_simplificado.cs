using UnityEngine;

public class Gradient_simplificado : MonoBehaviour
{
    public Transform Joint0;
    public Transform Joint1;
    public Transform Joint2;
    public Transform endEffector;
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
        l3 = MyVector3.Distance(Joint2.Pos(), endEffector.Pos());

        float d = MyVector3.Distance(endEffector.Pos(), target.Pos());
        costFunction = d * d;
        theta = MyVector3.Zero;
    }

    // Update is called once per frame
    void Update()
    {

        if (costFunction > tolerance)
        {

            gradient = CalculateGradient();
            theta += -alpha * gradient;
            endEffector.SetPos(GetEndEffectorPosition(theta));


            Joint1.SetPos(GetJoint1Position());
            Joint2.SetPos(GetJoint2Position());
        }

        float d = MyVector3.Distance(endEffector.Pos(), target.Pos());
        costFunction = d * d;
    }


    float Cost(MyVector3 theta) { 
        
        MyVector3 endEffector = GetEndEffectorPosition(theta);
        float d = MyVector3.Distance(endEffector, target.Pos());

        return d * d;

    }

    MyVector3 CalculateGradient()
    {

        MyVector3 gradientVector;

        float step = 0.0001f;

        MyVector3 thetaXPlus = new MyVector3(theta.x + step, theta.y, theta.z);
        MyVector3 thetaYPlus = new MyVector3(theta.x, theta.y + step, theta.z);
        MyVector3 thetaZPlus = new MyVector3(theta.x, theta.y, theta.z + step);

        float baseCost = Cost(theta);
        float DCostDX = (Cost(thetaXPlus) - baseCost) / step;
        float DCostDY = (Cost(thetaYPlus) - baseCost) / step;
        float DCostDZ = (Cost(thetaZPlus) - baseCost) / step;


        gradientVector = new MyVector3(DCostDX, DCostDY, DCostDZ);

        return gradientVector;


    }


    MyVector3 GetEndEffectorPosition(MyVector3 theta)
    {
        MyVector3 j0 = Joint0.Pos();
        MyVector3 newPosition = MyVector3.Zero;

        newPosition.x = j0.x + l1 * MyMath.Cos(theta.x)
                       + l2 * MyMath.Cos(theta.x + theta.y)
                       + l3 * MyMath.Cos(theta.x + theta.y + theta.z);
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
