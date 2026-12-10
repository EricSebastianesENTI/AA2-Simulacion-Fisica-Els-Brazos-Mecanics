using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CCD : MonoBehaviour
{
    // robot's arm
    public Transform Joint0;
    public Transform Joint1;
    public Transform Joint2;
    public Transform end;

    private int index = 2; ///
    private Vector3[] Joints = new Vector3[3];

    //target
    public Transform target;

    //method's parameters
    public float tolerance = 1.0f;
    public float maxIterations = 1e5f;
    private int countIterations = 0;
    private float distance;

    //rotation variables
    private float angleRotation;
    private Vector3 axisRotation;

    //Conexions between Joints

    private Vector3[] Links;

   

    // Start is called before the first frame update
    void Start()
    {
        Joints[0] = Joint0.position;
        Joints[1] = Joint1.position;
        Joints[2] = Joint2.position;

        getLinks();

        distance = Vector3.Magnitude(Links[2]);
    }

    // Update is called once per frame
    void Update()
    {
        if (countIterations < maxIterations && distance > tolerance) { 
        
            Vector3 currentJoint = Joints[index];
            Vector3[] referenceVectors;
            referenceVectors = getVectors(currentJoint);
            angleRotation = getAngleRotation(referenceVectors);
            axisRotation = getAxisRotation(referenceVectors);
            Quaternion rotation = Quaternion.AngleAxis(angleRotation * 180 / Mathf.PI, axisRotation);
            UpdatePosition(index, rotation);


            if (index == 0) {index = 2;
            }else { index--; }

            countIterations++;
        }

    }

    void getLinks() {

        Links = new Vector3[3];
        for (int i = 0; i < 2; i++)
        {
            Links[i] = Joints[i + 1] - Joints[i];
        
        
        }

        Links[2] = end.position - Joints[2];
    
    }

    Vector3[] getVectors(Vector3 joint)
    {
        Vector3[] referenceVectors = new Vector3[2];

        referenceVectors[0] = Vector3.Normalize(end.position - joint);
        referenceVectors[1] = Vector3.Normalize(target.position - joint);

        return referenceVectors;
    }

    float getAngleRotation(Vector3[] vectors) {

        float angle;
        angle = Mathf.Acos(Mathf.Clamp(Vector3.Dot(vectors[0], vectors[1]), -1.0f, 1.0f));
        return angle;
    }

    Vector3 getAxisRotation(Vector3[] vectors) {
        Vector3 axis = Vector3.Cross(vectors[0], vectors[1]);
        axis.Normalize();
        return axis;

    }

    void UpdatePosition(int index, Quaternion q) {

        if (index < 2) {

            for (int i = index; i < 2; i++)
            {
                Joints[i + 1] = Joints[i] + q * Links[i];
            }

        }

        end.position = Joints[2] + q * Links[2];

        Joint0.position = Joints[0];
        Joint1.position = Joints[1];
        Joint2.position = Joints[2];


        getLinks();
    }
    


}
 