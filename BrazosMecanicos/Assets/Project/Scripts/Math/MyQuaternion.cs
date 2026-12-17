using System;

// Quaternion propio (sustituye a UnityEngine.Quaternion).
// OJO: el constructor es (w, x, y, z) -> la parte escalar va PRIMERO
// (en Unity es al reves: new Quaternion(x, y, z, w)).
public struct MyQuaternion
{

    public float w; //scalar part
    public float x, y, z; //vectorial part


    public MyQuaternion(float w, float x, float y, float z)
    {

        this.w = w;
        this.x = x;
        this.y = y;
        this.z = z;

    }

    // Rotacion de "angle" RADIANES alrededor de "axis".
    // Se normaliza el eje para que el quaternion sea unitario.
    public MyQuaternion(MyVector3 axis, float angle)
    {

        axis = axis.Normalized();

        float halfAngle = angle * 0.5f;
        float s = MyMath.Sin(halfAngle);
        float c = MyMath.Cos(halfAngle);

        this.w = c;
        this.x = axis.x * s;
        this.y = axis.y * s;
        this.z = axis.z * s;
    }


    public static MyQuaternion IdentityQuaternion()
    {
        return new MyQuaternion(1.0f, 0.0f, 0.0f, 0.0f);
    }

    // Equivalente a Quaternion.AngleAxis pero con el angulo en RADIANES.
    // Si el eje es nulo (vectores paralelos en CCD) devuelve la identidad.
    public static MyQuaternion AngleAxis(float angle, MyVector3 axis)
    {

        if (axis.Magnitude() < MyMath.Epsilon) return IdentityQuaternion();
        return new MyQuaternion(axis, angle);
    }

    // Rotacio minima que porta la direccio "from" sobre la direccio "to"
    // (equivalent a Quaternion.FromToRotation de Unity).
    public static MyQuaternion FromToRotation(MyVector3 from, MyVector3 to)
    {

        MyVector3 a = from.Normalized();
        MyVector3 b = to.Normalized();
        float dot = MyVector3.Dot(a, b);

        if (dot > 0.99999f) return IdentityQuaternion();

        if (dot < -0.99999f)
        {
            // Vectors oposats: 180 graus al voltant de qualsevol eix perpendicular
            MyVector3 axis = MyVector3.Cross(MyVector3.Right, a);
            if (axis.Magnitude() < 1e-3f) axis = MyVector3.Cross(MyVector3.Up, a);
            return new MyQuaternion(axis, MyMath.PI);
        }

        return new MyQuaternion(MyVector3.Cross(a, b), MyMath.Acos(MyMath.Clamp(dot, -1.0f, 1.0f)));
    }

    public float Norm()
    {

        return MyMath.Sqrt(w * w + x * x + y * y + z * z);

    }

    public MyQuaternion Normalize()
    {

        float norm = Norm();

        if (norm < 1e-8f)
        {

            throw new InvalidOperationException("Cannot normalize a zero quaternion");

        }

        return new MyQuaternion(w / norm, x / norm, y / norm, z / norm);

    }

    // Version "segura": si el quaternion es (casi) cero devuelve la identidad
    // en vez de lanzar una excepcion (como hace Quaternion.Normalize de Unity).
    public static MyQuaternion NormalizeSafe(MyQuaternion q)
    {

        float norm = q.Norm();
        if (norm < 1e-8f) return IdentityQuaternion();
        return new MyQuaternion(q.w / norm, q.x / norm, q.y / norm, q.z / norm);
    }


    public MyQuaternion Conjugate()
    {

        return new MyQuaternion(w, -x, -y, -z);
    }

    // Inversa = conjugado / norma^2 (para quaternions unitarios es el conjugado).
    public static MyQuaternion Inverse(MyQuaternion q)
    {

        float n2 = q.w * q.w + q.x * q.x + q.y * q.y + q.z * q.z;
        if (n2 < 1e-8f) return IdentityQuaternion();
        MyQuaternion c = q.Conjugate();
        return new MyQuaternion(c.w / n2, c.x / n2, c.y / n2, c.z / n2);
    }

    public static MyQuaternion Multiply(MyQuaternion a, MyQuaternion b)
    {

        return new MyQuaternion(
            a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z,
            a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
            a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
            a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w
            );


    }

    // Rota el vector v con este quaternion: v' = q * (0, v) * q^-1
    public static MyVector3 Rotate(MyQuaternion q, MyVector3 v)
    {

        MyQuaternion p = new MyQuaternion(0.0f, v.x, v.y, v.z);
        MyQuaternion r = Multiply(q, Multiply(p, Inverse(q)));
        return new MyVector3(r.x, r.y, r.z);
    }

    // Operadores para poder escribir "q1 * q2" y "q * v" igual que en Unity.
    public static MyQuaternion operator *(MyQuaternion a, MyQuaternion b) { return Multiply(a, b); }
    public static MyVector3 operator *(MyQuaternion q, MyVector3 v) { return Rotate(q, v); }

    public static float ScalarProduct(MyQuaternion a, MyQuaternion b)
    {
        return a.w * b.w + a.x * b.x + a.y * b.y + a.z * b.z;

    }

    // Angulo (en RADIANES) que hay que girar para pasar de a a b.
    // Mismo calculo que Quaternion.Angle de Unity (que lo da en grados).
    public static float Angle(MyQuaternion a, MyQuaternion b)
    {

        float dot = MyMath.Min(MyMath.Abs(ScalarProduct(a, b)), 1.0f);
        return 2.0f * MyMath.Acos(dot);
    }

    public static MyQuaternion ProductByScalar(MyQuaternion a, float r)
    {

        return new MyQuaternion(r * a.w, r * a.x, r * a.y, r * a.z);

    }
    public static MyQuaternion Sum(MyQuaternion a, MyQuaternion b)
    {

        return new MyQuaternion(a.w + b.w, a.x + b.x, a.y + b.y, a.z + b.z);
    }

    public override string ToString() { return "(w:" + w + ", x:" + x + ", y:" + y + ", z:" + z + ")"; }

}