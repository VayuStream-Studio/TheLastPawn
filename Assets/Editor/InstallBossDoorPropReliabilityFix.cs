#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Repairs the active Playground scene in an idempotent way:
/// - boss health bar fades after the Rook dies
/// - each Door_Middle receives a separate hinged leaf and a stationary prompt zone
/// - sunken freestanding props are raised to the nearest local walkable surface; stacked props are preserved
/// - existing prop colliders are preserved/enabled; missing ones get a BoxCollider
/// </summary>
public static class InstallBossDoorPropReliabilityFix
{
    private const string HingeName = "Door_Hinge_Pivot";
    private const string LeafName = "Door_Leaf_Mesh";
    private const string ZoneName = "Door_Interaction_Zone";

    [MenuItem("Tools/Last Pawn/Repair Boss Bar, Doors & Floor Props")]
    public static void Install()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            EditorUtility.DisplayDialog("Last Pawn Repair", "Open Playground.unity first. No changes were made.", "OK");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        Physics.SyncTransforms();
        int doorsConfigured = 0;
        int doorsAlignedToFrames = 0;
        int propsAligned = 0;
        int propsRaised = 0;
        int propsLowered = 0;
        int propsReactivated = 0;
        int collidersEnsured = 0;
        int doorsSkipped = 0;
        int moveDirectorConfigured = 0;
        int floorCollidersVerified = 0;
        int upperFloorTilesAdded = 0;
        int duplicateDodgePromptsRemoved = 0;
        bool rookSwordReferenceFound = false;
        float largestRaise = 0f;

        RookBossController boss = FindComponentInScene<RookBossController>(scene);
        Slider bossSlider = boss != null ? boss.healthBarUI : null;
        if (bossSlider == null)
            bossSlider = FindBossSlider(scene);

        if (boss != null && bossSlider != null)
        {
            Undo.RecordObject(boss, "Assign Rook Defeat Health Bar");
            boss.healthBarUI = bossSlider;
            CanvasGroup canvasGroup = bossSlider.GetComponent<CanvasGroup>();
            if (canvasGroup == null) canvasGroup = Undo.AddComponent<CanvasGroup>(bossSlider.gameObject);
            BossHealthBarDefeatFade fade = bossSlider.GetComponent<BossHealthBarDefeatFade>();
            if (fade == null) fade = Undo.AddComponent<BossHealthBarDefeatFade>(bossSlider.gameObject);
            Undo.RecordObject(canvasGroup, "Configure Rook Health Bar Canvas Group");
            canvasGroup.alpha = 1f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
            Undo.RecordObject(fade, "Configure Rook Health Bar Defeat Fade");
            fade.fadeDuration = 0.82f;
            EditorUtility.SetDirty(boss);
            EditorUtility.SetDirty(canvasGroup);
            EditorUtility.SetDirty(fade);
            PrefabUtility.RecordPrefabInstancePropertyModifications(boss);
            PrefabUtility.RecordPrefabInstancePropertyModifications(canvasGroup);
            PrefabUtility.RecordPrefabInstancePropertyModifications(fade);
        }

        Transform player = FindPlayerTransform(scene);
        if (player != null)
        {
            LastPawnAudioDirector audioDirector = player.GetComponent<LastPawnAudioDirector>();
            if (audioDirector == null)
                audioDirector = Undo.AddComponent<LastPawnAudioDirector>(player.gameObject);
            EditorUtility.SetDirty(audioDirector);
            PrefabUtility.RecordPrefabInstancePropertyModifications(audioDirector);

            PlayerInteractionPrompt prompt = player.GetComponent<PlayerInteractionPrompt>();
            if (prompt == null) prompt = Undo.AddComponent<PlayerInteractionPrompt>(player.gameObject);
            Undo.RecordObject(prompt, "Configure Reliable Player Interaction Prompt");
            prompt.scanRadius = 4.35f;
            prompt.scanInterval = 0.07f;
            if (Camera.main != null) prompt.viewTransform = Camera.main.transform;
            EditorUtility.SetDirty(prompt);
            PrefabUtility.RecordPrefabInstancePropertyModifications(prompt);

            PlayerStaminaDash stamina = player.GetComponent<PlayerStaminaDash>();
            if (stamina == null) stamina = Undo.AddComponent<PlayerStaminaDash>(player.gameObject);
            if (Camera.main != null) stamina.viewTransform = Camera.main.transform;
            EditorUtility.SetDirty(stamina);
            PrefabUtility.RecordPrefabInstancePropertyModifications(stamina);

            RookFirstAttackDodgeHint[] hints = player.GetComponents<RookFirstAttackDodgeHint>();
            RookFirstAttackDodgeHint hint = hints.Length > 0 ? hints[0] : Undo.AddComponent<RookFirstAttackDodgeHint>(player.gameObject);
            for (int i = 1; i < hints.Length; i++)
                if (hints[i] != null) Undo.DestroyObjectImmediate(hints[i]);
            EditorUtility.SetDirty(hint);
            PrefabUtility.RecordPrefabInstancePropertyModifications(hint);
        }

        if (boss != null && player != null)
        {
            Undo.RecordObject(boss, "Reconnect Rook Player Reference");
            boss.player = player;
            EditorUtility.SetDirty(boss);
            PrefabUtility.RecordPrefabInstancePropertyModifications(boss);

            RookArenaIntro intro = boss.GetComponent<RookArenaIntro>();
            if (intro == null) intro = Undo.AddComponent<RookArenaIntro>(boss.gameObject);
            Undo.RecordObject(intro, "Configure Rook Arena Intro");
            intro.boss = boss;
            intro.player = player;
            intro.cameraMoveDuration = 0.72f;
            intro.riseDuration = 0.52f;
            intro.returnDuration = 0.72f;
            intro.triggerRadius = 8.0f;
            intro.cameraDistance = 3.8f;
            intro.lowAngleHeight = 0.92f;
            intro.cinematicFov = 47f;
            intro.riseAmount = 0.22f;
            EditorUtility.SetDirty(intro);
            PrefabUtility.RecordPrefabInstancePropertyModifications(intro);

            RookSwordCombat swordCombat = boss.GetComponent<RookSwordCombat>();
            if (swordCombat != null)
            {
                Undo.RecordObject(swordCombat, "Reconnect Rook Sword Combat References");
                swordCombat.playerTarget = player;
                Transform sword = FindChildByName(boss.transform, "ModelSword005");
                if (sword != null) swordCombat.swordTransform = sword;
                rookSwordReferenceFound = swordCombat.swordTransform != null;
                EditorUtility.SetDirty(swordCombat);
                PrefabUtility.RecordPrefabInstancePropertyModifications(swordCombat);
            }

            RookAdvancedBossMoves moves = boss.GetComponent<RookAdvancedBossMoves>();
            if (moves == null) moves = Undo.AddComponent<RookAdvancedBossMoves>(boss.gameObject);
            Undo.RecordObject(moves, "Configure Five-Move Rook Attack Director");
            moves.bossBrain = boss;
            moves.swordCombat = swordCombat;
            moves.playerTarget = player;
            moves.firstMoveDelay = 7f;
            moves.intervalAtFullHealth = 8.5f;
            moves.intervalAtLowHealth = 6.5f;
            moves.enabled = true;
            EditorUtility.SetDirty(moves);
            PrefabUtility.RecordPrefabInstancePropertyModifications(moves);
            moveDirectorConfigured = 1;
        }

        upperFloorTilesAdded = EnsureUpperFloorPlatform(scene);
        List<Transform> all = GetAllTransforms(scene);
        duplicateDodgePromptsRemoved = RemoveLegacyDodgePrompt(all);
        floorCollidersVerified = EnsureFloorCollision(all);
        for (int i = 0; i < all.Count; i++)
        {
            Transform t = all[i];
            if (t == null || !t.gameObject.scene.IsValid()) continue;
            if (!t.name.StartsWith("Door_Middle", StringComparison.OrdinalIgnoreCase)) continue;

            if (ConfigureDoor(t, out bool frameAligned))
            {
                doorsConfigured++;
                if (frameAligned) doorsAlignedToFrames++;
            }
            else doorsSkipped++;
        }

        for (int i = 0; i < all.Count; i++)
        {
            Transform t = all[i];
            if (t == null || !IsFloorPropName(t.name)) continue;
            if (HasFloorPropAncestor(t)) continue;

            if (EnsurePropVisible(t)) propsReactivated++;
            if (EnsurePropCollider(t)) collidersEnsured++;
            if (AlignPropToNearestFloor(t, out float adjustment))
            {
                propsAligned++;
                if (adjustment > 0f) propsRaised++;
                else if (adjustment < 0f) propsLowered++;
                largestRaise = Mathf.Max(largestRaise, Mathf.Abs(adjustment));
            }
        }

        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();

        string barStatus = boss != null && bossSlider != null
            ? "Rook defeat fade configured"
            : "WARNING: Rook or BossHealthBar Slider was not found";
        string audit = BuildFloorAndDoorAudit(scene, player);
        string report =
            "Repair completed in the active scene. Review the audit file for exact world-space bounds.\n\n" +
            "Doors configured: " + doorsConfigured + "\n" +
            "Door rotations corrected to nearest Wall_DoorStand: " + doorsAlignedToFrames + "\n" +
            "Doors skipped (mesh not on named root): " + doorsSkipped + "\n" +
            "Props made visible: " + propsReactivated + "\n" +
            "Sunken props raised to nearest local floor (0.003–2.75 m): " + propsAligned + "\n" +
            "  raised: " + propsRaised + " | lowered: " + propsLowered + "\n" +
            "Missing prop colliders added: " + collidersEnsured + "\n" +
            "Upper floor tiles added/reused: " + upperFloorTilesAdded + "\n" +
            "Floor colliders verified/enabled: " + floorCollidersVerified + "\n" +
            "Legacy duplicate DodgePromptText objects removed: " + duplicateDodgePromptsRemoved + "\n" +
            "Largest prop correction: " + largestRaise.ToString("0.000", CultureInfo.InvariantCulture) + " world units\n" +
            "Rook sword reference found: " + (rookSwordReferenceFound ? "Yes" : "No") + "\n" +
            "Rook intro component: " + (boss != null && boss.GetComponent<RookArenaIntro>() != null ? "Configured (starts at 8m entry radius)" : "WARNING: missing") + "\n" +
            "Rook dodge hint: " + (player != null && player.GetComponent<RookFirstAttackDodgeHint>() != null ? "Single runtime hint configured" : "WARNING: missing") + "\n" +
            barStatus + "\n\n" +
            "AUDIT: Assets/LastPawn_Repair_Audit.txt\n" +
            "Save the scene (Ctrl+S), then test each door from both sides and approach Rook to trigger the intro.";
        string auditPath = "Assets/LastPawn_Repair_Audit.txt";
        File.WriteAllText(auditPath, audit, Encoding.UTF8);
        AssetDatabase.Refresh();
        Debug.Log("[TheLastPawn] Repair audit written to " + auditPath + "\n" + audit);
        EditorUtility.DisplayDialog("Last Pawn Repair Complete", report, "OK");
    }

    private static bool AlignDoorRotationToNearestFrame(Transform doorRoot)
    {
        if (doorRoot == null) return false;

        Transform bestFrame = null;
        float bestScore = float.PositiveInfinity;
        Transform[] candidates = doorRoot.root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < candidates.Length; i++)
        {
            Transform candidate = candidates[i];
            if (candidate == null || !candidate.name.StartsWith("Wall_DoorStand", StringComparison.OrdinalIgnoreCase))
                continue;

            Vector3 delta = candidate.position - doorRoot.position;
            float vertical = Mathf.Abs(delta.y);
            float planar = new Vector2(delta.x, delta.z).magnitude;
            // A frame is a strong match only when it is on the same storey and
            // within the doorway's expected one-to-two metre offset.
            if (vertical > 0.75f || planar > 3.5f) continue;
            float score = planar + vertical * 2.5f;
            if (score < bestScore)
            {
                bestScore = score;
                bestFrame = candidate;
            }
        }

        if (bestFrame == null)
        {
            Debug.LogWarning("[TheLastPawn] No nearby Wall_DoorStand found for " + doorRoot.name + "; keeping its current rotation.");
            return false;
        }

        float currentYaw = Mathf.DeltaAngle(0f, doorRoot.eulerAngles.y);
        float frameYaw = Mathf.DeltaAngle(0f, bestFrame.eulerAngles.y);
        float difference = Mathf.Abs(Mathf.DeltaAngle(currentYaw, frameYaw));
        if (difference <= 2f) return false;

        Undo.RecordObject(doorRoot, "Align Door Leaf With Its Door Frame");
        // Preserve the placed doorway position and scale. Only correct the
        // mismatched yaw; the prefab's hinge-edge offset already lines up with
        // the Wall_DoorStand jamb in the recovered Playground scene.
        doorRoot.rotation = Quaternion.Euler(0f, bestFrame.eulerAngles.y, 0f);
        EditorUtility.SetDirty(doorRoot);
        PrefabUtility.RecordPrefabInstancePropertyModifications(doorRoot);
        Debug.Log("[TheLastPawn] Aligned " + doorRoot.name + " yaw " + currentYaw.ToString("0.0") +
                  "° to nearest " + bestFrame.name + " yaw " + frameYaw.ToString("0.0") + "°; world position unchanged.");
        return true;
    }

    private static bool ConfigureDoor(Transform doorRoot, out bool frameAligned)
    {
        frameAligned = AlignDoorRotationToNearestFrame(doorRoot);
        MeshFilter sourceFilter = doorRoot.GetComponent<MeshFilter>();
        MeshRenderer sourceRenderer = doorRoot.GetComponent<MeshRenderer>();
        if (sourceFilter == null || sourceRenderer == null || sourceFilter.sharedMesh == null)
            return false;

        Undo.RegisterFullObjectHierarchyUndo(doorRoot.gameObject, "Repair Hinged Dungeon Door");
        Mesh mesh = sourceFilter.sharedMesh;
        Bounds bounds = mesh.bounds;
        bool widthAlongX = bounds.size.x >= bounds.size.z;
        float hingeCoordinate = widthAlongX ? bounds.min.x : bounds.min.z;
        // Pivot at the actual lower hinge line, not the mesh vertical centre.
        // The old centre-Y pivot made doors rotate through their own centre.
        Vector3 hingeLocal = widthAlongX
            ? new Vector3(hingeCoordinate, bounds.min.y, bounds.center.z)
            : new Vector3(bounds.center.x, bounds.min.y, hingeCoordinate);

        Transform hinge = FindOrCreateChild(doorRoot, HingeName);
        hinge.localPosition = hingeLocal;
        hinge.localRotation = Quaternion.identity;
        hinge.localScale = Vector3.one;
        EditorUtility.SetDirty(hinge);

        Transform leaf = FindOrCreateChild(hinge, LeafName);
        leaf.localPosition = -hingeLocal;
        leaf.localRotation = Quaternion.identity;
        leaf.localScale = Vector3.one;

        MeshFilter leafFilter = leaf.GetComponent<MeshFilter>();
        if (leafFilter == null) leafFilter = Undo.AddComponent<MeshFilter>(leaf.gameObject);
        leafFilter.sharedMesh = mesh;

        MeshRenderer leafRenderer = leaf.GetComponent<MeshRenderer>();
        if (leafRenderer == null) leafRenderer = Undo.AddComponent<MeshRenderer>(leaf.gameObject);
        leafRenderer.sharedMaterials = sourceRenderer.sharedMaterials;
        leafRenderer.shadowCastingMode = sourceRenderer.shadowCastingMode;
        leafRenderer.receiveShadows = sourceRenderer.receiveShadows;
        leafRenderer.lightProbeUsage = sourceRenderer.lightProbeUsage;
        leafRenderer.reflectionProbeUsage = sourceRenderer.reflectionProbeUsage;
        leafRenderer.enabled = true;

        // A single moving box collider follows the visible leaf. The original static
        // MeshCollider is disabled so it cannot keep blocking the doorway after opening.
        BoxCollider leafCollider = leaf.GetComponent<BoxCollider>();
        if (leafCollider == null) leafCollider = Undo.AddComponent<BoxCollider>(leaf.gameObject);
        Undo.RecordObject(leafCollider, "Fit Moving Door Leaf Collider");
        leafCollider.center = bounds.center;
        leafCollider.size = new Vector3(
            Mathf.Max(0.08f, bounds.size.x),
            Mathf.Max(0.1f, bounds.size.y),
            Mathf.Max(0.08f, bounds.size.z));
        leafCollider.isTrigger = false;
        leafCollider.enabled = true;

        // Give the animated leaf a kinematic body. A moving door collider left
        // as a static MeshCollider can lag the physics broadphase while rotating.
        // The body lives on the hinge so the child leaf collider rotates as a
        // compound shape around the actual bottom hinge line.
        Rigidbody hingeBody = hinge.GetComponent<Rigidbody>();
        if (hingeBody == null) hingeBody = Undo.AddComponent<Rigidbody>(hinge.gameObject);
        Undo.RecordObject(hingeBody, "Configure Kinematic Door Hinge Body");
        hingeBody.isKinematic = true;
        hingeBody.useGravity = false;
        hingeBody.detectCollisions = true;
        hingeBody.interpolation = RigidbodyInterpolation.Interpolate;
        hingeBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        sourceRenderer.enabled = false;
        MeshCollider sourceMeshCollider = doorRoot.GetComponent<MeshCollider>();
        if (sourceMeshCollider != null) sourceMeshCollider.enabled = false;
        BoxCollider oldRootBox = doorRoot.GetComponent<BoxCollider>();
        if (oldRootBox != null) oldRootBox.enabled = false;

        LowPolyWorldInteractable previousSlidingAction = doorRoot.GetComponent<LowPolyWorldInteractable>();
        if (previousSlidingAction != null)
            Undo.DestroyObjectImmediate(previousSlidingAction);

        FKeyInteractable interactable = doorRoot.GetComponent<FKeyInteractable>();
        if (interactable == null) interactable = Undo.AddComponent<FKeyInteractable>(doorRoot.gameObject);
        Undo.RecordObject(interactable, "Configure Door F Interaction");
        interactable.promptText = "OPEN DOOR";
        interactable.interactionRadius = 4.35f;
        interactable.minimumFacingDot = -1f; // works from both sides
        interactable.oneUseOnly = false;
        // Discard stale serialized callbacks from the previous sliding-door setup.
        // HingedDungeonDoor will register its single listener in Awake/OnEnable.
        interactable.onInteract = new UnityEngine.Events.UnityEvent();

        Transform zone = FindOrCreateChild(doorRoot, ZoneName);
        zone.localPosition = Vector3.zero;
        zone.localRotation = Quaternion.identity;
        zone.localScale = Vector3.one;
        BoxCollider zoneCollider = zone.GetComponent<BoxCollider>();
        if (zoneCollider == null) zoneCollider = Undo.AddComponent<BoxCollider>(zone.gameObject);
        Undo.RecordObject(zoneCollider, "Fit Door Interaction Zone");
        Vector3 zoneSize = bounds.size;
        if (widthAlongX)
        {
            zoneSize.x = Mathf.Max(zoneSize.x + 0.9f, 1.4f);
            zoneSize.z = Mathf.Max(zoneSize.z + 3.0f, 3.0f);
        }
        else
        {
            zoneSize.z = Mathf.Max(zoneSize.z + 0.9f, 1.4f);
            zoneSize.x = Mathf.Max(zoneSize.x + 3.0f, 3.0f);
        }
        zoneSize.y = Mathf.Max(zoneSize.y + 1.2f, 2.5f);
        zoneCollider.center = bounds.center;
        zoneCollider.size = zoneSize;
        zoneCollider.isTrigger = true;
        zoneCollider.enabled = true;

        HingedDungeonDoor door = doorRoot.GetComponent<HingedDungeonDoor>();
        if (door == null) door = Undo.AddComponent<HingedDungeonDoor>(doorRoot.gameObject);
        Undo.RecordObject(door, "Configure Hinged Door");
        door.hingePivot = hinge;
        door.interaction = interactable;
        door.localSideAxis = widthAlongX ? Vector3.forward : Vector3.right;
        door.sideSwingSign = widthAlongX ? 1f : -1f;
        door.openAngle = 102f;
        door.openDuration = 0.72f;
        door.closeDuration = 0.58f;

        EditorUtility.SetDirty(sourceRenderer);
        EditorUtility.SetDirty(leafFilter);
        EditorUtility.SetDirty(leafRenderer);
        EditorUtility.SetDirty(leafCollider);
        EditorUtility.SetDirty(hingeBody);
        EditorUtility.SetDirty(zoneCollider);
        EditorUtility.SetDirty(interactable);
        EditorUtility.SetDirty(door);
        PrefabUtility.RecordPrefabInstancePropertyModifications(doorRoot);
        PrefabUtility.RecordPrefabInstancePropertyModifications(sourceRenderer);
        PrefabUtility.RecordPrefabInstancePropertyModifications(leafFilter);
        PrefabUtility.RecordPrefabInstancePropertyModifications(leafRenderer);
        PrefabUtility.RecordPrefabInstancePropertyModifications(leafCollider);
        PrefabUtility.RecordPrefabInstancePropertyModifications(hingeBody);
        PrefabUtility.RecordPrefabInstancePropertyModifications(zoneCollider);
        PrefabUtility.RecordPrefabInstancePropertyModifications(interactable);
        PrefabUtility.RecordPrefabInstancePropertyModifications(door);
        return true;
    }

    private static Transform FindOrCreateChild(Transform parent, string childName)
    {
        Transform child = parent.Find(childName);
        if (child != null) return child;

        GameObject go = new GameObject(childName);
        Undo.RegisterCreatedObjectUndo(go, "Create " + childName);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static bool EnsurePropVisible(Transform prop)
    {
        bool changed = false;
        if (!prop.gameObject.activeSelf)
        {
            Undo.RecordObject(prop.gameObject, "Restore Visible Floor Prop");
            prop.gameObject.SetActive(true);
            EditorUtility.SetDirty(prop.gameObject);
            changed = true;
        }

        Renderer[] renderers = prop.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null || renderers[i].enabled) continue;
            Undo.RecordObject(renderers[i], "Restore Floor Prop Renderer");
            renderers[i].enabled = true;
            EditorUtility.SetDirty(renderers[i]);
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderers[i]);
            changed = true;
        }

        if (changed)
            PrefabUtility.RecordPrefabInstancePropertyModifications(prop);
        return changed;
    }

    private static int EnsureUpperFloorPlatform(Scene scene)
    {
        Transform environment = null;
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Transform[] descendants = roots[i].GetComponentsInChildren<Transform>(true);
            for (int j = 0; j < descendants.Length; j++)
            {
                if (descendants[j] != null && string.Equals(descendants[j].name, "Environment", StringComparison.OrdinalIgnoreCase))
                { environment = descendants[j]; break; }
            }
            if (environment != null) break;
        }
        if (environment == null)
        {
            Debug.LogWarning("[TheLastPawn] Environment root not found; no upper floor tiles were created.");
            return 0;
        }

        const string prefabPath = "Assets/Gridness Studios/Elementary Dungeon Pack Lite/Prefabs/Floor_Flat.prefab";
        GameObject floorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (floorPrefab == null)
        {
            Debug.LogWarning("[TheLastPawn] Floor_Flat prefab not found at " + prefabPath + "; upper floor not created.");
            return 0;
        }

        // The upper room is bounded by the upper Wall_Chiseled rows around
        // z=18.761 and z=28.261. The upper Door_Middle base is at local Y=4.467.
        // Match the proven lower-floor relationship: Floor_Flat local base is
        // 0.26 below a door sill. Its mesh top therefore meets the upper sill
        // with the same ~6 mm clearance as the lower floor.
        Vector3[] positions =
        {
            new Vector3(6.237757f, 4.207f, 18.761173f),
            new Vector3(6.237757f, 4.207f, 28.261173f)
        };
        string[] names = { "Floor_Flat_Upper_A", "Floor_Flat_Upper_B" };
        int ready = 0;
        for (int i = 0; i < positions.Length; i++)
        {
            Transform existing = environment.Find(names[i]);
            if (existing == null && HasExistingWalkableFloorAt(scene, environment, positions[i], floorPrefab))
            {
                ready++;
                continue;
            }
            if (existing == null)
            {
                GameObject instance = PrefabUtility.InstantiatePrefab(floorPrefab, environment) as GameObject;
                if (instance == null) continue;
                Undo.RegisterCreatedObjectUndo(instance, "Create Upper Dungeon Floor Tile");
                instance.name = names[i];
                existing = instance.transform;
            }
            Undo.RecordObject(existing, "Align Upper Dungeon Floor Tile");
            existing.localPosition = positions[i];
            existing.localRotation = Quaternion.identity;
            existing.localScale = new Vector3(2f, 1f, 2f);
            EditorUtility.SetDirty(existing);
            PrefabUtility.RecordPrefabInstancePropertyModifications(existing);
            ready++;
        }
        return ready;
    }

    private static bool HasExistingWalkableFloorAt(Scene scene, Transform environment, Vector3 localTilePosition, GameObject floorPrefab)
    {
        if (environment == null || floorPrefab == null) return false;
        MeshFilter filter = floorPrefab.GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh == null) return false;

        float expectedTop = environment.TransformPoint(
            localTilePosition + Vector3.up * filter.sharedMesh.bounds.max.y).y;
        Vector3 sample = environment.TransformPoint(localTilePosition +
            new Vector3(0f, filter.sharedMesh.bounds.max.y - 0.025f, 0f));
        List<Transform> transforms = GetAllTransforms(scene);
        for (int i = 0; i < transforms.Count; i++)
        {
            Transform candidate = transforms[i];
            if (candidate == null || !IsWalkableFloorName(candidate.name)) continue;
            Collider[] colliders = candidate.GetComponents<Collider>();
            for (int c = 0; c < colliders.Length; c++)
            {
                Collider col = colliders[c];
                if (col == null || !col.enabled || col.isTrigger) continue;
                if (Mathf.Abs(col.bounds.max.y - expectedTop) > 0.12f) continue;
                if (col.bounds.Contains(sample)) return true;
            }
        }
        return false;
    }

    private static int RemoveLegacyDodgePrompt(List<Transform> all)
    {
        int removed = 0;
        for (int i = all.Count - 1; i >= 0; i--)
        {
            Transform t = all[i];
            if (t == null || !string.Equals(t.name, "DodgePromptText", StringComparison.OrdinalIgnoreCase)) continue;
            Undo.DestroyObjectImmediate(t.gameObject);
            removed++;
        }
        return removed;
    }

    private static int EnsureFloorCollision(List<Transform> all)
    {
        int verified = 0;
        for (int i = 0; i < all.Count; i++)
        {
            Transform t = all[i];
            if (t == null || !IsWalkableFloorName(t.name)) continue;
            Collider[] colliders = t.GetComponents<Collider>();
            bool hasSolid = false;
            for (int c = 0; c < colliders.Length; c++)
            {
                Collider col = colliders[c];
                if (col == null) continue;
                Undo.RecordObject(col, "Ensure Solid Walkable Floor Collider");
                if (!col.enabled) col.enabled = true;
                if (col.isTrigger) col.isTrigger = false;
                hasSolid = true;
                EditorUtility.SetDirty(col);
                PrefabUtility.RecordPrefabInstancePropertyModifications(col);
                verified++;
            }
            if (!hasSolid)
            {
                MeshFilter filter = t.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null)
                {
                    MeshCollider meshCollider = Undo.AddComponent<MeshCollider>(t.gameObject);
                    meshCollider.sharedMesh = filter.sharedMesh;
                    meshCollider.convex = false;
                    meshCollider.isTrigger = false;
                    meshCollider.enabled = true;
                    EditorUtility.SetDirty(meshCollider);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(meshCollider);
                    verified++;
                }
            }
        }
        return verified;
    }

    private static string BuildFloorAndDoorAudit(Scene scene, Transform player)
    {
        List<Transform> all = GetAllTransforms(scene);
        StringBuilder report = new StringBuilder(4096);
        report.AppendLine("THE LAST PAWN — FLOOR / DOOR COLLISION AUDIT");
        report.AppendLine("Scene: " + scene.path);
        report.AppendLine("Generated: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        report.AppendLine();

        float lowerFloorTop = float.NaN;
        float upperFlatFloorTop = float.NaN;
        report.AppendLine("WALKABLE FLOOR COLLIDERS (world-space bounds):");
        for (int i = 0; i < all.Count; i++)
        {
            Transform t = all[i];
            if (t == null || !LooksLikeFloor(t.name)) continue;
            Collider[] colliders = t.GetComponents<Collider>();
            for (int c = 0; c < colliders.Length; c++)
            {
                Collider col = colliders[c];
                if (col == null) continue;
                report.Append("  ").Append(t.name).Append(" / ").Append(col.GetType().Name)
                    .Append("  minY=").Append(col.bounds.min.y.ToString("0.000000", CultureInfo.InvariantCulture))
                    .Append("  maxY=").Append(col.bounds.max.y.ToString("0.000000", CultureInfo.InvariantCulture))
                    .Append("  enabled=").Append(col.enabled)
                    .Append("  trigger=").Append(col.isTrigger)
                    .Append("  layer=").Append(LayerMask.LayerToName(col.gameObject.layer)).AppendLine();
                if (t.name.IndexOf("Floor_Flat", StringComparison.OrdinalIgnoreCase) >= 0 && col.enabled && !col.isTrigger)
                    lowerFloorTop = float.IsNaN(lowerFloorTop) ? col.bounds.max.y : Mathf.Min(lowerFloorTop, col.bounds.max.y);
            }
        }
        if (float.IsNaN(lowerFloorTop)) report.AppendLine("  No solid object named Floor_Flat was found in the active scene.");
        else report.AppendLine("LOWER FLAT FLOOR TOP (minimum solid Floor_Flat bounds.max.y): " + lowerFloorTop.ToString("0.000000", CultureInfo.InvariantCulture));

        report.AppendLine();
        report.AppendLine("FLOOR MESH GEOMETRY / TRANSFORMS:");
        for (int i = 0; i < all.Count; i++)
        {
            Transform t = all[i];
            if (t == null || t.name.IndexOf("Floor_Flat", StringComparison.OrdinalIgnoreCase) < 0) continue;
            MeshFilter meshFilter = t.GetComponent<MeshFilter>();
            if (meshFilter == null || meshFilter.sharedMesh == null) continue;
            Bounds meshBounds = meshFilter.sharedMesh.bounds;
            float meshTopWorld = t.TransformPoint(new Vector3(0f, meshBounds.max.y, 0f)).y;
            report.Append("  ").Append(t.name)
                .Append(" localPosY=").Append(t.localPosition.y.ToString("0.000000", CultureInfo.InvariantCulture))
                .Append(" localScaleY=").Append(t.localScale.y.ToString("0.000000", CultureInfo.InvariantCulture))
                .Append(" meshLocalY=[").Append(meshBounds.min.y.ToString("0.000000", CultureInfo.InvariantCulture))
                .Append(", ").Append(meshBounds.max.y.ToString("0.000000", CultureInfo.InvariantCulture)).Append("]")
                .Append(" transformedMeshTopY=").Append(meshTopWorld.ToString("0.000000", CultureInfo.InvariantCulture))
                .AppendLine();
        }

        report.AppendLine();
        report.AppendLine("UPPER FLAT FLOOR CHECK:");
        for (int i = 0; i < all.Count; i++)
        {
            Transform t = all[i];
            if (t == null || !LooksLikeFloor(t.name) || t.name.IndexOf("Stair", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            Collider[] colliders = t.GetComponents<Collider>();
            for (int c = 0; c < colliders.Length; c++)
            {
                Collider col = colliders[c];
                if (col == null || !col.enabled || col.isTrigger || float.IsNaN(lowerFloorTop)) continue;
                if (col.bounds.min.y > lowerFloorTop + 1.0f)
                    upperFlatFloorTop = float.IsNaN(upperFlatFloorTop) ? col.bounds.max.y : Mathf.Max(upperFlatFloorTop, col.bounds.max.y);
            }
        }
        if (float.IsNaN(upperFlatFloorTop))
            report.AppendLine("No separate solid upper-level flat-floor collider with an explicit floor/ground/walkable name was found. Do not substitute the staircase top for an upper landing.");
        else
            report.AppendLine("UPPER FLAT FLOOR TOP (highest matching solid collider above lower level): " + upperFlatFloorTop.ToString("0.000000", CultureInfo.InvariantCulture));

        report.AppendLine();
        report.AppendLine("STAIR COLLIDERS (bounds top is stair geometry, not automatically an upper floor):");
        bool stairFound = false;
        for (int i = 0; i < all.Count; i++)
        {
            Transform t = all[i];
            if (t == null || t.name.IndexOf("Stair", StringComparison.OrdinalIgnoreCase) < 0) continue;
            Collider[] cols = t.GetComponents<Collider>();
            for (int c = 0; c < cols.Length; c++)
            {
                Collider col = cols[c];
                if (col == null) continue;
                stairFound = true;
                report.Append("  ").Append(t.name).Append(" maxY=").Append(col.bounds.max.y.ToString("0.000000", CultureInfo.InvariantCulture))
                    .Append(" enabled=").Append(col.enabled).Append(" trigger=").Append(col.isTrigger).AppendLine();
            }
        }
        if (!stairFound) report.AppendLine("  No stair collider found by name.");

        report.AppendLine();
        report.AppendLine("FREESTANDING FLOOR PROP BOUNDS AFTER ALIGNMENT:");
        for (int i = 0; i < all.Count; i++)
        {
            Transform t = all[i];
            if (t == null || !IsFloorPropName(t.name) || HasFloorPropAncestor(t)) continue;
            Renderer[] propRenderers = t.GetComponentsInChildren<Renderer>(true);
            if (propRenderers == null || propRenderers.Length == 0) continue;
            bool haveBounds = false;
            Bounds propBounds = new Bounds(t.position, Vector3.zero);
            for (int r = 0; r < propRenderers.Length; r++)
            {
                if (propRenderers[r] == null || !propRenderers[r].enabled) continue;
                if (!haveBounds) { propBounds = propRenderers[r].bounds; haveBounds = true; }
                else propBounds.Encapsulate(propRenderers[r].bounds);
            }
            if (!haveBounds) continue;
            Collider[] propColliders = t.GetComponentsInChildren<Collider>(true);
            int solidCount = 0;
            for (int c = 0; c < propColliders.Length; c++)
                if (propColliders[c] != null && propColliders[c].enabled && !propColliders[c].isTrigger) solidCount++;
            report.Append("  ").Append(t.name)
                .Append(" rendererMinY=").Append(propBounds.min.y.ToString("0.000000", CultureInfo.InvariantCulture))
                .Append(" rendererMaxY=").Append(propBounds.max.y.ToString("0.000000", CultureInfo.InvariantCulture))
                .Append(" solidColliders=").Append(solidCount).AppendLine();
        }

        report.AppendLine();
        report.AppendLine("DOOR HINGE AUDIT:");
        for (int i = 0; i < all.Count; i++)
        {
            Transform t = all[i];
            if (t == null || !t.name.StartsWith("Door_Middle", StringComparison.OrdinalIgnoreCase)) continue;
            HingedDungeonDoor door = t.GetComponent<HingedDungeonDoor>();
            if (door == null || door.hingePivot == null)
            {
                report.Append("  ").Append(t.name).Append(" at ").Append(t.position.ToString("F3", CultureInfo.InvariantCulture)).AppendLine(" — NOT CONFIGURED");
                continue;
            }
            MeshFilter mf = t.GetComponent<MeshFilter>();
            float meshBottomLocalY = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds.min.y : float.NaN;
            report.Append("  ").Append(t.name)
                .Append(" rootWorld=").Append(t.position.ToString("F3", CultureInfo.InvariantCulture))
                .Append(" hingeLocal=").Append(door.hingePivot.localPosition.ToString("F3", CultureInfo.InvariantCulture))
                .Append(" meshBottomLocalY=").Append(meshBottomLocalY.ToString("0.000000", CultureInfo.InvariantCulture))
                .Append(" hingeMatchesMeshBottom=").Append(Mathf.Abs(door.hingePivot.localPosition.y - meshBottomLocalY) < 0.003f ? "YES" : "NO")
                .Append(" interaction=").Append(door.interaction != null ? "FKeyInteractable" : "MISSING")
                .Append(" zone=").Append(t.Find("Door_Interaction_Zone") != null ? "present" : "MISSING")
                .AppendLine();
        }

        report.AppendLine();
        report.AppendLine("DUPLICATE DODGE UI:");
        report.AppendLine("Legacy scene object DodgePromptText removed by installer; only RookFirstAttackDodgeHint creates the combat dodge HUD. PlayerInteractionPrompt suppresses interaction UI during active combat.");
        report.AppendLine();
        if (player != null)
        {
            int playerLayer = player.gameObject.layer;
            report.AppendLine("PLAYER COLLISION MATRIX CHECK:");
            bool anyIgnored = false;
            for (int i = 0; i < all.Count; i++)
            {
                Transform t = all[i];
                if (t == null || !LooksLikeFloor(t.name)) continue;
                int layer = t.gameObject.layer;
                if (Physics.GetIgnoreLayerCollision(playerLayer, layer))
                {
                    anyIgnored = true;
                    report.AppendLine("  WARNING: Player layer '" + LayerMask.LayerToName(playerLayer) + "' ignores floor layer '" + LayerMask.LayerToName(layer) + "'.");
                }
            }
            if (!anyIgnored) report.AppendLine("  No ignored player/floor layer pair found among named floor objects.");
        }
        report.AppendLine();
        report.AppendLine("Expected geometry from supplied Playground source (world transform includes Environment Y scale=1.3121): Floor_Flat mesh local Y max=0.252462. Lower tile local Y=-0.25999975 predicts world top=-1.272890. Upper tile local Y=4.207 predicts world top=4.588260. Actual collider bounds above take precedence if the active scene differs.");
        report.AppendLine("Note: This is a scene-file/runtime Editor audit at installation time. Enter Play Mode and walk every floor edge, stair tread and door approach to validate contact behaviour.");
        return report.ToString();
    }

    private static bool AlignPropToNearestFloor(Transform prop, out float signedAdjustment)
    {
        signedAdjustment = 0f;
        Renderer[] renderers = prop.GetComponentsInChildren<Renderer>(true);
        if (renderers == null || renderers.Length == 0) return false;

        bool haveBounds = false;
        Bounds worldBounds = new Bounds(prop.position, Vector3.zero);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null || !renderers[i].enabled) continue;
            if (!haveBounds) { worldBounds = renderers[i].bounds; haveBounds = true; }
            else worldBounds.Encapsulate(renderers[i].bounds);
        }
        if (!haveBounds) return false;

        // A tall probe is required because many pack meshes have a centred
        // origin: their rendered base can sit 0.4–0.8 m below the root pivot.
        // Only surfaces explicitly named as walkable floors are candidates.
        const float maximumLift = 2.75f;
        const float minimumLift = 0.003f;
        const float surfaceClearance = 0.002f;
        Physics.SyncTransforms();

        // First preserve intentional stacks (for example Barrel_C (1) sitting
        // on another barrel) and props resting on tables. A nearby non-floor
        // support directly beneath the rendered base means this is not a
        // sunken freestanding prop.
        Vector3 supportOrigin = new Vector3(worldBounds.center.x, worldBounds.min.y + 0.22f, worldBounds.center.z);
        RaycastHit[] supportHits = Physics.RaycastAll(supportOrigin, Vector3.down, 0.42f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < supportHits.Length; i++)
        {
            Collider support = supportHits[i].collider;
            if (support == null || !support.enabled || support.isTrigger || IsSelfOrChild(prop, support.transform)) continue;
            if (IsWalkableFloorHierarchy(support.transform)) continue;
            float gap = worldBounds.min.y - supportHits[i].point.y;
            if (gap >= -0.08f && gap <= 0.18f)
            {
                Debug.Log("[TheLastPawn] Preserved stacked/supported prop " + prop.name + "; support=" + support.name +
                          " gap=" + gap.ToString("0.000", CultureInfo.InvariantCulture) + "m.");
                return false;
            }
        }

        // Search across both storeys but cap the correction to a single prop
        // height. This fixes centre-origin assets without snapping upper props
        // to the floor below or moving an entire room's contents.
        Vector3 origin = new Vector3(worldBounds.center.x, worldBounds.min.y + maximumLift + 0.35f, worldBounds.center.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, maximumLift + 0.75f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        float smallestPositiveLift = float.PositiveInfinity;
        float bestLift = 0f;
        string bestFloorName = null;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider hit = hits[i].collider;
            if (hit == null || !hit.enabled || hit.isTrigger || IsSelfOrChild(prop, hit.transform)) continue;
            if (hits[i].normal.y < 0.82f || !IsWalkableFloorHierarchy(hit.transform)) continue;

            float lift = hits[i].point.y + surfaceClearance - worldBounds.min.y;
            if (lift < minimumLift || lift > maximumLift) continue;
            if (lift < smallestPositiveLift)
            {
                smallestPositiveLift = lift;
                bestLift = lift;
                bestFloorName = hit.name;
            }
        }

        if (float.IsPositiveInfinity(smallestPositiveLift))
        {
            Debug.LogWarning("[TheLastPawn] No suitable nearby floor surface found to raise prop " + prop.name +
                             "; baseY=" + worldBounds.min.y.ToString("0.000", CultureInfo.InvariantCulture) + "m.");
            return false;
        }

        signedAdjustment = bestLift;
        Undo.RecordObject(prop, "Raise Sunken Prop To Floor Surface");
        prop.position += Vector3.up * bestLift;
        EditorUtility.SetDirty(prop);
        PrefabUtility.RecordPrefabInstancePropertyModifications(prop);
        Debug.Log("[TheLastPawn] Raised sunken prop " + prop.name + " by " + bestLift.ToString("0.000", CultureInfo.InvariantCulture) +
                  "m onto " + bestFloorName + "; rendered base now has " + surfaceClearance.ToString("0.000", CultureInfo.InvariantCulture) + "m clearance.");
        return true;
    }

    private static bool IsWalkableFloorHierarchy(Transform candidate)
    {
        for (Transform current = candidate; current != null; current = current.parent)
            if (IsWalkableFloorName(current.name)) return true;
        return false;
    }

    private static bool EnsurePropCollider(Transform prop)
    {
        Collider[] existing = prop.GetComponentsInChildren<Collider>(true);
        bool hasSolid = false;
        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i] == null) continue;
            if (!existing[i].isTrigger) hasSolid = true;
            if (!existing[i].enabled)
            {
                Undo.RecordObject(existing[i], "Enable Floor Prop Collider");
                existing[i].enabled = true;
                EditorUtility.SetDirty(existing[i]);
                PrefabUtility.RecordPrefabInstancePropertyModifications(existing[i]);
            }
        }
        if (hasSolid) return false;

        Renderer[] renderers = prop.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return false;
        bool haveBounds = false;
        Bounds localBounds = new Bounds(Vector3.zero, Vector3.zero);
        Matrix4x4 worldToLocal = prop.worldToLocalMatrix;

        for (int r = 0; r < renderers.Length; r++)
        {
            if (renderers[r] == null) continue;
            Bounds b = renderers[r].bounds;
            Vector3 c = b.center;
            Vector3 e = b.extents;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 world = c + new Vector3(
                    (corner & 1) == 0 ? -e.x : e.x,
                    (corner & 2) == 0 ? -e.y : e.y,
                    (corner & 4) == 0 ? -e.z : e.z);
                Vector3 local = worldToLocal.MultiplyPoint3x4(world);
                if (!haveBounds) { localBounds = new Bounds(local, Vector3.zero); haveBounds = true; }
                else localBounds.Encapsulate(local);
            }
        }
        if (!haveBounds) return false;

        BoxCollider box = Undo.AddComponent<BoxCollider>(prop.gameObject);
        box.center = localBounds.center;
        box.size = new Vector3(Mathf.Max(0.12f, localBounds.size.x),
            Mathf.Max(0.12f, localBounds.size.y), Mathf.Max(0.12f, localBounds.size.z));
        box.isTrigger = false;
        box.enabled = true;
        EditorUtility.SetDirty(box);
        PrefabUtility.RecordPrefabInstancePropertyModifications(box);
        return true;
    }

    private static bool IsFloorPropName(string name)
    {
        // Only freestanding environment props are candidates. Deliberately exclude
        // potions/books/chest lids and Sand_B/trap meshes: those are often placed on
        // tables, shelves or partially embedded as intentional trap geometry.
        string lower = name.ToLowerInvariant();
        return lower.Contains("cauldron") || lower == "pot" || lower.Contains("table") ||
               lower.Contains("barrel") || lower.Contains("chair") || lower.Contains("crate") ||
               lower.Contains("rubble") || lower.Contains("debris") || lower.Contains("urn") ||
               lower.Contains("skull") || lower.Contains("bucket") || lower.Contains("vase") ||
               lower.Contains("rock");
    }

    private static bool HasFloorPropAncestor(Transform t)
    {
        Transform p = t.parent;
        while (p != null)
        {
            if (IsFloorPropName(p.name)) return true;
            p = p.parent;
        }
        return false;
    }

    private static bool LooksLikeFloor(string name)
    {
        string lower = name.ToLowerInvariant();
        return lower.Contains("ground") || lower.Contains("floor") ||
               lower.Contains("platform") || lower.Contains("walkable");
    }

    private static bool IsWalkableFloorName(string name)
    {
        if (!LooksLikeFloor(name)) return false;
        string lower = name.ToLowerInvariant();
        // Do not convert interaction volumes, player probes or hazards into floors.
        return !lower.Contains("trigger") && !lower.Contains("zone") &&
               !lower.Contains("check") && !lower.Contains("sensor") &&
               !lower.Contains("hazard");
    }

    private static bool IsSelfOrChild(Transform root, Transform candidate)
    {
        return candidate == root || candidate.IsChildOf(root);
    }

    private static Transform FindChildByName(Transform root, string targetName)
    {
        if (root == null) return null;
        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i] != null && string.Equals(children[i].name, targetName, StringComparison.OrdinalIgnoreCase))
                return children[i];
        }
        return null;
    }

    private static Slider FindBossSlider(Scene scene)
    {
        List<Transform> all = GetAllTransforms(scene);
        for (int i = 0; i < all.Count; i++)
        {
            Transform t = all[i];
            if (t == null) continue;
            if (t.name.IndexOf("BossHealthBar", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Slider slider = t.GetComponent<Slider>();
                if (slider != null) return slider;
                slider = t.GetComponentInChildren<Slider>(true);
                if (slider != null) return slider;
            }
        }
        return null;
    }

    private static Transform FindPlayerTransform(Scene scene)
    {
        List<Transform> all = GetAllTransforms(scene);
        for (int i = 0; i < all.Count; i++)
        {
            Transform t = all[i];
            if (t == null) continue;
            if (t.name == "PlayerCapsule") return t;
        }
        for (int i = 0; i < all.Count; i++)
        {
            Transform t = all[i];
            if (t == null) continue;
            try
            {
                if (t.CompareTag("Player")) return t;
            }
            catch (UnityException) { }
        }
        return null;
    }

    private static T FindComponentInScene<T>(Scene scene) where T : Component
    {
        List<Transform> all = GetAllTransforms(scene);
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] == null) continue;
            T found = all[i].GetComponent<T>();
            if (found != null) return found;
        }
        return null;
    }

    private static List<Transform> GetAllTransforms(Scene scene)
    {
        List<Transform> result = new List<Transform>();
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
            AddRecursive(roots[i].transform, result);
        return result;
    }

    private static void AddRecursive(Transform t, List<Transform> list)
    {
        if (t == null) return;
        list.Add(t);
        for (int i = 0; i < t.childCount; i++)
            AddRecursive(t.GetChild(i), list);
    }
}
#endif
