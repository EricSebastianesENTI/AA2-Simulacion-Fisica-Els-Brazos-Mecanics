using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CCD_Restricciones : MonoBehaviour
{
    public Transform Joint0;
    public Transform Joint1;
    public Transform Joint2;
    public Transform endEffector;

    private int index = 2;
    private Vector3[] Joints = new Vector3[3];
    private Vector3[] Links = new Vector3[3];

    public Transform target;

    public float tolerance = 1.0f;
    public float maxIterations = 100000;
    private int countIterations = 0;
    private float distance;

    private float angleRotation;
    private Vector3 axisRotation;
    Vector3[] referenceVectors = new Vector3[2];

    private int bounceVariable;
    private int newIndex;


    public float[] maxTwist = { 10.0f, 10.0f, 10.0f };
    public float[] maxSwing = { 30.0f, 30.0f, 30.0f };

    private Vector3[] restLinks;
    private Quaternion[] linkRotations;

    // Start is called before the first frame update
    void Start()
    {
        Joints[0] = Joint0.position;
        Joints[1] = Joint1.position;
        Joints[2] = Joint2.position;

        getLinks();

        restLinks = (Vector3[])Links.Clone();

        linkRotations = new Quaternion[3];

        for (int i = 0; i < 3; i++)
        {
            linkRotations[i] = Quaternion.identity;
        }

        distance = Vector3.Magnitude(Links[2]);

        bounceVariable = 0;
        newIndex = index - bounceVariable;

    }

    // Update is called once per frame
    void Update()
    {


        for (int i = newIndex; i <= index; i++)
        {

            distance = Vector3.Magnitude(endEffector.position - target.position);

            if (countIterations < maxIterations && distance > tolerance)
            {

                Vector3 currentJoint = Joints[i];
                getVectors(currentJoint);
                angleRotation = getAngleRotation(referenceVectors);
                axisRotation = getAxisRotation(referenceVectors);
                
                Quaternion rotation = Quaternion.AngleAxis(angleRotation * 180 / Mathf.PI, axisRotation);

                rotation = applyConstraints(i, rotation);
                UpdatePosition(i, rotation);
                                     
                countIterations++;

            }  


        }

        bounceVariable++;
        if (bounceVariable > 2) { bounceVariable = 0; }
        newIndex = index - bounceVariable;
    }


    void getLinks() {

        for (int i = 0; i < index; i++) {
            Links[i] = Joints[i+1] - Joints[i];
        
        }
        Links[index] = endEffector.position - Joints[index];
    }

    void  getVectors(Vector3 joint) {

        referenceVectors[0] = Vector3.Normalize(endEffector.position - joint);
        referenceVectors[1] = Vector3.Normalize(target.position - joint);
    
    }

    float getAngleRotation(Vector3[] vectors) {

        float angle;
        angle = Mathf.Acos(Mathf.Clamp(Vector3.Dot(vectors[0], vectors[1]), -1.0f, 1.0f));
        return angle;
    }

    Vector3 getAxisRotation(Vector3[] vectors)
    {
        Vector3 axis = Vector3.Cross(vectors[0], vectors[1]);
        axis.Normalize();
        return axis;
    }


    void UpdatePosition(int JointIndex, Quaternion q) {

        if (JointIndex < 2) {

            for (int i = JointIndex; i < index; i++)
            {
                Joints[i + 1] = Joints[i] + q * Links[i];
            }
        
        }

        endEffector.position= Joints[index] + q * Links[index];

        Joint0.position = Joints[0];
        Joint1.position = Joints[1];
        Joint2.position = Joints[2];

        

        getLinks();
       
    }


    Quaternion applyConstraints(int jointIndex, Quaternion q) { 
    
    
        Quaternion parent = Quaternion.identity;

        if (jointIndex > 0) { parent = linkRotations[jointIndex - 1]; }

        Quaternion local = Quaternion.Inverse(parent)* q * linkRotations[jointIndex];

        Vector3 twistAxis = Vector3.Normalize(restLinks[jointIndex]);

        Quaternion qTwist = getTwist(local, twistAxis);
        Quaternion qSwing = Quaternion.Inverse(qTwist) * local;

        qTwist = clampRotation(qTwist, maxTwist[jointIndex]);
        qSwing = clampRotation(qSwing, maxSwing[jointIndex]);

        local = qTwist * qSwing;

        return Quaternion.Normalize(parent * local * Quaternion.Inverse(linkRotations[jointIndex]));

       
    }

    Quaternion getTwist(Quaternion q, Vector3 twistAxis) { 
    
        Vector3 v = new Vector3(q.x, q.y, q.z);
        Vector3 p = Vector3.Project(v, twistAxis);
        Quaternion twist = new Quaternion(p.x, p.y, p.z, q.w);
        return Quaternion.Normalize(twist);
    
    }


    Quaternion clampRotation(Quaternion q, float maxAngle) {

        float angle = Quaternion.Angle(Quaternion.identity, q);

        if (angle > maxAngle)
        {

            q = Quaternion.Slerp(Quaternion.identity, q, maxAngle / angle);
        }

        return q;
    }
}
