// Lo que GrabArmController necesita de una pinza. La implementan:
//   - TentacleGripper : pinza procedural (cilindros), para pruebas.
//   - ModelGripper    : la pinza del modelo 3D (nodo "pince" con 3 dedos de huesos).
public interface IGripper
{
    void SetOpenness(float openness);              // 1 = abierta, 0 = cerrada
    void CloseAround(MyVector3 center, float radius); // cerrar hasta tocar la esfera
    bool IsClosed { get; }
    int FingersInContact { get; }
    float GraspStandoff { get; }                   // distancia palma -> superficie para agarrar
    MyVector3 GraspCenter(float radius);           // donde deberia quedar el centro de una esfera agarrada

    // En coordenadas de la PUNTA del brazo (TipRotation): permiten apuntar con la pinza
    // aunque no este alineada con el ultimo segmento (en el modelo esta girada ~18 grados).
    MyVector3 GraspOffsetLocal(float radius);      // punta -> centro de agarre
    MyVector3 PalmAxisLocal { get; }               // hacia donde mira la palma
}