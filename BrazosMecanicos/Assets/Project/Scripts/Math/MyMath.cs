using System;

// Funciones matematicas propias (sustituye a UnityEngine.Mathf).
// Todo en RADIANES salvo que el nombre diga lo contrario.
public static class MyMath
{
    public const float PI = (float)Math.PI;
    public const float Deg2Rad = PI / 180.0f;
    public const float Rad2Deg = 180.0f / PI;
    public const float Epsilon = 1e-6f;

    public static float Sin(float a)  { return (float)Math.Sin(a); }
    public static float Cos(float a)  { return (float)Math.Cos(a); }
    public static float Tan(float a)  { return (float)Math.Tan(a); }
    public static float Asin(float a) { return (float)Math.Asin(a); }
    public static float Acos(float a) { return (float)Math.Acos(a); }
    public static float Atan2(float y, float x) { return (float)Math.Atan2(y, x); }

    public static float Sqrt(float a) { return (float)Math.Sqrt(a); }
    public static float Pow(float a, float b) { return (float)Math.Pow(a, b); }
    public static float Abs(float a)  { return Math.Abs(a); }

    public static float Min(float a, float b) { return a < b ? a : b; }
    public static float Max(float a, float b) { return a > b ? a : b; }

    public static float Clamp(float value, float min, float max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }

    public static float Clamp01(float value) { return Clamp(value, 0.0f, 1.0f); }

    public static float Lerp(float a, float b, float t) { return a + (b - a) * t; }
}
