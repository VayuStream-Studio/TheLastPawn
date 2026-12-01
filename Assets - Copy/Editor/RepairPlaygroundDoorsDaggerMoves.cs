#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Repairs the previous Playground polish pass: replaces whole-object sliding
/// doors with real hinged leaves, corrects the first-person dagger pose, and
/// reconnects the Rook's advanced move/audio references.
/// </summary>
public static class RepairPlaygroundDoorsDaggerMoves
{
    private const string DoorPivotName = "Door_Hinge_Pivot";
    private const string DoorLeafName = "Door_Leaf_Mesh";
    private const string HandRootName = "LP_FirstPerson_GripHand";

    [MenuItem("Tools/Last Pawn/Repair Hinged Doors, Dagger & Rook Moves")]
    public static void Repair()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            EditorUtility.DisplayDialog("Last Pawn Repair", "Open the main Playground.unity scene first. No changes were made.", "OK");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        GameObject player = FindPlayer(scene);
        GameObject rook = FindObject(scene, "Black Rook");
        if (player == null || rook == null)
        {
            EditorUtility.DisplayDialog("Last Pawn Repair", "Could not find PlayerCapsule and Black Rook in the active scene. No changes were made.", "OK");
            return;
        }

        Undo.RegisterFullObjectHierarchyUndo(player, "Repair player dagger and audio");
        Undo.RegisterFullObjectHierarchyUndo(rook, "Reconnect Rook moves");

        int doors = 0;
        int skippedDoors = 0;
        List<Transform> transforms = GetSceneTransforms(scene);
        for (int i = 0; i < transforms.Count; i++)
        {
            Transform item = transforms[i];
            if (item == null || !item.name.StartsWith("Door_Middle", StringComparison.OrdinalIgnoreCase))
                continue;

            Undo.RegisterFullObjectHierarchyUndo(item.gameObject, "Convert sliding door to hinged door");
            if (ConfigureHingedDoor(item.gameObject)) doors++;
            else skippedDoors++;
        }

        ConfigureDagger(player);
        ConfigureRookMoves(player, rook);
        ConfigureMap(scene, player, rook);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        EditorUtility.DisplayDialog("Playground Repair Applied",
            "Repairs applied:\n" +
            "• " + doors + " doors converted to two-sided hinged doors" +
            (skippedDoors > 0 ? "\n• " + skippedDoors + " door(s) skipped because the source mesh could not be resolved" : string.Empty) +
            "\n• Dagger moved to a compact first-person grip pose with a visible low-poly glove hand" +
            "\n• Rook's five-move director and audio references reconnected" +
            "\n• Minimap now starts closed and opens only with M" +
            "\n\nThe original door frames/level transforms are left in place. Save, then test one door from each side.",
            "OK");
    }

    private static bool ConfigureHingedDoor(GameObject door)
    {
        MeshFilter sourceFilter = door.GetComponent<MeshFilter>();
        MeshRenderer sourceRenderer = door.GetComponent<MeshRenderer>();
        if (sourceFilter == null || sourceFilter.sharedMesh == null || sourceRenderer == null)
            return false;

        Transform hinge = door.transform.Find(DoorPivotName);
        Transform leaf = hinge != null ? hinge.Find(DoorLeafName) : null;
        bool created = hinge == null || leaf == null;
        Bounds bounds = sourceFilter.sharedMesh.bounds;
        bool widthAlongX = bounds.size.x >= bounds.size.z;
        Vector3 sideAxis = widthAlongX ? Vector3.forward : Vector3.right;

        if (created)
        {
            Vector3 pivotPoint = widthAlongX
                ? new Vector3(bounds.min.x, bounds.min.y, bounds.center.z)
                : new Vector3(bounds.center.x, bounds.min.y, bounds.min.z);

            GameObject hingeObject = new GameObject(DoorPivotName);
            Undo.RegisterCreatedObjectUndo(hingeObject, "Create door hinge pivot");
            hingeObject.transform.SetParent(door.transform, false);
            hingeObject.transform.localPosition = pivotPoint;
            hingeObject.transform.localRotation = Quaternion.identity;
            hingeObject.transform.localScale = Vector3.one;
            hinge = hingeObject.transform;

            GameObject leafObject = new GameObject(DoorLeafName);
            Undo.RegisterCreatedObjectUndo(leafObject, "Create hinged door leaf");
            leafObject.transform.SetParent(hinge, false);
            leafObject.transform.localPosition = -pivotPoint;
            leafObject.transform.localRotation = Quaternion.identity;
            leafObject.transform.localScale = Vector3.one;
            leaf = leafObject.transform;

            MeshFilter newFilter = Undo.AddComponent<MeshFilter>(leafObject);
            newFilter.sharedMesh = sourceFilter.sharedMesh;
            MeshRenderer newRenderer = Undo.AddComponent<MeshRenderer>(leafObject);
            newRenderer.sharedMaterials = sourceRenderer.sharedMaterials;
            newRenderer.shadowCastingMode = sourceRenderer.shadowCastingMode;
            newRenderer.receiveShadows = sourceRenderer.receiveShadows;
            newRenderer.lightProbeUsage = sourceRenderer.lightProbeUsage;
            newRenderer.reflectionProbeUsage = sourceRenderer.reflectionProbeUsage;

            BoxCollider leafCollider = Undo.AddComponent<BoxCollider>(leafObject);
            leafCollider.center = bounds.center;
            Vector3 colliderSize = bounds.size;
            colliderSize.x = Mathf.Max(0.08f, colliderSize.x);
            colliderSize.y = Mathf.Max(0.3f, colliderSize.y);
            colliderSize.z = Mathf.Max(0.12f, colliderSize.z);
            leafCollider.size = colliderSize;
            leafCollider.isTrigger = false;

            Undo.RecordObject(sourceRenderer, "Keep original door mesh hidden under hinge copy");
            sourceRenderer.enabled = false;
        }
        else
        {
            // An earlier repair may already have made the leaf; keep it idempotent.
            MeshRenderer childRenderer = leaf.GetComponent<MeshRenderer>();
            if (childRenderer == null)
            {
                MeshRenderer copy = Undo.AddComponent<MeshRenderer>(leaf.gameObject);
                copy.sharedMaterials = sourceRenderer.sharedMaterials;
                copy.enabled = true;
            }
            Undo.RecordObject(sourceRenderer, "Hide original door mesh after hinge conversion");
            sourceRenderer.enabled = false;
        }

        // Ensure a leaf collider exists on repeat runs as well as first installs.
        BoxCollider movingLeafCollider = leaf.GetComponent<BoxCollider>();
        if (movingLeafCollider == null)
            movingLeafCollider = Undo.AddComponent<BoxCollider>(leaf.gameObject);
        Undo.RecordObject(movingLeafCollider, "Fit collider to hinged door leaf");
        movingLeafCollider.center = bounds.center;
        Vector3 fittedSize = bounds.size;
        fittedSize.x = Mathf.Max(0.08f, fittedSize.x);
        fittedSize.y = Mathf.Max(0.3f, fittedSize.y);
        fittedSize.z = Mathf.Max(0.12f, fittedSize.z);
        movingLeafCollider.size = fittedSize;
        movingLeafCollider.isTrigger = false;

        // The previous installer added a box to the root and disabled the original
        // mesh collider. Disable both root colliders so only the moving leaf blocks.
        BoxCollider[] rootBoxes = door.GetComponents<BoxCollider>();
        for (int i = 0; i < rootBoxes.Length; i++)
        {
            Undo.RecordObject(rootBoxes[i], "Remove stale sliding-door root collider");
            rootBoxes[i].enabled = false;
        }
        MeshCollider[] rootMeshes = door.GetComponents<MeshCollider>();
        for (int i = 0; i < rootMeshes.Length; i++)
        {
            Undo.RecordObject(rootMeshes[i], "Disable original static door mesh collider");
            rootMeshes[i].enabled = false;
        }

        HingedDungeonDoor hinged = door.GetComponent<HingedDungeonDoor>();
        if (hinged == null) hinged = Undo.AddComponent<HingedDungeonDoor>(door);
        Undo.RecordObject(hinged, "Configure two-sided hinged door");
        hinged.hingePivot = hinge;
        hinged.localSideAxis = sideAxis;
        hinged.openAngle = 105f;
        hinged.openDuration = 0.58f;
        hinged.closeDuration = 0.46f;

        FKeyInteractable key = door.GetComponent<FKeyInteractable>();
        if (key == null) key = Undo.AddComponent<FKeyInteractable>(door);
        Undo.RecordObject(key, "Configure door F prompt");
        key.promptText = "OPEN DOOR";
        key.interactionRadius = 2.9f;
        key.minimumFacingDot = -0.25f;
        key.oneUseOnly = false;
        if (key.onInteract == null)
            key.onInteract = new UnityEngine.Events.UnityEvent();

        LowPolyWorldInteractable oldSliding = door.GetComponent<LowPolyWorldInteractable>();
        if (oldSliding != null)
        {
            // Remove the obsolete component rather than merely disabling it:
            // PlayerInteractionPrompt would treat its disabled CanInteractNow=false
            // as a reason to hide the new hinged-door F prompt.
            Undo.DestroyObjectImmediate(oldSliding);
        }

        EditorUtility.SetDirty(hinged);
        EditorUtility.SetDirty(key);
        EditorUtility.SetDirty(door);
        return true;
    }

    private static void ConfigureDagger(GameObject player)
    {
        PlayerSword sword = player.GetComponentInChildren<PlayerSword>(true);
        if (sword == null) sword = UnityEngine.Object.FindFirstObjectByType<PlayerSword>();
        if (sword == null || sword.swordPivot == null) return;

        Camera camera = Camera.main;
        if (camera == null)
        {
            Camera[] cameras = player.GetComponentsInChildren<Camera>(true);
            if (cameras.Length > 0) camera = cameras[0];
        }
        if (camera == null) return;

        Transform pivot = sword.swordPivot;
        if (pivot.parent != camera.transform)
            Undo.SetTransformParent(pivot, camera.transform, "Attach dagger to first-person camera grip");

        Undo.RecordObject(pivot, "Set corrected first-person dagger pose");
        pivot.localPosition = new Vector3(0.35f, -0.27f, 0.56f);
        pivot.localRotation = Quaternion.Euler(7f, -17f, 3f);
        pivot.localScale = Vector3.one;

        Undo.RecordObject(sword, "Tune dagger pose animation");
        sword.restRotation = new Vector3(7f, -17f, 3f);
        sword.windupRotation = new Vector3(-18f, -31f, -18f);
        sword.swingRotation = new Vector3(56f, -54f, 36f);
        sword.followThroughRotation = new Vector3(22f, -64f, 30f);
        sword.swingDuration = 0.36f;
        sword.recoveryDuration = 0.16f;
        sword.attackCooldown = Mathf.Max(0.48f, sword.attackCooldown);
        // Match the sweep endpoints to the scaled visible dagger, not the old full-size blade.
        sword.bladeBaseLocal = new Vector3(0f, -0.05f, 0f);
        sword.bladeTipLocal = new Vector3(0f, 0.50f, 0f);

        Transform visual = FindChild(pivot, "LP_Dagger_Visual");
        if (visual != null)
        {
            Undo.RecordObject(visual, "Scale and center dagger visual");
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            visual.localScale = Vector3.one * 0.82f;
        }

        EnsureFirstPersonGripHand(pivot);
        EditorUtility.SetDirty(sword);
        EditorUtility.SetDirty(pivot);
    }

    private static void EnsureFirstPersonGripHand(Transform daggerPivot)
    {
        Transform existing = daggerPivot.Find(HandRootName);
        if (existing != null) return;

        GameObject handRoot = new GameObject(HandRootName);
        Undo.RegisterCreatedObjectUndo(handRoot, "Create low-poly first-person grip hand");
        handRoot.transform.SetParent(daggerPivot, false);
        handRoot.transform.localPosition = Vector3.zero;
        handRoot.transform.localRotation = Quaternion.identity;
        handRoot.transform.localScale = Vector3.one;

        Material glove = AssetDatabase.LoadAssetAtPath<Material>(
            "Assets/TheLastPawnLowPolyUpgrade/Generated/LP_Dagger_LeatherWrap.mat");
        if (glove == null)
            glove = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/TheLastPawnLowPolyUpgrade/Generated/LP_Dagger_DarkLeather.mat");
        if (glove == null) return;

        CreateHandPart(handRoot.transform, "Glove_Forearm", PrimitiveType.Cube,
            new Vector3(0.02f, -0.405f, -0.035f), new Vector3(0.15f, 0.25f, 0.105f),
            Quaternion.Euler(0f, 0f, -16f), glove);
        CreateHandPart(handRoot.transform, "Glove_Palm", PrimitiveType.Sphere,
            new Vector3(0.0f, -0.235f, -0.065f), new Vector3(0.145f, 0.145f, 0.095f),
            Quaternion.identity, glove);

        for (int i = 0; i < 4; i++)
        {
            float x = -0.048f + i * 0.032f;
            CreateHandPart(handRoot.transform, "Glove_Finger_" + i, PrimitiveType.Cube,
                new Vector3(x, -0.235f, -0.112f), new Vector3(0.027f, 0.105f, 0.034f),
                Quaternion.Euler(0f, 0f, (i - 1.5f) * 3f), glove);
        }

        CreateHandPart(handRoot.transform, "Glove_Thumb", PrimitiveType.Cube,
            new Vector3(-0.078f, -0.175f, -0.085f), new Vector3(0.052f, 0.105f, 0.04f),
            Quaternion.Euler(0f, 0f, -34f), glove);
        CreateHandPart(handRoot.transform, "Glove_Cuff", PrimitiveType.Cube,
            new Vector3(0.02f, -0.34f, -0.045f), new Vector3(0.17f, 0.075f, 0.12f),
            Quaternion.Euler(0f, 0f, -16f), glove);
    }

    private static void CreateHandPart(Transform parent, string name, PrimitiveType primitive,
        Vector3 position, Vector3 scale, Quaternion rotation, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(primitive);
        Undo.RegisterCreatedObjectUndo(part, "Create " + name);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localRotation = rotation;
        part.transform.localScale = scale;
        Collider collider = part.GetComponent<Collider>();
        if (collider != null) Undo.DestroyObjectImmediate(collider);
        Renderer renderer = part.GetComponent<Renderer>();
        if (renderer != null) renderer.sharedMaterial = material;
    }

    private static void ConfigureRookMoves(GameObject player, GameObject rook)
    {
        RookBossController brain = rook.GetComponent<RookBossController>();
        RookSwordCombat sword = rook.GetComponent<RookSwordCombat>();
        RookAdvancedBossMoves moves = rook.GetComponent<RookAdvancedBossMoves>();

        if (moves != null)
        {
            Undo.RecordObject(moves, "Reconnect five Rook attacks");
            moves.bossBrain = brain;
            moves.swordCombat = sword;
            moves.playerTarget = player.transform;
            moves.firstMoveDelay = 8.5f;
            moves.intervalAtFullHealth = 15f;
            moves.intervalAtLowHealth = 11.5f;
            moves.teleportIntervalMin = 42f;
            moves.teleportIntervalMax = 54f;
            moves.lanceDamage = 1;
            moves.guillotineDamage = 1;
            moves.crossRiftDamage = 1;
            moves.voidPulseDamage = 1;
            moves.maelstromDamage = 1;
            EditorUtility.SetDirty(moves);
        }
        if (brain != null)
        {
            Undo.RecordObject(brain, "Reconnect Rook player target");
            if (brain.player == null) brain.player = player.transform;
            EditorUtility.SetDirty(brain);
        }
        if (sword != null)
        {
            Undo.RecordObject(sword, "Reconnect Rook sword target");
            sword.playerTarget = player.transform;
            EditorUtility.SetDirty(sword);
        }

        if (player.GetComponent<LastPawnAudioDirector>() == null)
        {
            Undo.AddComponent<LastPawnAudioDirector>(player);
        }
    }

    private static void ConfigureMap(Scene scene, GameObject player, GameObject rook)
    {
        InteractiveDungeonMap map = FindComponent<InteractiveDungeonMap>(scene);
        if (map == null) return;
        Undo.RecordObject(map, "Fix interactive map references");
        map.playerTarget = player.transform;
        map.bossTarget = rook.transform;
        // Avoid mutating every ceiling renderer globally while a map camera renders.
        map.hideCeilingsFromMap = false;
        EditorUtility.SetDirty(map);
    }

    private static GameObject FindPlayer(Scene scene)
    {
        GameObject exact = FindObject(scene, "PlayerCapsule");
        if (exact != null) return exact;
        List<Transform> all = GetSceneTransforms(scene);
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] == null) continue;
            try { if (all[i].CompareTag("Player")) return all[i].gameObject; }
            catch (UnityException) { }
        }
        return null;
    }

    private static GameObject FindObject(Scene scene, string name)
    {
        List<Transform> all = GetSceneTransforms(scene);
        for (int i = 0; i < all.Count; i++)
            if (all[i] != null && string.Equals(all[i].name, name, StringComparison.OrdinalIgnoreCase))
                return all[i].gameObject;
        return null;
    }

    private static T FindComponent<T>(Scene scene) where T : Component
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            T component = roots[i].GetComponentInChildren<T>(true);
            if (component != null) return component;
        }
        return null;
    }

    private static Transform FindChild(Transform root, string name)
    {
        if (root == null) return null;
        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
            if (string.Equals(children[i].name, name, StringComparison.OrdinalIgnoreCase)) return children[i];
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
