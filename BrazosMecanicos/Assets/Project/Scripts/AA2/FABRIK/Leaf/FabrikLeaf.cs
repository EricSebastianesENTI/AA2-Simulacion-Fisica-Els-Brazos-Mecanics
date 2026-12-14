using System.Collections.Generic;
using UnityEngine;

public class FabrikLeaf : MonoBehaviour
{
    public List<Transform> Joints;
    public Transform target;

    public int numberOfJoints;
    private MyVector3 endEffector;
    private int endEffectorIndex;
    
    private MyVector3[] Links;
    
    public float tolerance = 1.0f;
    public int maxIterations = 100000;
    public int countIterations = 0;

    public float distance;
   
    private float lambda;
    private MyVector3 initialPosition;// posición inicial de la base

    
    // Start is called before the first frame update
    void Start()
    {
        numberOfJoints = Joints.Count;

        Links = getLinks(Joints);
        initialPosition = Joints[0].Pos();
        DefineEndEffector();

        distance = MyVector3.Distance(endEffector, target.Pos());
     
    }

    // Update is called once per frame
    void Update()
    {
        if (countIterations < maxIterations && distance > tolerance) {

            Forward(Joints,target.Pos(), Links );
            Backward(Joints, Links, initialPosition);
                      
            countIterations++;

           // DefineEndEffector();
        }
        UpdateDistance();
    }

    MyVector3[] getLinks(List<Transform> Joints) { 
        
        int numberOfJoints = Joints.Count;
        MyVector3[] Links = new MyVector3[numberOfJoints-1];
        for (int i = 0; i < numberOfJoints - 1; i++)
        {
            Links[i] = Joints[i + 1].Pos() - Joints[i].Pos();
        }

        return Links;
    }

    void Forward(List<Transform> Joints, MyVector3 target, MyVector3[] Links) {

        Joints[endEffectorIndex].SetPos(target);

        for (int i = endEffectorIndex - 1; i >= 0; i--) { 
        
        MyVector3 current = Joints[i].Pos();
        MyVector3 next = Joints[i + 1].Pos();

        float linkSize = MyVector3.Magnitude(Links[i]);
        float denominator = MyVector3.Distance(current, next);

        lambda = linkSize / denominator;

        Joints[i].SetPos(lambda * current + (1 - lambda) * next);

        }

        for (int j = endEffectorIndex + 1; j < numberOfJoints; j++) {

            MyVector3 current = Joints[j].Pos();
            MyVector3 previous = Joints[j - 1].Pos();

            float linkSize = MyVector3.Magnitude(Links[j-1]);
            float denominator = MyVector3.Distance(current, previous);

            lambda = linkSize / denominator;

            Joints[j].SetPos(lambda * current + (1 - lambda) * previous);

        }
               
    }

    void Backward(List<Transform> Joints, MyVector3[] Links, MyVector3 rootPosition)
    {

        Joints[0].SetPos(rootPosition);

        for(int i = 1; i < numberOfJoints; i++)
        {
            MyVector3 previous = Joints[i - 1].Pos();
            MyVector3 current = Joints[i].Pos();

            float linkSize = MyVector3.Magnitude(Links[i-1]);
            float denominator = MyVector3.Distance(previous, current);
            lambda = linkSize / denominator;
            Joints[i].SetPos(lambda * current + (1 - lambda) * previous);
        }
    }



    void UpdateDistance() {

        distance = MyVector3.Distance(endEffector, target.Pos());

    }


    void DefineEndEffector()
    {
        endEffectorIndex = 0;

        for (int i = 1; i < numberOfJoints; i++) {
        
        if (MyVector3.Distance(Joints[i].Pos(), target.Pos())
                < MyVector3.Distance(Joints[endEffectorIndex].Pos(), target.Pos())){

                endEffectorIndex = i;

        }     
               
        }
        
        endEffector = Joints[endEffectorIndex].Pos();
    }
}
