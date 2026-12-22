using System.Collections.Generic;

// Cinematica directa sin Unity: trabaja sobre una lista de POSICIONES (MyVector3).
// El MonoBehaviour lee las posiciones de los Transform, llama a ApplyFK
// y despues las vuelve a escribir (ver UnityBridge.GetPositions / SetPositions).
public static class FK
{                                                                                  // index del pivote
    public static void ApplyFK(List<MyVector3> joints, MyVector3 axis, float angle, int joint = 0)
    {
        MyVector3 pivot = joints[joint];

        for (int index = joint + 1; index < joints.Count; index++)
        {
            MyVector3 pseudoLink = joints[index] - pivot;
            MyVector3 newPseudoLink = Rotation3D.QuaternionRot(pseudoLink, angle, axis);

            joints[index] = pivot + newPseudoLink;        
        }
    }
}