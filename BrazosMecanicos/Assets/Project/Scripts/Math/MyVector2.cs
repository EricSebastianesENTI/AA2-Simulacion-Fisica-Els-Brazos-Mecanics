using System;

// Vector 2D propio (sustituye a UnityEngine.Vector2).
// [Serializable] + campos publicos => se puede editar desde el Inspector.
[Serializable]
public struct MyVector2
{
    public float x;
    public float y;

    public MyVector2(float x, float y)
    {
        this.x = x;
        this.y = y;
    }

    public static MyVector2 Zero { get { return new MyVector2(0.0f, 0.0f); } }

    // ---------- Operadores ----------
    public static MyVector2 operator +(MyVector2 a, MyVector2 b) { return new MyVector2(a.x + b.x, a.y + b.y); }
    public static MyVector2 operator -(MyVector2 a, MyVector2 b) { return new MyVector2(a.x - b.x, a.y - b.y); }
    public static MyVector2 operator -(MyVector2 a) { return new MyVector2(-a.x, -a.y); }
    public static MyVector2 operator *(MyVector2 a, float s) { return new MyVector2(a.x * s, a.y * s); }
    public static MyVector2 operator *(float s, MyVector2 a) { return new MyVector2(a.x * s, a.y * s); }
    public static MyVector2 operator /(MyVector2 a, float s) { return new MyVector2(a.x / s, a.y / s); }

    // ---------- Metodos ----------
    public float Magnitude() { return MyMath.Sqrt(x * x + y * y); }

    public static float Dot(MyVector2 a, MyVector2 b) { return a.x * b.x + a.y * b.y; }

    public static float Distance(MyVector2 a, MyVector2 b) { return (a - b).Magnitude(); }

    public override string ToString() { return "(" + x + ", " + y + ")"; }
}
