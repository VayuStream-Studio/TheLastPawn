#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Generates new faceted weapon meshes and attaches them to the existing animated
/// weapon pivots. Existing combat scripts and hit-detection components are preserved.
/// </summary>
public static class LowPolyWeaponUpgradeInstaller
{
    private const string BaseFolder = "Assets/TheLastPawnLowPolyUpgrade";
    private const string GeneratedFolder = BaseFolder + "/Generated";

    private sealed class WeaponMaterials
    {
        public Material blade;
        public Material edge;
        public Material accent;
        public Material guard;
        public Material leather;
        public Material wrap;
        public Material jewel;
        public Material trail;
    }

    [MenuItem("Tools/Last Pawn/Install Low-Poly Weapon Upgrade")]
    public static void InstallWeapons()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            EditorUtility.DisplayDialog("Low-Poly Weapon Upgrade", "Open Playground.unity first. No changes were made.", "OK");
            return;
        }

        PlayerSword playerSword = UnityEngine.Object.FindFirstObjectByType<PlayerSword>();
        RookSwordCombat rookCombat = UnityEngine.Object.FindFirstObjectByType<RookSwordCombat>();
        RookBossController rook = rookCombat != null
            ? rookCombat.GetComponent<RookBossController>()
            : UnityEngine.Object.FindFirstObjectByType<RookBossController>();

        if (playerSword == null || playerSword.swordPivot == null)
        {
            EditorUtility.DisplayDialog("Low-Poly Weapon Upgrade",
                "Could not find PlayerSword with its assigned SwordPivot. No changes were made.", "OK");
            return;
        }

        if (rookCombat == null || rookCombat.swordTransform == null || rook == null)
        {
            EditorUtility.DisplayDialog("Low-Poly Weapon Upgrade",
                "Could not find RookSwordCombat, its swordTransform, and RookBossController. " +
                "Open the correct Playground scene and check the existing Rook sword reference. No changes were made.", "OK");
            return;
        }

        Camera mainCamera = Camera.main;
        if (mainCamera == null)
        {
            GameObject namedCamera = GameObject.Find("MainCamera");
            if (namedCamera != null)
                mainCamera = namedCamera.GetComponent<Camera>();
        }
        Transform daggerPivot = playerSword.swordPivot;
        Transform rookSwordRoot = rookCombat.swordTransform;

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        EnsureFolder("Assets", "TheLastPawnLowPolyUpgrade");
        EnsureFolder(BaseFolder, "Generated");
        AssetDatabase.Refresh();

        try
        {
            WeaponMaterials daggerMaterials = CreateDaggerMaterials();
            WeaponMaterials rookMaterials = CreateRookMaterials();

            // In this FPS scene the old SwordPivot was a scene root. Attach it to the
            // actual main camera only when it has no parent; don't override a custom rig.
            if (daggerPivot.parent == null && mainCamera != null)
            {
                Undo.SetTransformParent(daggerPivot, mainCamera.transform, "Attach player dagger to camera");
                daggerPivot.localPosition = new Vector3(0.43f, -0.34f, 0.62f);
                daggerPivot.localRotation = Quaternion.Euler(playerSword.restRotation);
                daggerPivot.localScale = Vector3.one;
            }

            // The boss combat script animates this exact Transform. Reparenting it keeps
            // the serialized swordTransform reference while making the sword belong to Rook.
            if (rookSwordRoot != rook.transform && !rookSwordRoot.IsChildOf(rook.transform))
            {
                Undo.SetTransformParent(rookSwordRoot, rook.transform, "Attach Rook sword to Black Rook");
            }

            Transform daggerAnchor = FindNamedChild(daggerPivot, "Human_Dagger");
            if (daggerAnchor == null)
                daggerAnchor = FindFirstRendererChild(daggerPivot);
            if (daggerAnchor == null)
                daggerAnchor = daggerPivot;

            ReplaceWeaponVisuals(daggerAnchor, "LP_Dagger_Visual", false, daggerMaterials);
            ReplaceWeaponVisuals(rookSwordRoot, "LP_RookSword_Visual", true, rookMaterials);

            AttachMotionDriver(daggerPivot, daggerAnchor, "LP_Dagger_Visual");
            AttachMotionDriver(rookSwordRoot, rookSwordRoot, "LP_RookSword_Visual");

            Undo.RecordObject(playerSword, "Assign upgraded dagger pivot");
            playerSword.swordPivot = daggerPivot;
            EditorUtility.SetDirty(playerSword);
            EditorUtility.SetDirty(rookCombat);
            EditorUtility.SetDirty(rook);
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();

            Selection.activeGameObject = rook.gameObject;
            EditorUtility.DisplayDialog("Low-Poly Weapons Installed",
                "Created and assigned two new low-poly 3D weapons:\n" +
                "• Player: faceted obsidian-steel dagger with teal inlay and bronze guard\n" +
                "• Rook: broad dark-steel greatsword with crimson fuller, gold guard and ruby pommel\n\n" +
                "The old weapon renderers are hidden, not deleted. Existing PlayerSword and RookSwordCombat " +
                "components remain in place. Weapon pivots now get inertial follow-through and short slash trails.\n\n" +
                "Press Ctrl+S, then test in Play Mode. If the weapon orientation needs adjustment, " +
                "select its LP_*_Visual child and adjust its local rotation only.", "OK");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            EditorUtility.DisplayDialog("Low-Poly Weapon Upgrade Failed",
                "The installer stopped after an unexpected editor error. Do not enter Play Mode yet.\n\n" +
                exception.Message + "\n\nUse Ctrl+Z if necessary, then send the Console error.", "OK");
        }
    }

    [MenuItem("Tools/Last Pawn/Apply Low-Poly Dungeon Lighting")]
    public static void ApplyLowPolyLighting()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            EditorUtility.DisplayDialog("Low-Poly Lighting", "Open Playground.unity first.", "OK");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        Light keyLight = FindDirectionalLight();
        if (keyLight != null)
        {
            Undo.RecordObject(keyLight, "Tune low-poly key light");
            keyLight.color = new Color(0.84f, 0.89f, 1f, 1f);
            keyLight.intensity = Mathf.Max(keyLight.intensity, 0.6f);
            keyLight.shadows = LightShadows.Soft;
            keyLight.shadowStrength = 0.82f;
            keyLight.shadowBias = 0.045f;
            keyLight.shadowNormalBias = 0.35f;
            EditorUtility.SetDirty(keyLight);
        }

        GameObject fillObject = GameObject.Find("LP_Cool_Fill_Light");
        if (fillObject == null)
        {
            fillObject = new GameObject("LP_Cool_Fill_Light");
            Undo.RegisterCreatedObjectUndo(fillObject, "Create low-poly cool fill light");
        }

        Undo.RecordObject(fillObject.transform, "Position low-poly fill light");
        fillObject.transform.position = Vector3.zero;
        fillObject.transform.rotation = Quaternion.Euler(38f, -145f, 0f);
        Light fill = fillObject.GetComponent<Light>();
        if (fill == null)
            fill = Undo.AddComponent<Light>(fillObject);

        Undo.RecordObject(fill, "Configure low-poly fill light");
        fill.type = LightType.Directional;
        fill.color = new Color(0.38f, 0.52f, 0.78f, 1f);
        fill.intensity = 0.22f;
        fill.shadows = LightShadows.None;
        EditorUtility.SetDirty(fill);

        // Cool ambient fill plus restrained fog gives the existing low-poly dungeon
        // clearer plane separation without replacing any meshes or materials.
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.13f, 0.17f, 0.25f, 1f);
        RenderSettings.ambientEquatorColor = new Color(0.065f, 0.078f, 0.12f, 1f);
        RenderSettings.ambientGroundColor = new Color(0.022f, 0.028f, 0.045f, 1f);
        RenderSettings.ambientIntensity = 0.9f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.035f, 0.045f, 0.075f, 1f);
        RenderSettings.fogDensity = 0.0065f;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorUtility.DisplayDialog("Low-Poly Lighting Applied",
            "Applied a cool fill light, soft key shadows, blue ambient bounce and restrained depth fog.\n\n" +
            "No dungeon geometry or existing materials were replaced. Save the scene and compare the Game view.", "OK");
    }

    private static void ReplaceWeaponVisuals(Transform anchor, string visualName, bool isRookSword, WeaponMaterials materials)
    {
        Transform oldVisual = anchor.Find(visualName);
        if (oldVisual != null)
            Undo.DestroyObjectImmediate(oldVisual.gameObject);

        Renderer[] renderers = anchor.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null || renderers[i].transform == anchor)
                continue;
            if (renderers[i].transform.name.StartsWith("LP_", StringComparison.Ordinal))
                continue;
            Undo.RecordObject(renderers[i], "Hide previous weapon mesh");
            renderers[i].enabled = false;
            EditorUtility.SetDirty(renderers[i]);
        }

        Renderer anchorRenderer = anchor.GetComponent<Renderer>();
        if (anchorRenderer != null)
        {
            Undo.RecordObject(anchorRenderer, "Hide previous weapon mesh");
            anchorRenderer.enabled = false;
            EditorUtility.SetDirty(anchorRenderer);
        }

        GameObject visual = new GameObject(visualName);
        Undo.RegisterCreatedObjectUndo(visual, "Create upgraded low-poly weapon");
        visual.transform.SetParent(anchor, false);
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;
        visual.transform.localScale = InverseScale(anchor.lossyScale);

        if (isRookSword)
            BuildRookSword(visual.transform, materials);
        else
            BuildDagger(visual.transform, materials);
    }

    private static void AttachMotionDriver(Transform animatedPivot, Transform visualAnchor, string visualName)
    {
        Transform visual = visualAnchor.Find(visualName);
        if (visual == null)
            return;

        LowPolyWeaponMotion motion = animatedPivot.GetComponent<LowPolyWeaponMotion>();
        if (motion == null)
            motion = Undo.AddComponent<LowPolyWeaponMotion>(animatedPivot.gameObject);
        Undo.RecordObject(motion, "Configure weapon follow-through");
        motion.visualRoot = visual;
        motion.inertia = 0.16f;
        motion.springSmoothTime = 0.075f;
        motion.maximumLagDegrees = 14f;
        motion.idleSwayDegrees = animatedPivot.name == "SwordPivot" ? 0.7f : 0.35f;
        motion.idleSwaySpeed = 1.65f;
        motion.trailAngularThreshold = animatedPivot.name == "SwordPivot" ? 240f : 130f;
        motion.trailHoldSeconds = 0.16f;

        Transform trailTip = visual.Find("LP_BladeTrailTip");
        if (trailTip != null)
            motion.slashTrail = trailTip.GetComponent<TrailRenderer>();
        EditorUtility.SetDirty(motion);
    }

    private static void BuildDagger(Transform root, WeaponMaterials materials)
    {
        Mesh blade = GetOrCreateMesh("LP_Dagger_Blade.asset", () => BuildBladeMesh("LP_Dagger_Blade", 0.59f, 0.09f, 0.022f));
        Mesh box = GetOrCreateMesh("LP_Weapon_BevelBox.asset", () => BuildBoxMesh("LP_Weapon_BevelBox"));
        Mesh cylinder = GetOrCreateMesh("LP_Weapon_HexCylinder.asset", () => BuildCylinderMesh("LP_Weapon_HexCylinder", 8));
        Mesh octa = GetOrCreateMesh("LP_Weapon_Octahedron.asset", () => BuildOctahedronMesh("LP_Weapon_Octahedron"));

        AddPart(root, "LP_Dagger_Blade", blade, materials.blade, Vector3.zero, Quaternion.identity, Vector3.one);
        AddPart(root, "LP_Dagger_Teal_Fuller", box, materials.accent,
            new Vector3(0f, 0.265f, 0.018f), Quaternion.identity, new Vector3(0.012f, 0.34f, 0.006f));
        AddPart(root, "LP_Dagger_Left_Edge", box, materials.edge,
            new Vector3(-0.043f, 0.27f, 0.004f), Quaternion.identity, new Vector3(0.008f, 0.40f, 0.009f));
        AddPart(root, "LP_Dagger_Right_Edge", box, materials.edge,
            new Vector3(0.043f, 0.27f, 0.004f), Quaternion.identity, new Vector3(0.008f, 0.40f, 0.009f));

        AddPart(root, "LP_Dagger_Guard", box, materials.guard,
            new Vector3(0f, -0.028f, 0f), Quaternion.identity, new Vector3(0.27f, 0.055f, 0.075f));
        AddPart(root, "LP_Dagger_Guard_Left_Tip", octa, materials.jewel,
            new Vector3(-0.135f, -0.028f, 0f), Quaternion.identity, new Vector3(0.045f, 0.045f, 0.045f));
        AddPart(root, "LP_Dagger_Guard_Right_Tip", octa, materials.jewel,
            new Vector3(0.135f, -0.028f, 0f), Quaternion.identity, new Vector3(0.045f, 0.045f, 0.045f));

        float handleLength = 0.29f;
        AddPart(root, "LP_Dagger_Leather_Grip", cylinder, materials.leather,
            new Vector3(0f, -0.205f, 0f), Quaternion.identity, new Vector3(0.066f, handleLength, 0.066f));
        for (int i = 0; i < 5; i++)
        {
            float y = -0.09f - i * 0.052f;
            AddPart(root, "LP_Dagger_Grip_Wrap_" + i, cylinder, materials.wrap,
                new Vector3(0f, y, 0f), Quaternion.identity, new Vector3(0.073f, 0.018f, 0.073f));
        }
        AddPart(root, "LP_Dagger_Pommel_Neck", cylinder, materials.guard,
            new Vector3(0f, -0.365f, 0f), Quaternion.identity, new Vector3(0.058f, 0.045f, 0.058f));
        AddPart(root, "LP_Dagger_Emerald_Pommel", octa, materials.jewel,
            new Vector3(0f, -0.415f, 0f), Quaternion.identity, new Vector3(0.105f, 0.12f, 0.105f));

        AddTrailTip(root, new Vector3(0f, 0.59f, 0f), materials.trail, 0.055f);
    }

    private static void BuildRookSword(Transform root, WeaponMaterials materials)
    {
        Mesh blade = GetOrCreateMesh("LP_Rook_Greatsword_Blade.asset", () => BuildBladeMesh("LP_Rook_Greatsword_Blade", 1.15f, 0.145f, 0.035f));
        Mesh box = GetOrCreateMesh("LP_Weapon_BevelBox.asset", () => BuildBoxMesh("LP_Weapon_BevelBox"));
        Mesh cylinder = GetOrCreateMesh("LP_Weapon_HexCylinder.asset", () => BuildCylinderMesh("LP_Weapon_HexCylinder", 8));
        Mesh octa = GetOrCreateMesh("LP_Weapon_Octahedron.asset", () => BuildOctahedronMesh("LP_Weapon_Octahedron"));

        AddPart(root, "LP_RookSword_Blade", blade, materials.blade, Vector3.zero, Quaternion.identity, Vector3.one);
        AddPart(root, "LP_RookSword_Crimson_Fuller", box, materials.accent,
            new Vector3(0f, 0.51f, 0.029f), Quaternion.identity, new Vector3(0.024f, 0.78f, 0.008f));
        AddPart(root, "LP_RookSword_Left_Edge", box, materials.edge,
            new Vector3(-0.114f, 0.53f, 0.014f), Quaternion.identity, new Vector3(0.010f, 0.88f, 0.012f));
        AddPart(root, "LP_RookSword_Right_Edge", box, materials.edge,
            new Vector3(0.114f, 0.53f, 0.014f), Quaternion.identity, new Vector3(0.010f, 0.88f, 0.012f));

        AddPart(root, "LP_RookSword_Guard_Center", box, materials.guard,
            new Vector3(0f, -0.035f, 0f), Quaternion.identity, new Vector3(0.18f, 0.10f, 0.12f));
        AddPart(root, "LP_RookSword_Guard_Left_Wing", box, materials.guard,
            new Vector3(-0.19f, -0.055f, 0f), Quaternion.Euler(0f, 0f, -17f), new Vector3(0.30f, 0.085f, 0.105f));
        AddPart(root, "LP_RookSword_Guard_Right_Wing", box, materials.guard,
            new Vector3(0.19f, -0.055f, 0f), Quaternion.Euler(0f, 0f, 17f), new Vector3(0.30f, 0.085f, 0.105f));
        AddPart(root, "LP_RookSword_Guard_Left_Spike", octa, materials.edge,
            new Vector3(-0.34f, -0.075f, 0f), Quaternion.identity, new Vector3(0.075f, 0.12f, 0.075f));
        AddPart(root, "LP_RookSword_Guard_Right_Spike", octa, materials.edge,
            new Vector3(0.34f, -0.075f, 0f), Quaternion.identity, new Vector3(0.075f, 0.12f, 0.075f));

        float handleLength = 0.43f;
        AddPart(root, "LP_RookSword_Leather_Grip", cylinder, materials.leather,
            new Vector3(0f, -0.275f, 0f), Quaternion.identity, new Vector3(0.09f, handleLength, 0.09f));
        for (int i = 0; i < 6; i++)
        {
            float y = -0.105f - i * 0.065f;
            AddPart(root, "LP_RookSword_Grip_Wrap_" + i, cylinder, materials.wrap,
                new Vector3(0f, y, 0f), Quaternion.identity, new Vector3(0.098f, 0.02f, 0.098f));
        }
        AddPart(root, "LP_RookSword_Pommel_Neck", cylinder, materials.guard,
            new Vector3(0f, -0.515f, 0f), Quaternion.identity, new Vector3(0.078f, 0.06f, 0.078f));
        AddPart(root, "LP_RookSword_Ruby_Pommel", octa, materials.jewel,
            new Vector3(0f, -0.58f, 0f), Quaternion.identity, new Vector3(0.15f, 0.17f, 0.15f));

        AddTrailTip(root, new Vector3(0f, 1.15f, 0f), materials.trail, 0.11f);
    }

    private static void AddTrailTip(Transform visualRoot, Vector3 localPosition, Material material, float width)
    {
        GameObject tip = new GameObject("LP_BladeTrailTip");
        Undo.RegisterCreatedObjectUndo(tip, "Create blade trail tip");
        tip.transform.SetParent(visualRoot, false);
        tip.transform.localPosition = localPosition;
        TrailRenderer trail = Undo.AddComponent<TrailRenderer>(tip);
        trail.time = 0.14f;
        trail.minVertexDistance = 0.035f;
        trail.widthMultiplier = width;
        trail.widthCurve = new AnimationCurve(
            new Keyframe(0f, 0.9f),
            new Keyframe(0.45f, 0.55f),
            new Keyframe(1f, 0f));
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.85f, 0.96f, 1f), 0f),
                new GradientColorKey(new Color(0.25f, 0.72f, 0.92f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0.72f, 0f),
                new GradientAlphaKey(0f, 1f)
            });
        trail.colorGradient = gradient;
        trail.sharedMaterial = material;
        trail.alignment = LineAlignment.View;
        trail.textureMode = LineTextureMode.Stretch;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.emitting = false;
    }

    private static GameObject AddPart(Transform parent, string name, Mesh mesh, Material material,
        Vector3 localPosition, Quaternion localRotation, Vector3 localScale)
    {
        GameObject part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        Undo.RegisterCreatedObjectUndo(part, "Create low-poly weapon part");
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPosition;
        part.transform.localRotation = localRotation;
        part.transform.localScale = localScale;
        MeshFilter filter = part.GetComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        MeshRenderer renderer = part.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.On;
        renderer.receiveShadows = true;
        return part;
    }

    private static WeaponMaterials CreateDaggerMaterials()
    {
        return new WeaponMaterials
        {
            blade = GetOrCreateMaterial("LP_Dagger_ObsidianSteel.mat", new Color(0.23f, 0.30f, 0.37f), 0.78f, 0.28f),
            edge = GetOrCreateMaterial("LP_Dagger_SilverEdge.mat", new Color(0.68f, 0.78f, 0.84f), 0.82f, 0.48f),
            accent = GetOrCreateMaterial("LP_Dagger_TealInlay.mat", new Color(0.03f, 0.42f, 0.43f), 0.5f, 0.32f, true),
            guard = GetOrCreateMaterial("LP_Dagger_Bronze.mat", new Color(0.63f, 0.37f, 0.16f), 0.72f, 0.34f),
            leather = GetOrCreateMaterial("LP_Dagger_DarkLeather.mat", new Color(0.075f, 0.043f, 0.035f), 0.05f, 0.12f),
            wrap = GetOrCreateMaterial("LP_Dagger_LeatherWrap.mat", new Color(0.31f, 0.17f, 0.095f), 0.08f, 0.18f),
            jewel = GetOrCreateMaterial("LP_Dagger_Emerald.mat", new Color(0.045f, 0.78f, 0.57f), 0.35f, 0.62f, true),
            trail = GetOrCreateMaterial("LP_Dagger_Trail.mat", new Color(0.18f, 0.82f, 0.92f), 0f, 0.6f, true, true)
        };
    }

    private static WeaponMaterials CreateRookMaterials()
    {
        return new WeaponMaterials
        {
            blade = GetOrCreateMaterial("LP_Rook_DarkSteel.mat", new Color(0.105f, 0.13f, 0.19f), 0.86f, 0.3f),
            edge = GetOrCreateMaterial("LP_Rook_ColdSilver.mat", new Color(0.48f, 0.57f, 0.68f), 0.88f, 0.4f),
            accent = GetOrCreateMaterial("LP_Rook_CrimsonFuller.mat", new Color(0.56f, 0.018f, 0.065f), 0.48f, 0.3f, true),
            guard = GetOrCreateMaterial("LP_Rook_AntiqueGold.mat", new Color(0.58f, 0.34f, 0.13f), 0.72f, 0.32f),
            leather = GetOrCreateMaterial("LP_Rook_BurgundyLeather.mat", new Color(0.12f, 0.025f, 0.045f), 0.12f, 0.16f),
            wrap = GetOrCreateMaterial("LP_Rook_GripWrap.mat", new Color(0.30f, 0.07f, 0.075f), 0.16f, 0.22f),
            jewel = GetOrCreateMaterial("LP_Rook_Ruby.mat", new Color(0.88f, 0.025f, 0.075f), 0.4f, 0.58f, true),
            trail = GetOrCreateMaterial("LP_Rook_SlashTrail.mat", new Color(0.95f, 0.07f, 0.18f), 0f, 0.6f, true, true)
        };
    }

    private static Material GetOrCreateMaterial(string fileName, Color color, float metallic,
        float smoothness, bool emission = false, bool transparent = false)
    {
        string path = GeneratedFolder + "/" + fileName;
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
            return existing;

        Shader shader = Shader.Find(transparent ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null)
            throw new InvalidOperationException("Could not find a supported URP Lit, URP Unlit or Standard shader.");

        Material material = new Material(shader);
        material.name = Path.GetFileNameWithoutExtension(fileName);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        if (emission && material.HasProperty("_EmissionColor"))
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * 0.65f);
        }
        if (transparent)
        {
            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
            if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
            if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
            if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
        }
        material.enableInstancing = true;
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static Mesh GetOrCreateMesh(string fileName, Func<Mesh> builder)
    {
        string path = GeneratedFolder + "/" + fileName;
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
            return existing;
        Mesh mesh = builder();
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    private sealed class MeshBuilder
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<int> triangles = new List<int>();

        public void AddTriangle(Vector3 a, Vector3 b, Vector3 c)
        {
            int index = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            triangles.Add(index);
            triangles.Add(index + 1);
            triangles.Add(index + 2);
        }

        public void AddTriangleFacing(Vector3 a, Vector3 b, Vector3 c, Vector3 expectedNormal)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(normal, expectedNormal) < 0f)
                AddTriangle(a, c, b);
            else
                AddTriangle(a, b, c);
        }

        public void AddQuadFacing(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 expectedNormal)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(normal, expectedNormal) < 0f)
            {
                AddTriangle(a, d, c);
                AddTriangle(a, c, b);
            }
            else
            {
                AddTriangle(a, b, c);
                AddTriangle(a, c, d);
            }
        }

        public Mesh Build(string meshName)
        {
            Mesh mesh = new Mesh();
            mesh.name = meshName;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0, true);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    private static Mesh BuildBladeMesh(string name, float length, float maxHalfWidth, float maxHalfThickness)
    {
        MeshBuilder builder = new MeshBuilder();
        float[] y = { 0f, length * 0.2f, length * 0.72f, length * 0.94f };
        float[] width = { maxHalfWidth * 0.56f, maxHalfWidth, maxHalfWidth * 0.69f, maxHalfWidth * 0.17f };
        float[] thickness = { maxHalfThickness * 0.65f, maxHalfThickness, maxHalfThickness * 0.68f, maxHalfThickness * 0.18f };
        Vector3[][] rings = new Vector3[y.Length][];

        for (int r = 0; r < y.Length; r++)
        {
            float w = width[r];
            float t = thickness[r];
            rings[r] = new[]
            {
                new Vector3(-w, y[r], 0f),
                new Vector3(-w * 0.48f, y[r], t),
                new Vector3(w * 0.48f, y[r], t),
                new Vector3(w, y[r], 0f),
                new Vector3(w * 0.48f, y[r], -t),
                new Vector3(-w * 0.48f, y[r], -t)
            };
        }

        for (int r = 0; r < rings.Length - 1; r++)
        {
            for (int k = 0; k < 6; k++)
            {
                int next = (k + 1) % 6;
                Vector3 a = rings[r][k];
                Vector3 b = rings[r][next];
                Vector3 c = rings[r + 1][next];
                Vector3 d = rings[r + 1][k];
                Vector3 expected = new Vector3((a.x + b.x + c.x + d.x) * 0.25f, 0f,
                    (a.z + b.z + c.z + d.z) * 0.25f).normalized;
                builder.AddQuadFacing(a, b, c, d, expected);
            }
        }

        Vector3 tip = new Vector3(0f, length, 0f);
        for (int k = 0; k < 6; k++)
        {
            int next = (k + 1) % 6;
            Vector3 a = rings[rings.Length - 1][k];
            Vector3 b = rings[rings.Length - 1][next];
            Vector3 expected = new Vector3((a.x + b.x) * 0.5f, length * 0.4f,
                (a.z + b.z) * 0.5f).normalized;
            builder.AddTriangleFacing(a, b, tip, expected);
        }

        Vector3 baseCenter = new Vector3(0f, -0.002f, 0f);
        for (int k = 0; k < 6; k++)
        {
            int next = (k + 1) % 6;
            builder.AddTriangleFacing(baseCenter, rings[0][next], rings[0][k], Vector3.down);
        }
        return builder.Build(name);
    }

    private static Mesh BuildBoxMesh(string name)
    {
        MeshBuilder builder = new MeshBuilder();
        Vector3 p000 = new Vector3(-0.5f, -0.5f, -0.5f);
        Vector3 p001 = new Vector3(-0.5f, -0.5f, 0.5f);
        Vector3 p010 = new Vector3(-0.5f, 0.5f, -0.5f);
        Vector3 p011 = new Vector3(-0.5f, 0.5f, 0.5f);
        Vector3 p100 = new Vector3(0.5f, -0.5f, -0.5f);
        Vector3 p101 = new Vector3(0.5f, -0.5f, 0.5f);
        Vector3 p110 = new Vector3(0.5f, 0.5f, -0.5f);
        Vector3 p111 = new Vector3(0.5f, 0.5f, 0.5f);

        builder.AddQuadFacing(p001, p101, p111, p011, Vector3.forward);
        builder.AddQuadFacing(p100, p000, p010, p110, Vector3.back);
        builder.AddQuadFacing(p000, p001, p011, p010, Vector3.left);
        builder.AddQuadFacing(p101, p100, p110, p111, Vector3.right);
        builder.AddQuadFacing(p010, p011, p111, p110, Vector3.up);
        builder.AddQuadFacing(p000, p100, p101, p001, Vector3.down);
        return builder.Build(name);
    }

    private static Mesh BuildCylinderMesh(string name, int sides)
    {
        MeshBuilder builder = new MeshBuilder();
        float radius = 0.5f;
        float halfHeight = 0.5f;
        Vector3[] bottom = new Vector3[sides];
        Vector3[] top = new Vector3[sides];
        for (int i = 0; i < sides; i++)
        {
            float angle = (Mathf.PI * 2f * i) / sides;
            float x = Mathf.Cos(angle) * radius;
            float z = Mathf.Sin(angle) * radius;
            bottom[i] = new Vector3(x, -halfHeight, z);
            top[i] = new Vector3(x, halfHeight, z);
        }

        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides;
            Vector3 expected = new Vector3(bottom[i].x + bottom[next].x, 0f,
                bottom[i].z + bottom[next].z).normalized;
            builder.AddQuadFacing(bottom[i], bottom[next], top[next], top[i], expected);
            builder.AddTriangleFacing(Vector3.up * halfHeight, top[i], top[next], Vector3.up);
            builder.AddTriangleFacing(Vector3.down * halfHeight, bottom[next], bottom[i], Vector3.down);
        }
        return builder.Build(name);
    }

    private static Mesh BuildOctahedronMesh(string name)
    {
        MeshBuilder builder = new MeshBuilder();
        Vector3 top = Vector3.up;
        Vector3 bottom = Vector3.down;
        Vector3 left = Vector3.left;
        Vector3 right = Vector3.right;
        Vector3 forward = Vector3.forward;
        Vector3 back = Vector3.back;
        AddOctaFace(builder, top, forward, right);
        AddOctaFace(builder, top, right, back);
        AddOctaFace(builder, top, back, left);
        AddOctaFace(builder, top, left, forward);
        AddOctaFace(builder, bottom, right, forward);
        AddOctaFace(builder, bottom, back, right);
        AddOctaFace(builder, bottom, left, back);
        AddOctaFace(builder, bottom, forward, left);
        return builder.Build(name);
    }

    private static void AddOctaFace(MeshBuilder builder, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 outward = (a + b + c).normalized;
        builder.AddTriangleFacing(a, b, c, outward);
    }

    private static void EnsureFolder(string parent, string child)
    {
        string path = parent + "/" + child;
        if (!AssetDatabase.IsValidFolder(path))
            AssetDatabase.CreateFolder(parent, child);
    }

    private static Vector3 InverseScale(Vector3 scale)
    {
        return new Vector3(
            Mathf.Abs(scale.x) < 0.0001f ? 1f : 1f / scale.x,
            Mathf.Abs(scale.y) < 0.0001f ? 1f : 1f / scale.y,
            Mathf.Abs(scale.z) < 0.0001f ? 1f : 1f / scale.z);
    }

    private static Transform FindNamedChild(Transform root, string name)
    {
        if (root == null) return null;
        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (string.Equals(children[i].name, name, StringComparison.OrdinalIgnoreCase))
                return children[i];
        }
        return null;
    }

    private static Transform FindFirstRendererChild(Transform root)
    {
        if (root == null) return null;
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null && renderers[i].transform != root)
                return renderers[i].transform;
        }
        return null;
    }

    private static Light FindDirectionalLight()
    {
        Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Light best = null;
        float bestIntensity = -1f;
        for (int i = 0; i < lights.Length; i++)
        {
            Light candidate = lights[i];
            if (candidate == null || !candidate.enabled || candidate.type != LightType.Directional ||
                candidate.name.StartsWith("LP_", StringComparison.Ordinal))
                continue;
            if (candidate.intensity > bestIntensity)
            {
                best = candidate;
                bestIntensity = candidate.intensity;
            }
        }
        return best;
    }
}
#endif
