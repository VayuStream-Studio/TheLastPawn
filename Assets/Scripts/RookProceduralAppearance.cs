using UnityEngine;

/// <summary>
/// Runtime-only silhouette enhancement for the low-poly Rook: dark crown,
/// blade-like crown spurs, shoulder plates, and a restrained red core.
/// The source mesh and existing eye/tendril objects are left untouched.
/// </summary>
[DisallowMultipleComponent]
public class RookProceduralAppearance : MonoBehaviour
{
    public bool buildOnStart = true;
    public Color armourColor = new Color(0.012f, 0.018f, 0.027f, 1f);
    public Color accentColor = new Color(0.58f, 0.018f, 0.03f, 1f);

    private GameObject generatedRoot;
    private Material armourMaterial;
    private Material accentMaterial;

    private void Start()
    {
        if (buildOnStart)
            BuildAppearance();
    }

    [ContextMenu("Rebuild Procedural Rook Armour")]
    public void BuildAppearance()
    {
        ClearGeneratedObjects();
        if (armourMaterial != null)
            Destroy(armourMaterial);
        if (accentMaterial != null)
            Destroy(accentMaterial);

        Bounds bounds = CalculateLocalBounds();
        float width = Mathf.Max(0.5f, Mathf.Max(bounds.size.x, bounds.size.z));
        float height = Mathf.Max(0.8f, bounds.size.y);
        float depth = Mathf.Max(0.35f, bounds.size.z);

        generatedRoot = new GameObject("__LastPawn_Rook_Armour");
        generatedRoot.transform.SetParent(transform, false);
        generatedRoot.transform.localPosition = Vector3.zero;
        generatedRoot.transform.localRotation = Quaternion.identity;
        generatedRoot.transform.localScale = Vector3.one;

        armourMaterial = CreateMaterial(armourColor, 0.04f);
        accentMaterial = CreateMaterial(accentColor, 3.2f);

        float top = bounds.max.y - height * 0.055f;
        float bottom = bounds.min.y;
        float front = bounds.max.z + depth * 0.025f;

        CreateTorus("Crown Reinforcement Ring", width * 0.31f,
            width * 0.045f, 32, 8, new Vector3(0f, top, 0f), armourMaterial);

        // Four tall tapered spikes make the silhouette read more aggressively.
        float spikeOffset = width * 0.24f;
        float spikeHeight = height * 0.19f;
        CreateSpike("Crown Spike Front Left",
            new Vector3(-spikeOffset, top, depth * 0.12f), width * 0.075f, spikeHeight);
        CreateSpike("Crown Spike Front Right",
            new Vector3(spikeOffset, top, depth * 0.12f), width * 0.075f, spikeHeight);
        CreateSpike("Crown Spike Rear Left",
            new Vector3(-spikeOffset, top, -depth * 0.16f), width * 0.065f, spikeHeight * 0.84f);
        CreateSpike("Crown Spike Rear Right",
            new Vector3(spikeOffset, top, -depth * 0.16f), width * 0.065f, spikeHeight * 0.84f);

        // Outward-slanting side plates add a serrated shoulder/upper-body profile.
        CreatePrimitivePart("Left Serrated Armour", PrimitiveType.Cube,
            new Vector3(-width * 0.43f, bottom + height * 0.70f, 0f),
            new Vector3(width * 0.16f, height * 0.34f, depth * 0.22f),
            new Vector3(0f, 0f, 18f), armourMaterial);
        CreatePrimitivePart("Right Serrated Armour", PrimitiveType.Cube,
            new Vector3(width * 0.43f, bottom + height * 0.70f, 0f),
            new Vector3(width * 0.16f, height * 0.34f, depth * 0.22f),
            new Vector3(0f, 0f, -18f), armourMaterial);

        // A small red core sits below the eyes rather than replacing them.
        CreatePrimitivePart("Crimson Core", PrimitiveType.Sphere,
            new Vector3(0f, bottom + height * 0.48f, front),
            new Vector3(width * 0.13f, height * 0.105f, depth * 0.045f),
            Vector3.zero, accentMaterial);

        // Narrow front ribs add a layered, armoured face.
        CreatePrimitivePart("Left Front Rib", PrimitiveType.Cube,
            new Vector3(-width * 0.19f, bottom + height * 0.46f, front * 0.985f),
            new Vector3(width * 0.035f, height * 0.27f, depth * 0.028f),
            new Vector3(0f, 0f, -10f), armourMaterial);
        CreatePrimitivePart("Right Front Rib", PrimitiveType.Cube,
            new Vector3(width * 0.19f, bottom + height * 0.46f, front * 0.985f),
            new Vector3(width * 0.035f, height * 0.27f, depth * 0.028f),
            new Vector3(0f, 0f, 10f), armourMaterial);
    }

    private Bounds CalculateLocalBounds()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        Transform eyeAssembly = FindNamedChild(transform, "Rook Eye Assembly");
        Transform swordRoot = FindNamedChild(transform, "ModelSword005");
        bool found = false;
        Bounds localBounds = new Bounds(Vector3.zero, Vector3.one);

        for (int r = 0; r < renderers.Length; r++)
        {
            if (renderers[r] == null)
                continue;
            Transform rendererTransform = renderers[r].transform;
            if (generatedRoot != null &&
                (rendererTransform == generatedRoot.transform ||
                 rendererTransform.IsChildOf(generatedRoot.transform)))
                continue;

            // The weapon and separate eye assembly are attachments, not part of
            // the Rook body bounds; including them would stretch the armour scale.
            if ((eyeAssembly != null &&
                 (rendererTransform == eyeAssembly || rendererTransform.IsChildOf(eyeAssembly))) ||
                (swordRoot != null &&
                 (rendererTransform == swordRoot || rendererTransform.IsChildOf(swordRoot))) ||
                rendererTransform.name.StartsWith("ModelSword", System.StringComparison.OrdinalIgnoreCase) ||
                rendererTransform.name.StartsWith("XTendril_", System.StringComparison.OrdinalIgnoreCase) ||
                rendererTransform.name == "Weapon Motion Trail")
                continue;

            Bounds world = renderers[r].bounds;
            Vector3 min = world.min;
            Vector3 max = world.max;

            for (int x = 0; x < 2; x++)
            for (int y = 0; y < 2; y++)
            for (int z = 0; z < 2; z++)
            {
                Vector3 corner = new Vector3(
                    x == 0 ? min.x : max.x,
                    y == 0 ? min.y : max.y,
                    z == 0 ? min.z : max.z);
                Vector3 local = transform.InverseTransformPoint(corner);

                if (!found)
                {
                    localBounds = new Bounds(local, Vector3.zero);
                    found = true;
                }
                else
                {
                    localBounds.Encapsulate(local);
                }
            }
        }

        if (!found)
            return new Bounds(Vector3.zero, new Vector3(1f, 2f, 1f));

        return localBounds;
    }

    private static Transform FindNamedChild(Transform root, string objectName)
    {
        if (root == null)
            return null;

        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (string.Equals(children[i].name, objectName,
                System.StringComparison.OrdinalIgnoreCase))
                return children[i];
        }

        return null;
    }

    private void CreatePrimitivePart(string name, PrimitiveType type,
        Vector3 position, Vector3 scale, Vector3 rotation, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = name;
        part.transform.SetParent(generatedRoot.transform, false);
        part.transform.localPosition = position;
        part.transform.localEulerAngles = rotation;
        part.transform.localScale = scale;

        Collider collider = part.GetComponent<Collider>();
        if (collider != null)
        {
            collider.enabled = false;
            Destroy(collider);
        }

        Renderer renderer = part.GetComponent<Renderer>();
        if (renderer != null && material != null)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
        }
    }

    private void CreateSpike(string name, Vector3 basePosition, float radius, float height)
    {
        GameObject spike = new GameObject(name);
        spike.transform.SetParent(generatedRoot.transform, false);
        spike.transform.localPosition = basePosition;

        Mesh mesh = BuildPyramid(radius, height, 5);
        MeshFilter filter = spike.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        MeshRenderer renderer = spike.AddComponent<MeshRenderer>();
        if (armourMaterial != null)
            renderer.sharedMaterial = armourMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
    }

    private void CreateTorus(string name, float majorRadius, float tubeRadius,
        int segments, int sides, Vector3 position, Material material)
    {
        GameObject torus = new GameObject(name);
        torus.transform.SetParent(generatedRoot.transform, false);
        torus.transform.localPosition = position;

        MeshFilter filter = torus.AddComponent<MeshFilter>();
        filter.sharedMesh = BuildTorus(majorRadius, tubeRadius, segments, sides);
        MeshRenderer renderer = torus.AddComponent<MeshRenderer>();
        if (material != null)
            renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
    }

    private static Mesh BuildPyramid(float radius, float height, int sides)
    {
        Mesh mesh = new Mesh();
        mesh.name = "LastPawnGenerated_CrownSpike";
        Vector3[] vertices = new Vector3[sides + 1];
        int[] triangles = new int[sides * 3];

        for (int i = 0; i < sides; i++)
        {
            float angle = (Mathf.PI * 2f * i) / sides;
            vertices[i] = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
        }
        vertices[sides] = new Vector3(0f, height, 0f);

        int index = 0;
        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides;
            triangles[index++] = i;
            triangles[index++] = sides;
            triangles[index++] = next;
        }

        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildTorus(float majorRadius, float tubeRadius, int segments, int sides)
    {
        Mesh mesh = new Mesh();
        mesh.name = "LastPawnGenerated_CrownRing";
        Vector3[] vertices = new Vector3[(segments + 1) * (sides + 1)];
        Vector2[] uvs = new Vector2[vertices.Length];
        int[] triangles = new int[segments * sides * 6];

        int v = 0;
        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments * Mathf.PI * 2f;
            Vector3 center = new Vector3(Mathf.Cos(u) * majorRadius, 0f, Mathf.Sin(u) * majorRadius);

            for (int j = 0; j <= sides; j++)
            {
                float t = (float)j / sides * Mathf.PI * 2f;
                Vector3 normal = new Vector3(
                    Mathf.Cos(u) * Mathf.Cos(t),
                    Mathf.Sin(t),
                    Mathf.Sin(u) * Mathf.Cos(t));
                vertices[v] = center + normal * tubeRadius;
                uvs[v] = new Vector2((float)i / segments, (float)j / sides);
                v++;
            }
        }

        int tri = 0;
        for (int i = 0; i < segments; i++)
        for (int j = 0; j < sides; j++)
        {
            int current = i * (sides + 1) + j;
            int next = current + sides + 1;
            triangles[tri++] = current;
            triangles[tri++] = next;
            triangles[tri++] = current + 1;
            triangles[tri++] = current + 1;
            triangles[tri++] = next;
            triangles[tri++] = next + 1;
        }

        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Material CreateMaterial(Color color, float emission)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) return null;

        Material material = new Material(shader);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0.78f);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.82f);
        if (material.HasProperty("_EmissionColor"))
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * emission);
        }
        return material;
    }

    private void ClearGeneratedObjects()
    {
        if (generatedRoot == null)
            return;

        MeshFilter[] meshFilters = generatedRoot.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < meshFilters.Length; i++)
        {
            Mesh mesh = meshFilters[i].sharedMesh;
            if (mesh != null && mesh.name.StartsWith("LastPawnGenerated_",
                System.StringComparison.Ordinal))
                Destroy(mesh);
        }

        Destroy(generatedRoot);
        generatedRoot = null;
    }

    private void OnDestroy()
    {
        ClearGeneratedObjects();
        if (armourMaterial != null)
            Destroy(armourMaterial);
        if (accentMaterial != null)
            Destroy(accentMaterial);
    }
}
