using System;

// Vector 3D propio (sustituye a UnityEngine.Vector3).
// [Serializable] + campos publicos => se puede editar desde el Inspector.
[Serializable]
public struct MyVector3
{
    public float x;
    public float y;
    public float z;

    public MyVector3(float x, float y, float z)
    {
        this.x = x;
        this.y = y;
        this.z = z;
    }

    public static MyVector3 Zero    { get { return new MyVector3(0.0f, 0.0f, 0.0f); } }
    public static MyVector3 One     { get { return new MyVector3(1.0f, 1.0f, 1.0f); } }
    public static MyVector3 Right   { get { return new MyVector3(1.0f, 0.0f, 0.0f); } }
    public static MyVector3 Up      { get { return new MyVector3(0.0f, 1.0f, 0.0f); } }
    public static MyVector3 Forward { get { return new MyVector3(0.0f, 0.0f, 1.0f); } }

    // ---------- Operadores ----------
    public static MyVector3 operator +(MyVector3 a, MyVector3 b) { return new MyVector3(a.x + b.x, a.y + b.y, a.z + b.z); }
    public static MyVector3 operator -(MyVector3 a, MyVector3 b) { return new MyVector3(a.x - b.x, a.y - b.y, a.z - b.z); }
    public static MyVector3 operator -(MyVector3 a) { return new MyVector3(-a.x, -a.y, -a.z); }
    public static MyVector3 operator *(MyVector3 a, float s) { return new MyVector3(a.x * s, a.y * s, a.z * s); }
    public static MyVector3 operator *(float s, MyVector3 a) { return new MyVector3(a.x * s, a.y * s, a.z * s); }
    public static MyVector3 operator /(MyVector3 a, float s) { return new MyVector3(a.x / s, a.y / s, a.z / s); }

    // ---------- Longitud ----------
    public float SqrMagnitude() { return x * x + y * y + z * z; }
    public float Magnitude()    { return MyMath.Sqrt(SqrMagnitude()); }

    public static float Magnitude(MyVector3 v) { return v.Magnitude(); }

    // Devuelve una copia normalizada. Si el vector es (casi) cero devuelve cero
    // (mismo comportamiento que Unity, para no dividir entre 0).
    public MyVector3 Normalized()
    {
        float m = Magnitude();
        if (m < MyMath.Epsilon) return Zero;
        return this / m;
    }

    // Normaliza ESTE vector (modifica x, y, z).
    public void Normalize()
    {
        this = Normalized();
    }

    public static MyVector3 Normalize(MyVector3 v) { return v.Normalized(); }

    // ---------- Productos ----------
    public static float Dot(MyVector3 a, MyVector3 b)
    {
        return a.x * b.x + a.y * b.y + a.z * b.z;
    }

    public static MyVector3 Cross(MyVector3 a, MyVector3 b)
    {
        return new MyVector3(
            a.y * b.z - a.z * b.y,
            a.z * b.x - a.x * b.z,
            a.x * b.y - a.y * b.x);
    }

    // Producto componente a componente (Hadamard).
    public static MyVector3 Scale(MyVector3 a, MyVector3 b)
    {
        return new MyVector3(a.x * b.x, a.y * b.y, a.z * b.z);
    }

    // ---------- Utilidades ----------
    public static float Distance(MyVector3 a, MyVector3 b) { return (a - b).Magnitude(); }

    // Proyeccion de v sobre la direccion "onto".
    public static MyVector3 Project(MyVector3 v, MyVector3 onto)
    {
        float sqr = onto.SqrMagnitude();
        if (sqr < MyMath.Epsilon) return Zero;
        return onto * (Dot(v, onto) / sqr);
    }

    // Angulo entre dos vectores en RADIANES.
    public static float Angle(MyVector3 a, MyVector3 b)
    {
        float d = Dot(a.Normalized(), b.Normalized());
        return MyMath.Acos(MyMath.Clamp(d, -1.0f, 1.0f));
    }

    public static MyVector3 Lerp(MyVector3 a, MyVector3 b, float t)
    {
        return a + (b - a) * t;
    }

    public override string ToString() { return "(" + x + ", " + y + ", " + z + ")"; }
}
