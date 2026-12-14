using UnityEngine;

// Prova de la FK 3D: posa aquest script en un GameObject buit.
//  - La base del tentacle es la posicio/rotacio d'aquest GameObject
//    (gira'l a l'escena i el tentacle el segueix).
//  - "animate" = ona sinusoidal tipus tentacle; si el desactives pots
//    moure els angles a ma des de l'Inspector (anglesDeg, en GRAUS).
//  - Clic dret sobre el component -> "Comprova jacobia" per validar el gradient analitic.
public class TentacleFKTest : MonoBehaviour
{
    [Header("Cadena")]
    public int segmentCount = 6;
    public float segmentLength = 0.6f;

    [Header("Visual")]
    public float baseThickness = 0.25f;
    public float tipThickness = 0.08f;
    public Color segmentColor = new Color(0.35f, 0.38f, 0.42f);
    public Color jointColor = new Color(0.85f, 0.65f, 0.15f);
    public bool drawAxes = true;

    [Header("Animacio de prova")]
    public bool animate = true;
    public float amplitudeDeg = 25.0f;
    public float speed = 2.0f;
    public float phaseOffset = 0.7f;   // desfasament entre articulacions -> efecte d'ona

    [Header("Angles manuals (graus): [X0, Z0, X1, Z1, ...]")]
    public float[] anglesDeg;

    private TentacleChain chain;
    private float[] theta;
    private MyVector3[] positions;
    private MyQuaternion[] rotations;
    private MyVector3[] axes;

    private Transform[] segmentVisuals;
    private Transform[] jointVisuals;
    private float time = 0.0f;

    void Start()
    {
        chain = new TentacleChain(segmentCount, segmentLength);
        theta = chain.CreateParameters();
        positions = new MyVector3[segmentCount + 1];
        rotations = new MyQuaternion[segmentCount];
        axes = new MyVector3[chain.ParameterCount];

        if (anglesDeg == null || anglesDeg.Length != chain.ParameterCount)
            anglesDeg = new float[chain.ParameterCount];

        CreateVisuals();
    }

    void Update()
    {
        time += Time.deltaTime;

        // La base segueix aquest GameObject
        chain.basePosition = transform.Pos();
        chain.baseRotation = transform.Rot();

        if (animate)
        {
            float amp = amplitudeDeg * MyMath.Deg2Rad;
            for (int i = 0; i < segmentCount; i++)
            {
                float phase = time * speed - i * phaseOffset;
                theta[2 * i] = amp * MyMath.Sin(phase);              // flexio en X
                theta[2 * i + 1] = 0.5f * amp * MyMath.Cos(phase * 0.7f); // flexio en Z
                anglesDeg[2 * i] = theta[2 * i] * MyMath.Rad2Deg;
                anglesDeg[2 * i + 1] = theta[2 * i + 1] * MyMath.Rad2Deg;
            }
        }
        else
        {
            for (int k = 0; k < theta.Length; k++) theta[k] = anglesDeg[k] * MyMath.Deg2Rad;
        }

        chain.ComputeFK(theta, positions, rotations, axes);
        UpdateVisuals();
    }

    // ---------------- Visuals ----------------

    void CreateVisuals()
    {
        segmentVisuals = new Transform[segmentCount];
        jointVisuals = new Transform[segmentCount + 1];

        // URP (plantilla per defecte de Unity 6); si el projecte es Built-in, fa servir Standard.
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        Material segMat = new Material(shader);
        segMat.color = segmentColor;
        Material jointMat = new Material(segMat);
        jointMat.color = jointColor;

        for (int i = 0; i < segmentCount; i++)
        {
            GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            seg.name = "Segment_" + i;
            Destroy(seg.GetComponent<Collider>());
            seg.GetComponent<Renderer>().material = segMat;
            seg.transform.SetParent(transform, true);
            segmentVisuals[i] = seg.transform;
        }

        for (int i = 0; i <= segmentCount; i++)
        {
            GameObject j = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            j.name = (i == segmentCount) ? "Tip" : "Joint_" + i;
            Destroy(j.GetComponent<Collider>());
            j.GetComponent<Renderer>().material = jointMat;
            j.transform.SetParent(transform, true);
            jointVisuals[i] = j.transform;
        }
    }

    float ThicknessAt(int i)
    {
        float t = segmentCount > 1 ? (float)i / (segmentCount - 1) : 0.0f;
        return MyMath.Lerp(baseThickness, tipThickness, t);
    }

    void UpdateVisuals()
    {
        for (int i = 0; i < segmentCount; i++)
        {
            // El cilindre de Unity mesura 2 unitats en Y i esta centrat:
            // el posem al punt mig, orientat amb R_i (que porta +Y sobre el segment).
            MyVector3 mid = (positions[i] + positions[i + 1]) * 0.5f;
            float w = ThicknessAt(i);

            segmentVisuals[i].SetPos(mid);
            segmentVisuals[i].SetRot(rotations[i]);
            segmentVisuals[i].localScale = new Vector3(w, chain.lengths[i] * 0.5f, w);
        }

        for (int i = 0; i <= segmentCount; i++)
        {
            float w = (i == segmentCount) ? tipThickness * 1.6f : ThicknessAt(i) * 1.3f;
            jointVisuals[i].SetPos(positions[i]);
            jointVisuals[i].localScale = new Vector3(w, w, w);
        }
    }

    // Eixos de cada articulacio (vermell = X, blau = Z), visibles a la vista Scene.
    void OnDrawGizmos()
    {
        if (!drawAxes || axes == null || positions == null) return;
        for (int i = 0; i < segmentCount; i++)
        {
            Vector3 p = positions[i].ToUnity();
            Gizmos.color = Color.red;
            Gizmos.DrawLine(p, p + axes[2 * i].ToUnity() * 0.3f);
            Gizmos.color = Color.blue;
            Gizmos.DrawLine(p, p + axes[2 * i + 1].ToUnity() * 0.3f);
        }
    }

    // ---------------- Validacio ----------------

    [ContextMenu("Comprova jacobia")]
    void CheckJacobian()
    {
        if (chain == null) { Debug.LogWarning("Prem Play primer."); return; }

        MyVector3[] J = new MyVector3[chain.ParameterCount];
        chain.EndEffectorJacobian(theta, J);

        float h = 1e-3f;
        float maxErr = 0.0f;
        for (int k = 0; k < theta.Length; k++)
        {
            float[] plus = (float[])theta.Clone();
            float[] minus = (float[])theta.Clone();
            plus[k] += h;
            minus[k] -= h;
            MyVector3 numeric = (chain.EndEffector(plus) - chain.EndEffector(minus)) / (2.0f * h);
            maxErr = MyMath.Max(maxErr, (numeric - J[k]).Magnitude());
        }
        Debug.Log("Jacobia analitic vs numeric -> error maxim: " + maxErr);
    }
}