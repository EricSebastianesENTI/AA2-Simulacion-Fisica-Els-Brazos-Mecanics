using System.Collections.Generic;
using UnityEngine;

// UNICO punto de contacto entre la libreria matematica propia y Unity.
// Solo sirve para leer/escribir posiciones (y ahora rotaciones) de los Transform:
// todos los calculos se hacen con MyVector3 / MyQuaternion / MyMath.
public static class UnityBridge
{
    // Unity -> nuestro
    public static MyVector3 ToMy(this Vector3 v) { return new MyVector3(v.x, v.y, v.z); }
    public static MyVector2 ToMy2(this Vector3 v) { return new MyVector2(v.x, v.y); }

    // nuestro -> Unity
    public static Vector3 ToUnity(this MyVector3 v) { return new Vector3(v.x, v.y, v.z); }
    public static Vector3 ToUnity(this MyVector2 v, float z = 0.0f) { return new Vector3(v.x, v.y, z); }

    // Quaternions. OJO con el orden:
    //   MyQuaternion(w, x, y, z)   vs   UnityEngine.Quaternion(x, y, z, w)
    public static MyQuaternion ToMy(this Quaternion q) { return new MyQuaternion(q.w, q.x, q.y, q.z); }
    public static Quaternion ToUnity(this MyQuaternion q) { return new Quaternion(q.x, q.y, q.z, q.w); }

    // Posicion de un Transform directamente como MyVector3
    public static MyVector3 Pos(this Transform t) { return t.position.ToMy(); }
    public static void SetPos(this Transform t, MyVector3 p) { t.position = p.ToUnity(); }

    // Rotacion de un Transform directamente como MyQuaternion
    public static MyQuaternion Rot(this Transform t) { return t.rotation.ToMy(); }
    public static void SetRot(this Transform t, MyQuaternion q) { t.rotation = q.ToUnity(); }

    // Listas de joints
    public static List<MyVector3> GetPositions(List<Transform> transforms)
    {
        List<MyVector3> result = new List<MyVector3>(transforms.Count);
        for (int i = 0; i < transforms.Count; i++) result.Add(transforms[i].Pos());
        return result;
    }

    public static void SetPositions(List<Transform> transforms, List<MyVector3> positions)
    {
        for (int i = 0; i < transforms.Count; i++) transforms[i].SetPos(positions[i]);
    }
}