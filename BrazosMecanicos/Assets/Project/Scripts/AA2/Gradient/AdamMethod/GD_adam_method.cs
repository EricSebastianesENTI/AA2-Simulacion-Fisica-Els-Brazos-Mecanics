using UnityEngine;

public class GD_adam_method : MonoBehaviour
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


    // Parameters Adam's method - Adapt learning rate
    private float beta1 = 0.9f;
    private float beta2 = 0.999f;
    private float epsilon = 1e-8f;
    private int t = 1;
    private MyVector3 m_t = MyVector3.Zero;
    private MyVector3 v_t = MyVector3.Zero;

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

            t++;
            gradient = CalculateGradient();

            MyVector3 newAlpha = AdaptativeLearningRate(gradient);
            theta += -newAlpha;
            endEffector.SetPos(GetEndEffectorPosition(theta));


            Joint1.SetPos(GetJoint1Position());
            Joint2.SetPos(GetJoint2Position());
        }

        float d = MyVector3.Distance(endEffector.Pos(), target.Pos());
        costFunction = d * d;
    }


    MyVector3 AdaptativeLearningRate(MyVector3 gradient) {

        m_t = beta1 * m_t + (1 - beta1) * gradient;
        v_t = beta2 * v_t + (1 - beta2) * MyVector3.Scale(gradient, gradient);

        MyVector3 m_hat = m_t / (1 - MyMath.Pow(beta1, t));
        MyVector3 v_hat = v_t / (1 - MyMath.Pow(beta2, t));

        // epsilon va DENTRO del denominador (alpha * m / (sqrt(v) + eps)):
        // asi nunca se divide entre 0 si una componente del gradiente es 0.
        MyVector3 adaptiveAlpha = new MyVector3(alpha * m_hat.x / (MyMath.Sqrt(v_hat.x) + epsilon),
                                alpha * m_hat.y / (MyMath.Sqrt(v_hat.y) + epsilon),
                                alpha * m_hat.z / (MyMath.Sqrt(v_hat.z) + epsilon)  );

        return adaptiveAlpha;
     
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
