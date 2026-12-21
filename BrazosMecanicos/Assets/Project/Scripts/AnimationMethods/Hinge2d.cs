[System.Serializable]
public class Hinge2d
{
    public float maxAngle;
    public float minAngle;

    public Hinge2d(float maxAngle, float minAngle)
    {    
        this.maxAngle = maxAngle;
        this.minAngle = minAngle;
    }

    public float AngleConstraint(float angle)
    {
        if (angle < minAngle) return minAngle;
        if(angle > maxAngle) return maxAngle;

        return angle;
    }
}