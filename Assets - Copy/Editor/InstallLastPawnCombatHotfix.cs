#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using System;

/// <summary>
/// Applies the damage-hitbox, teleport-boundary, combat animation and health UI
/// hotfix to the currently open Playground scene without rebuilding its actors.
/// </summary>
public static class InstallLastPawnCombatHotfix
{
    [MenuItem("Tools/Last Pawn/Install Combat & Teleport Hotfix")]
    public static void Install()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            EditorUtility.DisplayDialog("Last Pawn Combat Hotfix",
                "Open the main Playground.unity scene first. No changes were made.", "OK");
            return;
        }

        GameObject rook = FindSceneObject(scene, "Black Rook");
        GameObject player = FindPlayer(scene);
        if (rook == null || player == null)
        {
            EditorUtility.DisplayDialog("Last Pawn Combat Hotfix",
                "Could not find both Black Rook and the Player-tagged object in the active scene.\n" +
                "No changes were made.", "OK");
            return;
        }

        RookBossController boss = rook.GetComponent<RookBossController>();
        PlayerHealth playerHealth = player.GetComponent<PlayerHealth>();
        PlayerSword playerSword = player.GetComponent<PlayerSword>();
        if (playerSword == null)
            playerSword = player.GetComponentInChildren<PlayerSword>(true);
        RookSwordCombat rookSword = rook.GetComponent<RookSwordCombat>();

        if (boss == null || playerHealth == null || playerSword == null || rookSword == null)
        {
            EditorUtility.DisplayDialog("Last Pawn Combat Hotfix",
                "Missing required existing component(s):\n" +
                "RookBossController: " + (boss != null) + "\n" +
                "PlayerHealth: " + (playerHealth != null) + "\n" +
                "PlayerSword: " + (playerSword != null) + "\n" +
                "RookSwordCombat: " + (rookSword != null) + "\n\n" +
                "No installation was performed. Send this message to ChatGPT.", "OK");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        Undo.RegisterFullObjectHierarchyUndo(rook, "Install Last Pawn Combat Hotfix - Rook");
        Undo.RegisterFullObjectHierarchyUndo(player, "Install Last Pawn Combat Hotfix - Player");

        Camera mainCamera = Camera.main;
        if (mainCamera == null)
        {
            Transform cameraTransform = FindDescendant(player.transform, "MainCamera");
            if (cameraTransform != null)
                mainCamera = cameraTransform.GetComponent<Camera>();
        }

        // Keep the existing pivot and mesh. Attach an unparented FPS pivot to
        // the camera only when it has no parent, preserving custom rigs.
        Transform daggerPivot = playerSword.swordPivot;
        if (daggerPivot == null)
            daggerPivot = FindDescendant(player.transform, "SwordPivot");
        if (daggerPivot != null)
        {
            if (daggerPivot.parent == null && mainCamera != null)
            {
                Undo.SetTransformParent(daggerPivot, mainCamera.transform,
                    "Attach existing player weapon pivot to camera");
                daggerPivot.localPosition = new Vector3(0.43f, -0.34f, 0.62f);
                daggerPivot.localRotation = Quaternion.Euler(playerSword.restRotation);
                daggerPivot.localScale = Vector3.one;
            }
            Undo.RecordObject(playerSword, "Configure swept player weapon hitbox");
            playerSword.swordPivot = daggerPivot;
            playerSword.attackOrigin = mainCamera != null ? mainCamera.transform : player.transform;
            playerSword.attackRange = 3.35f;
            playerSword.attackDamage = Mathf.Max(1, playerSword.attackDamage);
            playerSword.attackCooldown = 0.56f;
            playerSword.swingDuration = 0.34f;
            playerSword.recoveryDuration = 0.12f;
            playerSword.sweepHitRadius = 0.48f;
            playerSword.forwardHitRadius = 0.82f;
            playerSword.hitLayers = ~0;
            playerSword.showHitboxDebug = false;
            EditorUtility.SetDirty(playerSword);
        }
        else
        {
            Debug.LogWarning("Combat Hotfix: no SwordPivot was found. The new forward reach hitbox still works from the camera, but weapon animation needs a pivot reference.", playerSword);
            Undo.RecordObject(playerSword, "Configure player forward hitbox");
            playerSword.attackOrigin = mainCamera != null ? mainCamera.transform : player.transform;
            playerSword.attackRange = 3.35f;
            playerSword.hitLayers = ~0;
            EditorUtility.SetDirty(playerSword);
        }

        // Ensure the boss sword is a child of the boss, not the player.
        Transform bossBlade = rookSword.swordTransform;
        if (bossBlade == null)
            bossBlade = FindDescendant(rook.transform, "ModelSword005");
        if (bossBlade == null)
            bossBlade = FindSceneObject(scene, "ModelSword005")?.transform;
        if (bossBlade != null)
        {
            if (bossBlade != rook.transform && !bossBlade.IsChildOf(rook.transform))
                Undo.SetTransformParent(bossBlade, rook.transform, "Attach Rook sword to Black Rook");

            Undo.RecordObject(rookSword, "Assign Rook weapon and player target");
            rookSword.swordTransform = bossBlade;
            rookSword.playerTarget = player.transform;
            EditorUtility.SetDirty(rookSword);
        }

        // Player weapon hits can register during the active strike. The old
        // stagger-only rule remains available as an Inspector option.
        Undo.RecordObject(boss, "Repair Rook player damage acceptance");
        boss.player = player.transform;
        boss.damageOnlyWhenStaggered = false;
        boss.maximumStepUp = 1.0f;
        boss.maximumStepDown = 2.0f;
        boss.minimumFloorNormalY = 0.58f;
        EditorUtility.SetDirty(boss);

        RookAdvancedBossMoves advanced = rook.GetComponent<RookAdvancedBossMoves>();
        if (advanced == null)
            advanced = Undo.AddComponent<RookAdvancedBossMoves>(rook);
        Undo.RecordObject(advanced, "Configure bounded and telegraphed Shadow Blink");
        advanced.bossBrain = boss;
        advanced.swordCombat = rookSword;
        advanced.playerTarget = player.transform;
        advanced.firstMoveDelay = Mathf.Max(10f, advanced.firstMoveDelay);
        advanced.intervalAtFullHealth = 18f;
        advanced.intervalAtLowHealth = 15f;
        advanced.teleportMinDistance = 5.5f;
        advanced.teleportMaxDistance = 8f;
        advanced.maximumTeleportFloorHeightDifference = 1.25f;
        advanced.teleportWarningTime = 1.15f;
        advanced.teleportIntervalMin = 38f;
        advanced.teleportIntervalMax = 48f;
        advanced.maximumArenaRadius = Mathf.Max(18f, advanced.maximumArenaRadius);
        advanced.minimumPlayerSeparation = 3.5f;
        advanced.groundProbeHeight = 10f;
        advanced.groundProbeDistance = 24f;
        advanced.bodyClearanceRadius = 0.34f;
        advanced.bodyClearanceHeight = 2.4f;
        EditorUtility.SetDirty(advanced);

        // Keep the existing UI Slider references and restyle them as compact
        // Souls-like HP bars: Player top-left, Rook bottom-centre.
        Slider playerBar = FindSlider(scene, "PlayerHealthBar");
        Slider bossBar = FindSlider(scene, "BossHealthBar");
        if (playerBar != null)
        {
            Undo.RecordObject(playerHealth, "Wire Player HP bar");
            playerHealth.healthBarUI = playerBar;
            EditorUtility.SetDirty(playerHealth);
            ConfigureBar(playerBar, false);
            PlaceBar(playerBar, false);
            CreateOrUpdateLabel(playerBar.transform.parent, "PlayerHealthLabel", "PLAYER HP",
                new Vector2(96f, -22f), new Vector2(220f, 18f), TextAnchor.MiddleLeft, false);
        }
        else
        {
            Debug.LogWarning("Combat Hotfix: PlayerHealthBar was not found. Player health logic is preserved, but its UI was not restyled.", player);
        }

        if (bossBar != null)
        {
            Undo.RecordObject(boss, "Wire Rook HP bar");
            boss.healthBarUI = bossBar;
            EditorUtility.SetDirty(boss);
            ConfigureBar(bossBar, true);
            PlaceBar(bossBar, true);
            CreateOrUpdateLabel(bossBar.transform.parent, "RookHealthLabel", "THE ROOK",
                new Vector2(0f, 105f), new Vector2(360f, 20f), TextAnchor.MiddleCenter, true);
        }
        else
        {
            Debug.LogWarning("Combat Hotfix: BossHealthBar was not found. Rook health logic is preserved, but its UI was not restyled.", boss);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
        {
            EditorUtility.DisplayDialog("Last Pawn Combat Hotfix",
                "The scene changes were applied but Unity did not save them. Press Ctrl+S manually.", "OK");
            return;
        }

        string arenaNote = advanced.arenaBounds == null
            ? "No arena collider is assigned, so Shadow Blink is restricted to a circular 18-unit radius around the Rook's spawn point. You can assign an arena collider in the RookAdvancedBossMoves Inspector for an exact boundary.\n\n"
            : "Shadow Blink is constrained by the assigned arena collider.\n\n";

        EditorUtility.DisplayDialog("Combat & Teleport Hotfix Installed",
            "Applied the targeted fixes:\n" +
            "• Swept dagger hit detection throughout the active slash frames\n" +
            "• Rook damage acceptance returns a success/failure result\n" +
            "• Legacy stuck ambush no longer teleports\n" +
            "• Single Shadow Blink with ground, slope, height, clearance and arena checks\n" +
            "• Destination warning ring and audio telegraph before teleport\n" +
            "• Slower teleport cadence and more readable move spacing\n" +
            "• Red, dark-framed health bars using existing Player/Rook HP values\n" +
            "• Rook melee wind-up, accelerated slash and follow-through\n\n" +
            arenaNote +
            "Save complete. Test player damage and teleport boundaries in Play Mode.", "OK");

        Selection.activeGameObject = rook;
    }

    private static void ConfigureBar(Slider slider, bool boss)
    {
        if (slider == null) return;
        Undo.RecordObject(slider, "Style health bar");
        slider.interactable = false;
        slider.direction = Slider.Direction.LeftToRight;
        slider.transition = Selectable.Transition.None;

        Image root = slider.GetComponent<Image>();
        if (root == null) root = Undo.AddComponent<Image>(slider.gameObject);
        root.color = new Color(0.025f, 0.022f, 0.024f, 0.97f);
        root.raycastTarget = false;

        Outline outline = slider.GetComponent<Outline>();
        if (outline == null) outline = Undo.AddComponent<Outline>(slider.gameObject);
        outline.effectColor = new Color(0.16f, 0.12f, 0.095f, 1f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);
        outline.useGraphicAlpha = true;

        SmoothHealthBarStyle style = slider.GetComponent<SmoothHealthBarStyle>();
        if (style == null) style = Undo.AddComponent<SmoothHealthBarStyle>(slider.gameObject);
        Undo.RecordObject(style, "Configure smooth red HP fill");
        style.useBossTheme = boss;
        style.playerFillColor = new Color(0.82f, 0.055f, 0.045f, 1f);
        style.bossFillColor = new Color(0.92f, 0.075f, 0.055f, 1f);
        style.damageTrailColor = new Color(0.96f, 0.48f, 0.16f, 1f);
        style.backgroundColor = new Color(0.025f, 0.022f, 0.024f, 0.97f);
        style.frameColor = new Color(0.16f, 0.12f, 0.095f, 1f);
        EditorUtility.SetDirty(style);
        EditorUtility.SetDirty(root);
        EditorUtility.SetDirty(outline);
        EditorUtility.SetDirty(slider);
    }

    private static void PlaceBar(Slider slider, bool boss)
    {
        RectTransform rect = slider.transform as RectTransform;
        if (rect == null) return;
        Undo.RecordObject(rect, "Position HP bar");
        if (boss)
        {
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 72f);
            rect.sizeDelta = new Vector2(900f, 24f);
        }
        else
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(96f, -38f);
            rect.sizeDelta = new Vector2(430f, 23f);
        }
        EditorUtility.SetDirty(rect);
    }

    private static void CreateOrUpdateLabel(Transform parent, string objectName,
        string value, Vector2 anchoredPosition, Vector2 size, TextAnchor alignment, bool centered)
    {
        if (parent == null) return;
        Transform existing = parent.Find(objectName);
        GameObject labelObject = existing != null
            ? existing.gameObject
            : new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        if (existing == null)
        {
            Undo.RegisterCreatedObjectUndo(labelObject, "Create health bar label");
            labelObject.layer = parent.gameObject.layer;
            labelObject.transform.SetParent(parent, false);
        }

        RectTransform rect = labelObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = centered ? new Vector2(0.5f, 1f) : new Vector2(0f, 1f);
        rect.pivot = centered ? new Vector2(0.5f, 0.5f) : new Vector2(0f, 0.5f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;

        Text label = labelObject.GetComponent<Text>();
        if (label == null) label = Undo.AddComponent<Text>(labelObject);
        label.text = value;
        label.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        label.fontSize = 14;
        label.fontStyle = FontStyle.Bold;
        label.alignment = alignment;
        label.color = new Color(0.86f, 0.82f, 0.73f, 0.95f);
        label.raycastTarget = false;
        EditorUtility.SetDirty(labelObject);
        EditorUtility.SetDirty(label);
    }

    private static Slider FindSlider(Scene scene, string name)
    {
        GameObject found = FindSceneObject(scene, name);
        return found != null ? found.GetComponent<Slider>() : null;
    }

    private static GameObject FindPlayer(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                GameObject candidate = all[i].gameObject;
                try
                {
                    if (candidate.CompareTag("Player")) return candidate;
                }
                catch (UnityException) { }
            }
        }
        return null;
    }

    private static GameObject FindSceneObject(Scene scene, string name)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            Transform match = FindDescendant(root.transform, name);
            if (match != null) return match.gameObject;
        }
        return null;
    }

    private static Transform FindDescendant(Transform root, string name)
    {
        if (root == null) return null;
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
            if (string.Equals(all[i].name, name, StringComparison.OrdinalIgnoreCase))
                return all[i];
        return null;
    }
}
#endif
