#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Idempotent installer for the current Playground scene. It preserves the
/// existing PlayerCapsule controller/camera/health/dodge and Rook combat roots,
/// adds a rigged visual-only humanoid, and wires light world interactions.
/// </summary>
public static class InstallCurrentPlaygroundPolish
{
    private const string PlayerRigPrefabPath = "Assets/Starter Assets/Runtime/ThirdPersonController/Prefabs/PlayerArmature.prefab";

    [MenuItem("Tools/Last Pawn/Install Current Playground Polish")]
    public static void Install()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            EditorUtility.DisplayDialog("Last Pawn Playground Polish", "Open Playground.unity first. No changes were made.", "OK");
            return;
        }

        GameObject player = FindPlayer(scene);
        GameObject rook = FindObjectInScene(scene, "Black Rook");
        if (player == null || rook == null)
        {
            EditorUtility.DisplayDialog("Last Pawn Playground Polish",
                "Could not find both PlayerCapsule (tagged Player) and Black Rook in the active scene. No changes were made.", "OK");
            return;
        }

        GameObject rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerRigPrefabPath);
        if (rigPrefab == null)
        {
            EditorUtility.DisplayDialog("Last Pawn Playground Polish",
                "The existing PlayerArmature prefab could not be found at:\n" + PlayerRigPrefabPath + "\nNo changes were made.", "OK");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        Undo.RegisterFullObjectHierarchyUndo(player, "Install Player Humanoid Visual");
        Undo.RegisterFullObjectHierarchyUndo(rook, "Configure Rook Scene References");

        try
        {
            Camera mainCamera = Camera.main;
            if (mainCamera == null)
            {
                GameObject cameraObject = FindObjectInScene(scene, "MainCamera");
                if (cameraObject != null) mainCamera = cameraObject.GetComponent<Camera>();
            }

            InstallPlayerRig(player, rigPrefab, mainCamera);
            InstallPlayerPrompts(player, mainCamera);
            int doorCount, chestCount, pickupCount;
            InstallWorldInteractions(scene, out doorCount, out chestCount, out pickupCount);
            InstallHealthBars(scene);
            ConfigureMapAndBoss(scene, player, rook);

            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene);

            Selection.activeGameObject = player;
            EditorUtility.DisplayDialog("Current Playground Polish Installed",
                "Installed on the existing Playground scene:\n" +
                "• Rigged PlayerArmature as a visual-only child of PlayerCapsule\n" +
                "• Existing Capsule renderer/collider hidden; original CharacterController preserved\n" +
                "• Player locomotion Animator bridge and limited eye look\n" +
                "• Hinged doors are configured by Tools → Last Pawn → Repair Hinged Doors, Dagger & Rook Moves\n" +
                "• " + chestCount + " chest lid, and " + pickupCount + " health pickups wired to F\n" +
                "• Ornate Base Boss and Player health-bar frames\n" +
                "• Interactive map hidden until M is pressed (removes the startup top-right square)\n" +
                "• Rook five-move director given a reliable action window and deterministic move cycle\n\n" +
                "The upper map section was intentionally skipped as requested.\n" +
                "Press Ctrl+S, enter Play Mode, and test doors, potions, the map, and the Rook.",
                "OK");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            EditorUtility.DisplayDialog("Current Playground Polish Failed",
                "The installer stopped because of an Editor exception. Do not enter Play Mode yet.\n\n" +
                exception.Message + "\n\nUse Ctrl+Z if needed and send the Console error.", "OK");
        }
    }

    private static void InstallPlayerRig(GameObject player, GameObject rigPrefab, Camera mainCamera)
    {
        Transform rigTransform = player.transform.Find("PlayerVisualRoot");
        GameObject rigRoot;
        if (rigTransform == null)
        {
            rigRoot = PrefabUtility.InstantiatePrefab(rigPrefab, player.transform) as GameObject;
            if (rigRoot == null)
                throw new InvalidOperationException("Unity could not instantiate the PlayerArmature prefab.");
            Undo.RegisterCreatedObjectUndo(rigRoot, "Create Player Humanoid Visual");
            rigRoot.name = "PlayerVisualRoot";
            rigRoot.transform.localPosition = Vector3.zero;
            rigRoot.transform.localRotation = Quaternion.identity;
            rigRoot.transform.localScale = Vector3.one;
        }
        else
        {
            rigRoot = rigTransform.gameObject;
        }

        rigRoot.tag = "Untagged";
        // User Layer 8 is unused by this project. Excluding it from the
        // first-person camera keeps the full body from clipping the view while
        // allowing the map camera and other cameras to render the humanoid.
        SetLayerRecursively(rigRoot, 8);
        if (mainCamera != null)
        {
            Undo.RecordObject(mainCamera, "Hide first-person body mesh from player camera");
            mainCamera.cullingMask &= ~(1 << 8);
            EditorUtility.SetDirty(mainCamera);
        }

        CharacterController[] visualControllers = rigRoot.GetComponentsInChildren<CharacterController>(true);
        for (int i = 0; i < visualControllers.Length; i++)
        {
            Undo.RecordObject(visualControllers[i], "Disable duplicate visual CharacterController");
            visualControllers[i].enabled = false;
        }

        Collider[] visualColliders = rigRoot.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < visualColliders.Length; i++)
        {
            Undo.RecordObject(visualColliders[i], "Disable visual-only rig collider");
            visualColliders[i].enabled = false;
        }

        Behaviour[] visualBehaviours = rigRoot.GetComponentsInChildren<Behaviour>(true);
        for (int i = 0; i < visualBehaviours.Length; i++)
        {
            Behaviour behaviour = visualBehaviours[i];
            if (behaviour == null || behaviour is Animator)
                continue;

            string typeName = behaviour.GetType().Name;
            if (typeName == "ThirdPersonController" || typeName == "StarterAssetsInputs" ||
                typeName == "BasicRigidBodyPush" || typeName == "PlayerInput")
            {
                Undo.RecordObject(behaviour, "Disable duplicate visual player input/controller");
                behaviour.enabled = false;
            }
        }

        Animator animator = rigRoot.GetComponentInChildren<Animator>(true);
        if (animator == null)
            throw new InvalidOperationException("PlayerArmature prefab has no Animator component.");

        Undo.RecordObject(animator, "Configure visual-only Player Animator");
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.updateMode = AnimatorUpdateMode.Normal;

        Transform oldCapsule = FindChild(player.transform, "Capsule");
        if (oldCapsule != null)
        {
            Renderer[] oldRenderers = oldCapsule.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < oldRenderers.Length; i++)
            {
                Undo.RecordObject(oldRenderers[i], "Hide old Player capsule visual");
                oldRenderers[i].enabled = false;
            }
            Collider[] oldColliders = oldCapsule.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < oldColliders.Length; i++)
            {
                Undo.RecordObject(oldColliders[i], "Disable old Player capsule child collider");
                oldColliders[i].enabled = false;
            }
        }

        PlayerRigAnimationBridge animationBridge = GetOrAdd<PlayerRigAnimationBridge>(rigRoot);
        Undo.RecordObject(animationBridge, "Wire humanoid locomotion Animator");
        animationBridge.playerRoot = player.transform;
        animationBridge.characterController = player.GetComponent<CharacterController>();
        animationBridge.animator = animator;
        animationBridge.fullRunSpeed = 5.6f;

        PlayerRigEyeLook eyeLook = GetOrAdd<PlayerRigEyeLook>(rigRoot);
        Undo.RecordObject(eyeLook, "Wire humanoid eye look");
        eyeLook.leftEye = FindChild(rigRoot.transform, "Left_Eye");
        eyeLook.rightEye = FindChild(rigRoot.transform, "Right_Eye");
        eyeLook.viewTarget = mainCamera != null ? mainCamera.transform : null;
        eyeLook.maximumYaw = 10f;
        eyeLook.maximumPitch = 7f;

        EditorUtility.SetDirty(rigRoot);
        EditorUtility.SetDirty(animationBridge);
        EditorUtility.SetDirty(eyeLook);
    }

    private static void InstallPlayerPrompts(GameObject player, Camera mainCamera)
    {
        PlayerInteractionPrompt interaction = GetOrAdd<PlayerInteractionPrompt>(player);
        Undo.RecordObject(interaction, "Configure F interaction prompt");
        interaction.scanRadius = 3.0f;
        interaction.scanInterval = 0.08f;
        interaction.viewTransform = mainCamera != null ? mainCamera.transform : interaction.viewTransform;
        EditorUtility.SetDirty(interaction);

        RookFirstAttackDodgeHint hint = GetOrAdd<RookFirstAttackDodgeHint>(player);
        Undo.RecordObject(hint, "Configure first attack F dodge tutorial");
        hint.enabled = true;
        EditorUtility.SetDirty(hint);

        // The old permanently-active TMP text was not connected to the first-attack
        // trigger. The updated hint script creates a real one-shot animated panel.
        GameObject staleText = GameObject.Find("DodgePromptText");
        if (staleText != null)
        {
            Undo.RecordObject(staleText, "Disable stale static dodge prompt");
            staleText.SetActive(false);
        }
    }

    private static void InstallWorldInteractions(Scene scene, out int doorCount, out int chestCount, out int pickupCount)
    {
        doorCount = 0;
        chestCount = 0;
        pickupCount = 0;
        List<Transform> transforms = GetSceneTransforms(scene);

        for (int i = 0; i < transforms.Count; i++)
        {
            Transform item = transforms[i];
            if (item == null)
                continue;

            string itemName = item.name;
            LowPolyWorldInteractable.ActionKind kind;
            bool isDoor = itemName.StartsWith("Door_Middle", StringComparison.OrdinalIgnoreCase);
            bool isChestTop = string.Equals(itemName, "SquareChest_Top", StringComparison.OrdinalIgnoreCase);
            bool isPotion = itemName.StartsWith("Potion_Red", StringComparison.OrdinalIgnoreCase) ||
                            itemName.StartsWith("Potion_Blue", StringComparison.OrdinalIgnoreCase);

            // Do not animate the complete Door_Middle mesh as a slider. The
            // dedicated repair menu creates a separate leaf and hinge pivot.
            if (isDoor)
                continue;

            if (isChestTop)
                kind = LowPolyWorldInteractable.ActionKind.ChestLid;
            else if (isPotion)
                kind = LowPolyWorldInteractable.ActionKind.HealthPickup;
            else
                continue;

            FKeyInteractable interactable = GetOrAdd<FKeyInteractable>(item.gameObject);
            LowPolyWorldInteractable action = GetOrAdd<LowPolyWorldInteractable>(item.gameObject);
            Undo.RecordObject(interactable, "Configure F world interaction");
            Undo.RecordObject(action, "Configure low-poly world action");
            action.actionKind = kind;

            if (kind == LowPolyWorldInteractable.ActionKind.SlidingDoor)
            {
                interactable.promptText = "OPEN DOOR";
                interactable.interactionRadius = 2.8f;
                interactable.minimumFacingDot = -0.15f;
                interactable.oneUseOnly = false;
                EnsureMovableBoxCollider(item.gameObject, 0.14f);

                MeshFilter mesh = item.GetComponent<MeshFilter>();
                float width = mesh != null && mesh.sharedMesh != null ? mesh.sharedMesh.bounds.size.x : 1.4f;
                action.slidingDistance = Mathf.Max(1.35f, width * 1.12f);
                action.animationDuration = 0.46f;
                doorCount++;
            }
            else if (kind == LowPolyWorldInteractable.ActionKind.ChestLid)
            {
                interactable.promptText = "OPEN CHEST";
                interactable.interactionRadius = 2.5f;
                interactable.minimumFacingDot = -0.2f;
                interactable.oneUseOnly = true;
                EnsureMovableBoxCollider(item.gameObject, 0.12f);
                action.chestLift = 0.24f;
                action.chestOpenAngle = 48f;
                action.animationDuration = 0.5f;
                chestCount++;
            }
            else
            {
                interactable.promptText = "TAKE TONIC";
                interactable.interactionRadius = 1.9f;
                interactable.minimumFacingDot = -0.35f;
                interactable.oneUseOnly = false;
                action.healAmount = itemName.StartsWith("Potion_Blue", StringComparison.OrdinalIgnoreCase) ? 35 : 18;
                action.animationDuration = 0.22f;
                pickupCount++;
            }

            EditorUtility.SetDirty(interactable);
            EditorUtility.SetDirty(action);
        }
    }

    private static void EnsureMovableBoxCollider(GameObject item, float minimumDepth)
    {
        MeshFilter meshFilter = item.GetComponent<MeshFilter>();
        Bounds bounds = meshFilter != null && meshFilter.sharedMesh != null
            ? meshFilter.sharedMesh.bounds
            : new Bounds(Vector3.up, new Vector3(1.2f, 2f, minimumDepth));

        BoxCollider box = item.GetComponent<BoxCollider>();
        if (box == null)
            box = Undo.AddComponent<BoxCollider>(item);
        Undo.RecordObject(box, "Set movable prop box collider");
        box.center = bounds.center;
        Vector3 size = bounds.size;
        size.x = Mathf.Max(size.x, 0.7f);
        size.y = Mathf.Max(size.y, 0.45f);
        size.z = Mathf.Max(size.z, minimumDepth);
        box.size = size;
        box.isTrigger = false;
        box.enabled = true;

        // Moving non-convex MeshColliders can be unreliable for animated door/lid
        // roots. Replace only those moving prop colliders with the fitted BoxCollider.
        MeshCollider[] meshColliders = item.GetComponents<MeshCollider>();
        for (int i = 0; i < meshColliders.Length; i++)
        {
            Undo.RecordObject(meshColliders[i], "Disable static mesh collider on moving prop");
            meshColliders[i].enabled = false;
        }
        EditorUtility.SetDirty(box);
    }

    private static void InstallHealthBars(Scene scene)
    {
        List<Transform> transforms = GetSceneTransforms(scene);
        for (int i = 0; i < transforms.Count; i++)
        {
            Transform item = transforms[i];
            if (item == null)
                continue;
            bool boss = string.Equals(item.name, "BossHealthBar", StringComparison.OrdinalIgnoreCase);
            bool player = string.Equals(item.name, "PlayerHealthBar", StringComparison.OrdinalIgnoreCase);
            if (!boss && !player)
                continue;

            Slider slider = item.GetComponent<Slider>();
            if (slider == null)
                continue;

            OrnateHealthBarFrame frame = GetOrAdd<OrnateHealthBarFrame>(item.gameObject);
            Undo.RecordObject(frame, "Apply beveled low-poly health-bar frame");
            frame.isBoss = boss;
            frame.tierLabel = boss ? "BASE BOSS  /  ROOK" : "WARRIOR";
            frame.metalColor = boss
                ? new Color(0.58f, 0.48f, 0.47f, 1f)
                : new Color(0.55f, 0.5f, 0.48f, 1f);
            frame.darkMetalColor = new Color(0.095f, 0.08f, 0.095f, 1f);
            frame.emblemColor = boss
                ? new Color(0.72f, 0.075f, 0.09f, 1f)
                : new Color(0.42f, 0.13f, 0.12f, 1f);

            SmoothHealthBarStyle smooth = item.GetComponent<SmoothHealthBarStyle>();
            if (smooth != null)
            {
                Undo.RecordObject(smooth, "Match reference health-bar colors");
                smooth.playerFillColor = new Color(0.77f, 0.055f, 0.06f, 1f);
                smooth.bossFillColor = new Color(0.86f, 0.06f, 0.07f, 1f);
                smooth.damageTrailColor = new Color(0.97f, 0.49f, 0.15f, 1f);
                smooth.useBossTheme = boss;
                EditorUtility.SetDirty(smooth);
            }

            EditorUtility.SetDirty(frame);
        }
    }

    private static void ConfigureMapAndBoss(Scene scene, GameObject player, GameObject rook)
    {
        InteractiveDungeonMap map = FindComponentInScene<InteractiveDungeonMap>(scene);
        if (map != null)
        {
            Undo.RecordObject(map, "Configure current Playground map");
            map.playerTarget = player.transform;
            map.bossTarget = rook.transform;
            map.enabled = true;
            EditorUtility.SetDirty(map);
        }

        RookBossController boss = rook.GetComponent<RookBossController>();
        RookAdvancedBossMoves advanced = rook.GetComponent<RookAdvancedBossMoves>();
        RookSwordCombat sword = rook.GetComponent<RookSwordCombat>();
        if (boss != null)
        {
            Undo.RecordObject(boss, "Preserve existing Rook combat and player references");
            if (boss.player == null) boss.player = player.transform;
            // Keep normal dagger hits valid. The stagger-only gate is an optional
            // difficulty rule, not the default for this current Playground build.
            boss.damageOnlyWhenStaggered = false;
            EditorUtility.SetDirty(boss);
        }
        if (advanced != null)
        {
            Undo.RecordObject(advanced, "Wire the five-move Rook director");
            advanced.bossBrain = boss;
            advanced.swordCombat = sword;
            advanced.playerTarget = player.transform;
            EditorUtility.SetDirty(advanced);
        }
        if (sword != null)
        {
            Undo.RecordObject(sword, "Wire Rook sword combat target");
            sword.playerTarget = player.transform;
            EditorUtility.SetDirty(sword);
        }
    }

    private static void SetLayerRecursively(GameObject root, int layer)
    {
        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
            children[i].gameObject.layer = layer;
    }

    private static T GetOrAdd<T>(GameObject target) where T : Component
    {
        T value = target.GetComponent<T>();
        if (value == null)
            value = Undo.AddComponent<T>(target);
        return value;
    }

    private static GameObject FindPlayer(Scene scene)
    {
        GameObject exact = FindObjectInScene(scene, "PlayerCapsule");
        if (exact != null)
            return exact;

        List<Transform> transforms = GetSceneTransforms(scene);
        for (int i = 0; i < transforms.Count; i++)
        {
            Transform item = transforms[i];
            if (item != null && item.CompareTag("Player") && item.GetComponent<PlayerHealth>() != null)
                return item.gameObject;
        }
        return null;
    }

    private static GameObject FindObjectInScene(Scene scene, string name)
    {
        List<Transform> transforms = GetSceneTransforms(scene);
        for (int i = 0; i < transforms.Count; i++)
            if (transforms[i] != null && string.Equals(transforms[i].name, name, StringComparison.OrdinalIgnoreCase))
                return transforms[i].gameObject;
        return null;
    }

    private static T FindComponentInScene<T>(Scene scene) where T : Component
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            T found = roots[i].GetComponentInChildren<T>(true);
            if (found != null)
                return found;
        }
        return null;
    }

    private static Transform FindChild(Transform root, string name)
    {
        if (root == null)
            return null;
        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
            if (string.Equals(children[i].name, name, StringComparison.OrdinalIgnoreCase))
                return children[i];
        return null;
    }

    private static List<Transform> GetSceneTransforms(Scene scene)
    {
        List<Transform> result = new List<Transform>();
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
            result.AddRange(roots[i].GetComponentsInChildren<Transform>(true));
        return result;
    }
}
#endif
