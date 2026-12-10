using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.VisualScripting.FullSerializer;
using UnityEngine;

public class Fabrik : MonoBehaviour
{
    public List<Transform> Joints1;
    public List<Transform> Joints2;
    public List<Transform> JointsSB;
    
    public Transform target1;
    public Transform target2;
    public Vector3 sbtarget;

    private Vector3[] Links1;
    private Vector3[] Links2;
    private Vector3[] LinksSB;

    public float tolerance = 1.0f;
    public int maxIterations = 100000;
    public int countIterations = 0;

    public float distance1;
    public float distance2;

    private float lambda;
    private Vector3 initialPosition;// posición inicial de la base

    



    // Start is called before the first frame update
    void Start()
    {
        Links1 = getLinks(Joints1);
        Links2 = getLinks(Joints2);
        LinksSB = getLinks(JointsSB);

        initialPosition = JointsSB[0].position;

       distance1 = Vector3.Distance(Joints1.LastOrDefault().position, target1.position);
       distance2 = Vector3.Distance(Joints2.LastOrDefault().position, target2.position); 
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

    Vector3[] getLinks(List<Transform> Joints) { 
        
        int numberOfJoints = Joints.Count;
        Vector3[] Links = new Vector3[numberOfJoints-1];
        for (int i = 0; i < numberOfJoints - 1; i++)
        {
            Links[i] = Joints[i + 1].position - Joints[i].position;
        }

        return Links;
    }

    void Forward(List<Transform> Joints, Vector3 target, Vector3[] Links) {

        int numberOfJoints = Joints.Count;
        Joints[numberOfJoints - 1].position = target;

        for(int i = numberOfJoints-2; i >=0; i--) {

            float linkSize = Vector3.Magnitude(Links[i]);
            float denominator =            
                Vector3.Distance(Joints[i].position, Joints[i + 1].position);
            
            lambda = linkSize / denominator;

            Joints[i].position
                = lambda * Joints[i].position + (1 - lambda) * Joints[i + 1].position;      
        }
        
    }

    void Backward(List<Transform> Joints, Vector3[] Links, Vector3 rootPosition)
    {

        int numberOfJoints = Joints.Count;
        Joints[0].position = rootPosition;

        for(int i = 1; i < numberOfJoints; i++)
        {
            float linkSize = Vector3.Magnitude(Links[i-1]);
            float denominator = Vector3.Distance(Joints[i - 1].position, Joints[i].position);
            lambda = linkSize / denominator;
            Joints[i].position = lambda * Joints[i].position + (1 - lambda) * Joints[i - 1].position;
        }
    }

    void centroidSubBasePosition() {

        Vector3 subbase1 = Joints1[0].position;
        Vector3 subbase2 = Joints2[0].position;

        sbtarget = subbase1 + (subbase2 - subbase1) / 2;        
    }

    void firstStage() {

        Forward(Joints1, target1.position, Links1);
        Forward(Joints2, target2.position, Links2);
        centroidSubBasePosition();
        Forward(JointsSB, sbtarget, LinksSB);
    
    }

    void secondStage() {

        Backward(JointsSB, LinksSB, initialPosition);
        Backward(Joints1, Links1, JointsSB.LastOrDefault().position);
        Backward(Joints2, Links2, JointsSB.LastOrDefault().position);

    }

    void UpdateDistance() {

        distance1 = Vector3.Distance(Joints1.LastOrDefault().position, target1.position);
        distance2 = Vector3.Distance(Joints2.LastOrDefault().position, target2.position);
    }
}
