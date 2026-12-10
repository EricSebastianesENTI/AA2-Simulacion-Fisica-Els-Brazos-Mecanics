using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class Fabrik : MonoBehaviour
{
    public List<Transform> Joints1;
    public List<Transform> Joints2;
    public List<Transform> JointsSB;
    
    public Transform target1;
    public Transform target2;
    public MyVector3 sbtarget;

    private MyVector3[] Links1;
    private MyVector3[] Links2;
    private MyVector3[] LinksSB;

    public float tolerance = 1.0f;
    public int maxIterations = 100000;
    public int countIterations = 0;

    public float distance1;
    public float distance2;

    private float lambda;
    private MyVector3 initialPosition;// posición inicial de la base

    



    // Start is called before the first frame update
    void Start()
    {
        Links1 = getLinks(Joints1);
        Links2 = getLinks(Joints2);
        LinksSB = getLinks(JointsSB);

        initialPosition = JointsSB[0].Pos();

       distance1 = MyVector3.Distance(Joints1.LastOrDefault().Pos(), target1.Pos());
       distance2 = MyVector3.Distance(Joints2.LastOrDefault().Pos(), target2.Pos()); 
    }

    // Update is called once per frame
    void Update()
    {
        if (countIterations < maxIterations && (distance1 > tolerance || distance2>tolerance )) {

            firstStage();
            secondStage();
                      
            countIterations++;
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

        int numberOfJoints = Joints.Count;
        Joints[numberOfJoints - 1].SetPos(target);

        for(int i = numberOfJoints-2; i >=0; i--) {

            MyVector3 current = Joints[i].Pos();
            MyVector3 next = Joints[i + 1].Pos();

            float linkSize = MyVector3.Magnitude(Links[i]);
            float denominator = MyVector3.Distance(current, next);
            
            lambda = linkSize / denominator;

            Joints[i].SetPos(lambda * current + (1 - lambda) * next);      
        }
        
    }

    void Backward(List<Transform> Joints, MyVector3[] Links, MyVector3 rootPosition)
    {

        int numberOfJoints = Joints.Count;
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

    void centroidSubBasePosition() {

        MyVector3 subbase1 = Joints1[0].Pos();
        MyVector3 subbase2 = Joints2[0].Pos();

        sbtarget = subbase1 + (subbase2 - subbase1) / 2;        
    }

    void firstStage() {

        Forward(Joints1, target1.Pos(), Links1);
        Forward(Joints2, target2.Pos(), Links2);
        centroidSubBasePosition();
        Forward(JointsSB, sbtarget, LinksSB);
    
    }

    void secondStage() {

        Backward(JointsSB, LinksSB, initialPosition);
        Backward(Joints1, Links1, JointsSB.LastOrDefault().Pos());
        Backward(Joints2, Links2, JointsSB.LastOrDefault().Pos());

    }

    void UpdateDistance() {

        distance1 = MyVector3.Distance(Joints1.LastOrDefault().Pos(), target1.Pos());
        distance2 = MyVector3.Distance(Joints2.LastOrDefault().Pos(), target2.Pos());
    }
}
