using UnityEngine;

// Camara en tercera persona que sigue al Dr. Octopus desde DETRAS.
//   Clic derecho + raton : orbitar          Rueda : acercar / alejar
// Ponla en la Main Camera y arrastra la raiz del modelo a "target".
//
//   pivote  = objetivo + arriba * height        (seguido con suavizado exponencial)
//   rot     = AngleAxis(yaw, Y) * AngleAxis(pitch, X)
//   camara  = pivote - rot * adelante * distance,   mirando con "rot"
//
// - autoFit: al empezar mide la altura del personaje (sus mallas) y ajusta distancia y
//   altura en proporcion. Asi funciona igual si el modelo mide 2 m o 20 m.
// - "Detras" se calcula con el BodyFrame de DocOckModelSetup (el delante real del cuerpo),
//   no con el forward de la raiz, que en un FBX puede apuntar a cualquier lado.
// - Solo se coloca detras al empezar. Despues la camara SOLO la mueves tu (clic derecho):
//   el movimiento del personaje es relativo a la camara, y si ella girase sola con el
//   personaje, A/S/D lo harian girar sin parar.
[DefaultExecutionOrder(300)]   // despues de que todo se haya movido
public class DocOckCamera : MonoBehaviour
{
    public Transform target;

    [Header("Distancia (si autoFit, en multiplos de la altura del personaje)")]
    public bool autoFit = true;
    public float distanceFactor = 2.6f;   // distancia = altura * factor
    public float heightFactor = 0.9f;     // altura del pivote = altura * factor
    public float distance = 10.0f;        // m (se sobrescribe si autoFit)
    public float height = 2.0f;           // m (se sobrescribe si autoFit)
    public float minDistance = 3.0f;
    public float maxDistance = 30.0f;

    [Header("Angulos")]
    public float yaw = 0.0f;              // grados
    public float pitch = 18.0f;           // grados (positivo = mira hacia abajo)
    public float minPitch = -5.0f;
    public float maxPitch = 75.0f;
    public float sensitivity = 0.2f;      // grados por pixel
    public bool requireRightMouse = true;

    [Header("Seguimiento")]
    public float followSharpness = 8.0f;  // mas alto = sigue mas pegado
    public float zoomStep = 0.08f;        // fraccion de la distancia por click de rueda

    [Header("Diagnostico")]
    [Tooltip("Desactiva las demas camaras de la escena (p. ej. la que trae el FBX) para que se vea esta.")]
    public bool disableOtherCameras = true;
    [Tooltip("Muestra en pantalla lo que lee del raton (para comprobar que llega la entrada).")]
    public bool showInputDebug = false;

    private MyVector3 pivot;
    private bool initialized = false;
    private DocOckModelSetup setup;

    void LateUpdate()
    {
        if (target == null)
        {
            // Sin target asignado: buscamos al Dr. Octopus en la escena
            DocOckModelSetup doc = FindFirstObjectByType<DocOckModelSetup>();
            if (doc == null) return;
            target = doc.transform;
        }
        float dt = Time.deltaTime;

        if (!initialized) Init();

        // ---------- Orbitar (manual) ----------
        if (!requireRightMouse || PlayerInput.RightMouse())
        {
            MyVector2 d = PlayerInput.MouseDelta();
            yaw += d.x * sensitivity;
            pitch = MyMath.Clamp(pitch - d.y * sensitivity, minPitch, maxPitch);
        }

        // ---------- Zoom (proporcional: igual de comodo cerca que lejos) ----------
        float scroll = PlayerInput.Scroll();
        if (scroll != 0.0f)
            distance = MyMath.Clamp(distance * (1.0f - scroll * zoomStep), minDistance, maxDistance);

        // ---------- Seguir al personaje (independiente de los FPS) ----------
        MyVector3 wanted = target.Pos() + MyVector3.Up * height;
        float k = 1.0f - (float)System.Math.Exp(-followSharpness * dt);
        pivot = pivot + (wanted - pivot) * k;

        MyQuaternion rot = MyQuaternion.NormalizeSafe(
            MyQuaternion.AngleAxis(yaw * MyMath.Deg2Rad, MyVector3.Up) *
            MyQuaternion.AngleAxis(pitch * MyMath.Deg2Rad, MyVector3.Right));

        transform.SetPos(pivot - rot * (MyVector3.Forward * distance));
        transform.SetRot(rot);
    }

    void Init()
    {
        setup = target.GetComponent<DocOckModelSetup>();

        if (disableOtherCameras)
        {
            Camera mine = GetComponent<Camera>();
            foreach (Camera c in FindObjectsByType<Camera>(FindObjectsSortMode.None))
            {
                if (c == mine || !c.enabled) continue;
                c.enabled = false;
                Debug.Log("DocOckCamera: desactivada la camara '" + c.name + "' para que se vea esta.");
            }
            if (mine == null)
                Debug.LogWarning("DocOckCamera: este GameObject no tiene Camera. Ponlo en la Main Camera.");
        }

        if (autoFit)
        {
            float h = CharacterHeight();
            if (h > 0.01f)
            {
                distance = h * distanceFactor;
                height = h * heightFactor;
                minDistance = h * 1.0f;
                maxDistance = h * 8.0f;
            }
        }

        yaw = BodyYaw();                                  // empezar justo detras (solo al inicio)
        pivot = target.Pos() + MyVector3.Up * height;
        initialized = true;
    }

    void OnGUI()
    {
        if (!showInputDebug) return;
        MyVector2 d = PlayerInput.MouseDelta();
        GUI.Label(new Rect(10, 80, 700, 22), "Camara -> clic derecho: " + PlayerInput.RightMouse() +
                  "   delta raton: " + d + "   rueda: " + PlayerInput.Scroll().ToString("F2") +
                  "   distancia: " + distance.ToString("F1") + "   yaw: " + yaw.ToString("F0") + "   pitch: " + pitch.ToString("F0"));
    }

    // Altura del personaje: del punto mas bajo al mas alto de todas sus mallas.
    float CharacterHeight()
    {
        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
        foreach (Renderer r in target.GetComponentsInChildren<Renderer>())
        {
            Bounds b = r.bounds;
            minY = MyMath.Min(minY, b.min.y);
            maxY = MyMath.Max(maxY, b.max.y);
        }
        return maxY > minY ? maxY - minY : 0.0f;
    }

    // Hacia donde mira el cuerpo (grados alrededor de Y). La camara se pone en ese yaw,
    // es decir, mirando en la misma direccion que el personaje = detras de el.
    float BodyYaw()
    {
        Transform frame = (setup != null && setup.BodyFrame != null) ? setup.BodyFrame : target;
        MyVector3 f = frame.forward.ToMy();
        return MyMath.Atan2(f.x, f.z) * MyMath.Rad2Deg;
    }

    static float DeltaAngle(float from, float to)
    {
        float d = to - from;
        while (d > 180.0f) d -= 360.0f;
        while (d < -180.0f) d += 360.0f;
        return d;
    }
}