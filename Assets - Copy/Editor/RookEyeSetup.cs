#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Creates inset-looking emissive eyes on the +Z/front face of the selected rook.
/// The boss controller turns its local +Z forward direction toward the player.
/// </summary>
public static class RookEyeSetup
{
    private const string EyeMaterialPath = "Assets/Materials/Mat_RookEyes.mat";
    private const string SocketMaterialPath = "Assets/Materials/Mat_RookEyeSocket.mat";
    private const string ProfilePath = "Assets/Materials/RookBossGlowProfile.asset";
    private const string AssemblyName = "Rook Eye Assembly";

    [MenuItem("TheLastPawn/Repair Rook Eyes (Inset + Glow)")]
    private static void SetupSelectedRook()
    {
        GameObject root = Selection.activeGameObject;
        if (root == null)
        {
            EditorUtility.DisplayDialog("Rook eyes", "Select the Black Rook instance in the Hierarchy first.", "OK");
            return;
        }

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            EditorUtility.DisplayDialog("Rook eyes", "No Renderer was found under the selected object.", "OK");
            return;
        }

        Material eyeMaterial = AssetDatabase.LoadAssetAtPath<Material>(EyeMaterialPath);
        if (eyeMaterial == null)
        {
            EditorUtility.DisplayDialog("Rook eyes", "Missing material: " + EyeMaterialPath, "OK");
            return;
        }

        Material socketMaterial = GetOrCreateSocketMaterial();
        Undo.RegisterFullObjectHierarchyUndo(root, "Repair Rook Eyes");

        Transform oldAssembly = root.transform.Find(AssemblyName);
        if (oldAssembly != null) Undo.DestroyObjectImmediate(oldAssembly.gameObject);

        // Clean up objects made by the earlier rough setup so its large spheres/light icon do not remain.
        string[] legacyNames = { "Rook Eye L", "Rook Eye R", "Rook Eye Glow Light" };
        foreach (string legacyName in legacyNames)
        {
            Transform legacy = root.transform.Find(legacyName);
            if (legacy != null) Undo.DestroyObjectImmediate(legacy.gameObject);
        }

        Bounds bounds = GetLocalBounds(root.transform, renderers);
        float width = Mathf.Max(bounds.size.x, bounds.size.z);
        float height = Mathf.Max(bounds.size.y, 0.1f);

        // The rook controller uses Quaternion.LookRotation, so local +Z is its forward face.
        float eyeY = bounds.min.y + height * 0.835f;
        float eyeX = width * 0.155f;
        float frontZ = bounds.max.z - width * 0.018f;

        GameObject assemblyObject = new GameObject(AssemblyName);
        Undo.RegisterCreatedObjectUndo(assemblyObject, "Create Rook Eye Assembly");
        assemblyObject.transform.SetParent(root.transform, false);
        assemblyObject.transform.localPosition = Vector3.zero;
        assemblyObject.transform.localRotation = Quaternion.identity;
        assemblyObject.transform.localScale = Vector3.one;

        float socketWidth = width * 0.205f;
        float socketHeight = height * 0.078f;
        float socketDepth = width * 0.045f;
        float lensWidth = width * 0.135f;
        float lensHeight = height * 0.050f;
        float lensDepth = width * 0.028f;

        CreateEyePart(assemblyObject.transform, "Left Eye Socket", new Vector3(-eyeX, eyeY, frontZ - width * 0.012f),
            new Vector3(socketWidth, socketHeight, socketDepth), socketMaterial);
        CreateEyePart(assemblyObject.transform, "Right Eye Socket", new Vector3(eyeX, eyeY, frontZ - width * 0.012f),
            new Vector3(socketWidth, socketHeight, socketDepth), socketMaterial);
        Transform leftEye = CreateEyePart(assemblyObject.transform, "Left Emissive Eye", new Vector3(-eyeX, eyeY, frontZ + width * 0.012f),
            new Vector3(lensWidth, lensHeight, lensDepth), eyeMaterial);
        Transform rightEye = CreateEyePart(assemblyObject.transform, "Right Emissive Eye", new Vector3(eyeX, eyeY, frontZ + width * 0.012f),
            new Vector3(lensWidth, lensHeight, lensDepth), eyeMaterial);

        Material pupilMaterial = GetOrCreatePupilMaterial();
        Transform leftPupil = CreatePupil(leftEye, "Left Moving Pupil", pupilMaterial);
        Transform rightPupil = CreatePupil(rightEye, "Right Moving Pupil", pupilMaterial);
        RookEyeGazeAndStare gaze = assemblyObject.AddComponent<RookEyeGazeAndStare>();
        gaze.leftPupil = leftPupil;
        gaze.rightPupil = rightPupil;

        SetupBloomAndCameraPostProcessing();
        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = assemblyObject;
        SceneView.lastActiveSceneView?.FrameSelected();

        EditorUtility.DisplayDialog("Rook eyes repaired",
            "Rebuilt the eyes as flattened red lenses with dark sockets on the rook's local +Z/front face. " +
            "The old large Point Light was not recreated. Select the Rook Eye Assembly to inspect the result. " +
            "This edits the selected scene instance; apply prefab overrides if you want to save it to the prefab.", "OK");
    }

    [MenuItem("TheLastPawn/Select Rook Eye Assembly")]
    private static void SelectEyeAssembly()
    {
        GameObject root = Selection.activeGameObject;
        if (root == null) return;
        Transform assembly = root.transform.Find(AssemblyName);
        if (assembly == null)
        {
            // Also allow selecting an eye child and finding its assembly.
            assembly = root.transform;
            while (assembly != null && assembly.name != AssemblyName) assembly = assembly.parent;
        }
        if (assembly != null)
        {
            Selection.activeGameObject = assembly.gameObject;
            SceneView.lastActiveSceneView?.FrameSelected();
        }
        else EditorUtility.DisplayDialog("Rook eyes", "No Rook Eye Assembly found. Select the rook and run Repair Rook Eyes first.", "OK");
    }

    private static Bounds GetLocalBounds(Transform root, Renderer[] renderers)
    {
        bool initialized = false;
        Bounds result = new Bounds(Vector3.zero, Vector3.one);
        foreach (Renderer renderer in renderers)
        {
            Bounds world = renderer.bounds;
            Vector3 min = world.min;
            Vector3 max = world.max;
            for (int x = 0; x < 2; x++)
            for (int y = 0; y < 2; y++)
            for (int z = 0; z < 2; z++)
            {
                Vector3 corner = new Vector3(x == 0 ? min.x : max.x, y == 0 ? min.y : max.y, z == 0 ? min.z : max.z);
                Vector3 local = root.InverseTransformPoint(corner);
                if (!initialized) { result = new Bounds(local, Vector3.zero); initialized = true; }
                else result.Encapsulate(local);
            }
        }
        return result;
    }

    private static Material GetOrCreateSocketMaterial()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(SocketMaterialPath);
        if (material != null) return material;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        material = new Material(shader);
        material.name = "Mat_RookEyeSocket";
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", new Color(0.008f, 0.004f, 0.006f, 1f));
        if (material.HasProperty("_Color")) material.SetColor("_Color", new Color(0.008f, 0.004f, 0.006f, 1f));
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0.65f);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.72f);
        AssetDatabase.CreateAsset(material, SocketMaterialPath);
        AssetDatabase.SaveAssets();
        return material;
    }

    private static Material GetOrCreatePupilMaterial()
    {
        const string path = "Assets/Materials/Mat_RookEyePupil.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        material = new Material(shader);
        material.name = "Mat_RookEyePupil";
        Color nearBlackRed = new Color(0.012f, 0.001f, 0.002f, 1f);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", nearBlackRed);
        if (material.HasProperty("_Color")) material.SetColor("_Color", nearBlackRed);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0.25f);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.9f);
        AssetDatabase.CreateAsset(material, path);
        AssetDatabase.SaveAssets();
        return material;
    }

    private static Transform CreatePupil(Transform eye, string name, Material material)
    {
        GameObject pupil = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Undo.RegisterCreatedObjectUndo(pupil, "Create " + name);
        pupil.name = name;
        pupil.transform.SetParent(eye, false);
        pupil.transform.localPosition = new Vector3(0f, 0f, 0.47f);
        pupil.transform.localRotation = Quaternion.identity;
        pupil.transform.localScale = new Vector3(0.42f, 0.56f, 0.18f);
        Collider collider = pupil.GetComponent<Collider>();
        if (collider != null) Undo.DestroyObjectImmediate(collider);
        Renderer renderer = pupil.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return pupil.transform;
    }

    private static Transform CreateEyePart(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
    {
        GameObject eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Undo.RegisterCreatedObjectUndo(eye, "Create " + name);
        eye.name = name;
        eye.transform.SetParent(parent, false);
        eye.transform.localPosition = position;
        eye.transform.localRotation = Quaternion.identity;
        eye.transform.localScale = scale;
        Collider collider = eye.GetComponent<Collider>();
        if (collider != null) Undo.DestroyObjectImmediate(collider);
        Renderer renderer = eye.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return eye.transform;
    }

    private static void SetupBloomAndCameraPostProcessing()
    {
        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, ProfilePath);
        }
        if (!profile.TryGet(out Bloom bloom)) bloom = profile.Add<Bloom>(true);
        bloom.active = true;
        bloom.threshold.overrideState = true;
        bloom.threshold.value = 0.85f;
        bloom.intensity.overrideState = true;
        bloom.intensity.value = 1.15f;
        bloom.scatter.overrideState = true;
        bloom.scatter.value = 0.55f;

        // Only reuse the volume created by this tool; do not overwrite the scene's existing volume.
        GameObject existingVolumeObject = GameObject.Find("Rook Eyes - Global Bloom");
        Volume volume = existingVolumeObject != null ? existingVolumeObject.GetComponent<Volume>() : null;
        if (volume == null)
        {
            GameObject volumeObject = new GameObject("Rook Eyes - Global Bloom");
            Undo.RegisterCreatedObjectUndo(volumeObject, "Create Rook Bloom Volume");
            volume = volumeObject.AddComponent<Volume>();
        }
        Undo.RecordObject(volume, "Configure Rook Bloom Volume");
        volume.isGlobal = true;
        volume.priority = 20f;
        volume.sharedProfile = profile;

        Camera[] cameras = Object.FindObjectsOfType<Camera>();
        foreach (Camera camera in cameras)
        {
            UniversalAdditionalCameraData data = camera.GetComponent<UniversalAdditionalCameraData>();
            if (data != null)
            {
                Undo.RecordObject(data, "Enable Camera Post Processing");
                data.renderPostProcessing = true;
                EditorUtility.SetDirty(data);
            }
        }
        EditorUtility.SetDirty(profile);
        EditorUtility.SetDirty(volume);
        AssetDatabase.SaveAssets();
    }
}
#endif
