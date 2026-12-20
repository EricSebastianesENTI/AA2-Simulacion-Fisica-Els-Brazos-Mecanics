using UnityEngine;

// Visual d'un tentacle: un cilindre per segment i una esfera per articulacio.
// No fa cap calcul: rep les posicions i rotacions que dona TentacleChain.ComputeFK.
public class TentacleVisual
{
    private readonly Transform[] segments;
    private readonly Transform[] joints;
    private readonly float baseThickness;
    private readonly float tipThickness;

    // "name": nom del GameObject contenidor que es crea a l'arrel de l'escena.
    // (a l'arrel i amb escala 1, perque l'escala d'un pare no deformi els cilindres)
    public TentacleVisual(string name, int segmentCount,
                          float baseThickness, float tipThickness,
                          Color segmentColor, Color jointColor)
    {
        this.baseThickness = baseThickness;
        this.tipThickness = tipThickness;

        // URP (plantilla per defecte de Unity 6); si el projecte es Built-in, fa servir Standard.
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        Material segMat = new Material(shader);
        segMat.color = segmentColor;
        Material jointMat = new Material(shader);
        jointMat.color = jointColor;

        Transform container = new GameObject(name).transform;

        segments = new Transform[segmentCount];
        joints = new Transform[segmentCount + 1];

        for (int i = 0; i < segmentCount; i++)
            segments[i] = CreatePart(PrimitiveType.Cylinder, "Segment_" + i, segMat, container);

        for (int i = 0; i <= segmentCount; i++)
            joints[i] = CreatePart(PrimitiveType.Sphere, i == segmentCount ? "Tip" : "Joint_" + i, jointMat, container);
    }

    static Transform CreatePart(PrimitiveType type, string name, Material mat, Transform parent)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.Destroy(go.GetComponent<Collider>());
        go.GetComponent<Renderer>().material = mat;
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    float ThicknessAt(int i)
    {
        int n = segments.Length;
        float t = n > 1 ? (float)i / (n - 1) : 0.0f;
        return MyMath.Lerp(baseThickness, tipThickness, t);
    }

    // La longitud de cada segment es llegeix de la cadena (inclou el factor telescopic).
    public void Update(MyVector3[] positions, MyQuaternion[] rotations, TentacleChain chain)
    {
        for (int i = 0; i < segments.Length; i++)
        {
            // El cilindre de Unity fa 2 unitats en Y i esta centrat:
            // el posem al punt mig, orientat amb R_i (que porta +Y sobre el segment).
            float w = ThicknessAt(i);
            segments[i].SetPos((positions[i] + positions[i + 1]) * 0.5f);
            segments[i].SetRot(rotations[i]);
            segments[i].localScale = new Vector3(w, chain.SegmentLength(i) * 0.5f, w);
        }

        for (int i = 0; i < joints.Length; i++)
        {
            float w = (i == segments.Length) ? tipThickness * 1.6f : ThicknessAt(i) * 1.3f;
            joints[i].SetPos(positions[i]);
            joints[i].localScale = new Vector3(w, w, w);
        }
    }
}