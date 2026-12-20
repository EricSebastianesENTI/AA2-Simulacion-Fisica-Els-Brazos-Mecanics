using UnityEngine;

[DefaultExecutionOrder(300)]   // despues de que todo se haya movido
public class DocOckCamera : MonoBehaviour
{
    public Transform target;                    // vacio = se busca el DocOckModelSetup

    [Header("Distancia (en alturas del personaje)")]
    public float distanceInHeights = 2.6f;
    public float pivotHeightInHeights = 0.9f;

    [Header("Rotacion (clic derecho + raton)")]
    public float startPitchDegrees = 18.0f;     // positivo = mira hacia abajo
    public float minPitchDegrees = -5.0f;
    public float maxPitchDegrees = 75.0f;
    public float mouseSensitivity = 0.2f;       // grados por pixel

    [Header("Seguimiento y zoom")]
    public float followSharpness = 8.0f;        // mas alto = sigue mas pegado
    public float zoomStepFraction = 0.08f;      // fraccion de la distancia por click de rueda

    private bool initialized = false;
    private float yawDegrees;
    private float pitchDegrees;
    private float distance;
    private float minDistance;
    private float maxDistance;
    private float pivotHeight;
    private MyVector3 pivot;

    void LateUpdate()
    {
        if (target == null)
        {
            DocOckModelSetup docOck = FindFirstObjectByType<DocOckModelSetup>();
            if (docOck == null) return;
            target = docOck.transform;
        }
        if (!initialized) Initialize();

        float deltaTime = Time.deltaTime;

        if (PlayerInput.IsRightMouseHeld())
        {
            MyVector2 mouseDelta = PlayerInput.GetMouseDelta();
            yawDegrees += mouseDelta.x * mouseSensitivity;
            pitchDegrees = MyMath.Clamp(pitchDegrees - mouseDelta.y * mouseSensitivity, minPitchDegrees, maxPitchDegrees);
        }

        float scrollClicks = PlayerInput.GetScrollClicks();
        if (scrollClicks != 0.0f)
        {
            distance = MyMath.Clamp(distance * (1.0f - scrollClicks * zoomStepFraction), minDistance, maxDistance);
        }

        // Seguir al personaje con suavizado exponencial (igual a cualquier FPS)
        MyVector3 wantedPivot = target.Pos() + MyVector3.Up * pivotHeight;
        float followAmount = 1.0f - (float)System.Math.Exp(-followSharpness * deltaTime);
        pivot = pivot + (wantedPivot - pivot) * followAmount;

        MyQuaternion rotation = MyQuaternion.NormalizeSafe(
            MyQuaternion.AngleAxis(yawDegrees * MyMath.Deg2Rad, MyVector3.Up) *
            MyQuaternion.AngleAxis(pitchDegrees * MyMath.Deg2Rad, MyVector3.Right));

        transform.SetPos(pivot - rotation * (MyVector3.Forward * distance));
        transform.SetRot(rotation);
    }

    // Distancias proporcionales a la altura del personaje y camara justo detras de el
    void Initialize()
    {
        float characterHeight = MeasureCharacterHeight();
        if (characterHeight < 0.01f) characterHeight = 2.0f;

        distance = characterHeight * distanceInHeights;
        pivotHeight = characterHeight * pivotHeightInHeights;
        minDistance = characterHeight;
        maxDistance = characterHeight * 8.0f;

        yawDegrees = BodyYawDegrees();
        pitchDegrees = startPitchDegrees;
        pivot = target.Pos() + MyVector3.Up * pivotHeight;
        initialized = true;
    }

    // Del punto mas bajo al mas alto de todas las mallas del personaje
    float MeasureCharacterHeight()
    {
        float lowest = float.PositiveInfinity;
        float highest = float.NegativeInfinity;
        foreach (Renderer meshRenderer in target.GetComponentsInChildren<Renderer>())
        {
            Bounds bounds = meshRenderer.bounds;
            lowest = MyMath.Min(lowest, bounds.min.y);
            highest = MyMath.Max(highest, bounds.max.y);
        }
        if (highest > lowest)
        {
            return highest - lowest;
        }
        else
        {
            return 0.0f;
        }
    }

    // Hacia donde mira el cuerpo. Con ese yaw la camara queda detras del personaje.
    float BodyYawDegrees()
    {
        DocOckModelSetup setup = target.GetComponent<DocOckModelSetup>();
        Transform bodyFrame = (setup != null && setup.BodyFrame != null) ? setup.BodyFrame : target;
        MyVector3 forward = bodyFrame.forward.ToMy();
        return MyMath.Atan2(forward.x, forward.z) * MyMath.Rad2Deg;
    }
}