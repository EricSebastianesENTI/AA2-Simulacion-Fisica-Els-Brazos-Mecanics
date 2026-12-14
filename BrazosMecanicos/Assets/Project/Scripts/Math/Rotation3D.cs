using System;

public static class Rotation3D {

    public static MyVector3 MatrixRot(MyVector3 p, float angle, string axis) {

        float c = MyMath.Cos(angle);
        float s = MyMath.Sin(angle);


        if(axis == "z")
        {
            float newX = c * p.x - s * p.y;
            float newY = s * p.x + c * p.y;

            return new MyVector3(newX, newY, p.z);
        }

        if (axis == "x") {

            float newY = c * p.y - s * p.z;
            float newZ = s* p.y + c * p.z;

            return new MyVector3(p.x, newY, newZ);
        }

        if (axis == "y")
        {
            float newX = c * p.x + s * p.z;
            float newZ = -s * p.x + c * p.z;

            return new MyVector3(newX, p.y, newZ);
        }

        throw new ArgumentException("Axis must be x, y or z");

    }


    public static MyVector3 QuaternionRot(MyVector3 p, float angle, MyVector3 axis) {


        MyQuaternion q = new MyQuaternion(0, p.x, p.y, p.z);

        axis.Normalize();

        float c = MyMath.Cos(angle * 0.5f);
        float s = MyMath.Sin(angle * 0.5f);

        MyQuaternion alpha = new MyQuaternion(c, axis.x * s, axis.y * s, axis.z * s);
        MyQuaternion inverse_alpha = alpha.Conjugate();

        MyQuaternion result = MyQuaternion.Multiply(alpha, MyQuaternion.Multiply(q, inverse_alpha));

        return new MyVector3(result.x, result.y, result.z);

    
    }


    public static MyVector3 QuaternionRot(MyVector3 p, MyQuaternion q) {

        q = q.Normalize();
        MyQuaternion p_quat = new MyQuaternion(0.0f, p.x, p.y, p.z);
        MyQuaternion inverse_q = q.Conjugate();

        MyQuaternion result = MyQuaternion.Multiply(q, MyQuaternion.Multiply(p_quat, inverse_q));

        return new MyVector3(result.x, result.y, result.z);
    }




}
