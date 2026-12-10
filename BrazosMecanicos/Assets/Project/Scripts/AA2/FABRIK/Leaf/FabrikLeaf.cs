using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.VisualScripting.FullSerializer;
using UnityEngine;

public class FabrikLeaf : MonoBehaviour
{
    public List<Transform> Joints;
    public Transform target;

    public int numberOfJoints;
    private Vector3 endEffector;
    private int endEffectorIndex;
    
    private Vector3[] Links;
    
    public float tolerance = 1.0f;
    public int maxIterations = 100000;
    public int countIterations = 0;

    public float distance;
   
    private float lambda;
    private Vector3 initialPosition;// posición inicial de la base

    
    // Start is called before the first frame update
    void Start()
    {
        numberOfJoints = Joints.Count;

        Links = getLinks(Joints);
        initialPosition = Joints[0].position;
        DefineEndEffector();

        distance = Vector3.Distance(endEffector, target.position);
     
    }

    // Update is called once per frame
    void Update()
    {
        if (countIterations < maxIterations && distance > tolerance) {

            Forward(Joints,target.position, Links );
            Backward(Joints, Links, initialPosition);
                      
            countIterations++;

           // DefineEndEffector();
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

        Joints[endEffectorIndex].position = target;

        for (int i = endEffectorIndex - 1; i >= 0; i--) { 
        
        float linkSize = Vector3.Magnitude(Links[i]);
        float denominator =
        Vector3.Distance(Joints[i].position, Joints[i + 1].position);

        lambda = linkSize / denominator;

        Joints[i].position
           = lambda * Joints[i].position + (1 - lambda) * Joints[i + 1].position;

        }

        for (int j = endEffectorIndex + 1; j < numberOfJoints; j++) {

            float linkSize = Vector3.Magnitude(Links[j-1]);
            float denominator =
            Vector3.Distance(Joints[j].position, Joints[j - 1].position);

            lambda = linkSize / denominator;

            Joints[j].position
               = lambda * Joints[j].position + (1 - lambda) * Joints[j - 1].position;

        }
               
    }

    void Backward(List<Transform> Joints, Vector3[] Links, Vector3 rootPosition)
    {

        Joints[0].position = rootPosition;

        for(int i = 1; i < numberOfJoints; i++)
        {
            float linkSize = Vector3.Magnitude(Links[i-1]);
            float denominator = Vector3.Distance(Joints[i - 1].position, Joints[i].position);
            lambda = linkSize / denominator;
            Joints[i].position = lambda * Joints[i].position + (1 - lambda) * Joints[i - 1].position;
        }
    }



    void UpdateDistance() {

        distance = Vector3.Distance(endEffector, target.position);

    }


    void DefineEndEffector()
    {
        endEffectorIndex = 0;

        for (int i = 1; i < numberOfJoints; i++) {
        
        if (Vector3.Distance(Joints[i].position, target.position)
                < Vector3.Distance(Joints[endEffectorIndex].position, target.position)){

                endEffectorIndex = i;

        }     
               
        }
        
        endEffector = Joints[endEffectorIndex].position;
    }
}
