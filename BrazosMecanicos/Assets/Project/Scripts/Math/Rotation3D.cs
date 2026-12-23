public static class Rotation3D
{
    public static MyVector3 QuaternionRot(MyVector3 p, float angle, MyVector3 axis)
    {
        MyQuaternion q = new MyQuaternion(0, p.x, p.y, p.z);

        axis.Normalize();

        float c = MyMath.Cos(angle * 0.5f);
        float s = MyMath.Sin(angle * 0.5f);

        MyQuaternion alpha = new MyQuaternion(c, axis.x * s, axis.y * s, axis.z * s);
        MyQuaternion inverse_alpha = alpha.Conjugate();

        MyQuaternion result = MyQuaternion.Multiply(alpha, MyQuaternion.Multiply(q, inverse_alpha));

        return new MyVector3(result.x, result.y, result.z);
    }
}