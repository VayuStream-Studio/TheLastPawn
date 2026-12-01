#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Installs the compatible upgrade against the project's existing Player and
/// Black Rook. It does not create or replace the boss/player controllers.
/// </summary>
public static class InstallLastPawnCompatibleUpgrade
{
    [MenuItem("Tools/Last Pawn/Install Compatible Gameplay Upgrade")]
    public static void Install()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            EditorUtility.DisplayDialog("Last Pawn Upgrade",
                "Open Playground.unity first. No changes were made.", "OK");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        GameObject rook = FindInScene(scene, "Black Rook");
        GameObject player = FindPlayerInScene(scene);

        if (rook == null || player == null)
        {
            EditorUtility.DisplayDialog("Last Pawn Upgrade",
                "Could not find both Black Rook and the Player tagged Player in the active scene. " +
                "No changes were made.", "OK");
            return;
        }

        RookBossController bossBrain = rook.GetComponent<RookBossController>();
        PlayerHealth playerHealth = player.GetComponent<PlayerHealth>();
        PlayerDodge dodge = player.GetComponent<PlayerDodge>();
        RookSwordCombat swordCombat = rook.GetComponent<RookSwordCombat>();

        if (bossBrain == null || playerHealth == null || dodge == null)
        {
            EditorUtility.DisplayDialog("Last Pawn Upgrade",
                "Required existing components are missing:\n" +
                "RookBossController: " + (bossBrain != null) + "\n" +
                "PlayerHealth: " + (playerHealth != null) + "\n" +
                "PlayerDodge: " + (dodge != null) + "\n\n" +
                "No installation was performed.", "OK");
            return;
        }

        Undo.RegisterFullObjectHierarchyUndo(rook, "Install Last Pawn Upgrade");
        Undo.RegisterCompleteObjectUndo(player, "Install Last Pawn Player Upgrade");

        // Tune the existing Starter Assets controller modestly; preserve any
        // custom faster values already configured by the project.
        StarterAssets.FirstPersonController movement =
            player.GetComponent<StarterAssets.FirstPersonController>();
        if (movement != null)
        {
            Undo.RecordObject(movement, "Tune Responsive Player Movement");
            movement.MoveSpeed = Mathf.Max(movement.MoveSpeed, 4.2f);
            movement.SprintSpeed = Mathf.Max(movement.SprintSpeed, 6.2f);
            movement.SpeedChangeRate = Mathf.Max(movement.SpeedChangeRate, 12f);
            EditorUtility.SetDirty(movement);
        }

        Undo.RecordObject(dodge, "Tune Responsive Player Dodge");
        dodge.dodgeDistance = 3.0f;
        dodge.dodgeDuration = 0.24f;
        dodge.dodgeCooldown = 0.95f;
        dodge.inputBuffer = 0.14f;
        dodge.invulnerabilityFraction = 0.70f;
        dodge.useCameraShake = true;
        if (Camera.main != null)
            dodge.viewTransform = Camera.main.transform;
        EditorUtility.SetDirty(dodge);

        // Keep the boss controller and all references pointed at the active Player.
        if (bossBrain.player != player.transform)
        {
            Undo.RecordObject(bossBrain, "Assign Rook Player Target");
            bossBrain.player = player.transform;
            EditorUtility.SetDirty(bossBrain);
        }

        RookTendrils tendrils = rook.GetComponent<RookTendrils>();
        if (tendrils != null && tendrils.playerTarget != player.transform)
        {
            Undo.RecordObject(tendrils, "Assign Rook Tendril Target");
            tendrils.playerTarget = player.transform;
            EditorUtility.SetDirty(tendrils);
        }

        // Reparent the existing boss sword. Keep its imported mesh and scale.
        if (swordCombat != null)
        {
            Transform sword = swordCombat.swordTransform;
            if (sword == null)
                sword = FindDescendant(rook.transform, "ModelSword005");
            if (sword == null)
                sword = FindInScene(scene, "ModelSword005")?.transform;

            if (sword != null)
            {
                Undo.RecordObject(sword, "Attach Rook Sword to Boss");
                Undo.SetTransformParent(sword, rook.transform, "Attach Rook Sword to Boss");
                sword.localPosition = new Vector3(0.15f, 1.1f, -0.3f);
                sword.localEulerAngles = new Vector3(45f, 0f, -45f);
                EditorUtility.SetDirty(sword);

                Undo.RecordObject(swordCombat, "Assign Rook Sword");
                swordCombat.swordTransform = sword;
                swordCombat.playerTarget = player.transform;
                EditorUtility.SetDirty(swordCombat);

                AddWeaponTrail(sword.gameObject,
                    new Color(0.78f, 0.12f, 0.16f, 0.92f));
                AddWeaponPolish(sword.gameObject, 0.78f, 0.88f,
                    new Color(0.30f, 0.025f, 0.04f, 1f));
            }
            else
            {
                Debug.LogWarning("Last Pawn Upgrade: ModelSword005 was not found. " +
                    "RookSwordCombat was left unchanged.", rook);
            }
        }
        else
        {
            Debug.LogWarning("Last Pawn Upgrade: RookSwordCombat is missing. " +
                "Existing boss movement remains untouched.", rook);
        }

        // Repair the eye assembly parent and references without rebuilding its geometry.
        Transform eyeAssembly = FindDescendant(rook.transform, "Rook Eye Assembly");
        if (eyeAssembly == null)
            eyeAssembly = FindInScene(scene, "Rook Eye Assembly")?.transform;

        if (eyeAssembly != null)
        {
            if (eyeAssembly.parent != rook.transform)
            {
                Undo.RecordObject(eyeAssembly, "Attach Rook Eyes to Boss");
                Undo.SetTransformParent(eyeAssembly, rook.transform, "Attach Rook Eyes to Boss");
                // This project's eye assembly is authored at the Rook prefab root
                // origin in both the live and recovery scene, with eye geometry
                // offset beneath the assembly itself.
                eyeAssembly.localPosition = Vector3.zero;
                eyeAssembly.localRotation = Quaternion.identity;
                eyeAssembly.localScale = Vector3.one;
            }

            RookEyeGazeAndStare gaze = eyeAssembly.GetComponent<RookEyeGazeAndStare>();
            if (gaze == null)
                gaze = Undo.AddComponent<RookEyeGazeAndStare>(eyeAssembly.gameObject);

            Undo.RecordObject(gaze, "Configure Refined Rook Eye Tracking");
            gaze.bossRoot = rook.transform;
            gaze.player = player.transform;
            gaze.leftPupil = FindDescendant(eyeAssembly, "Left Moving Pupil");
            gaze.rightPupil = FindDescendant(eyeAssembly, "Right Moving Pupil");
            gaze.pupilTravel = 0.075f;
            gaze.gazeSmooth = 10f;
            gaze.horizontalSensitivity = 0.12f;
            gaze.verticalSensitivity = 0.10f;
            gaze.aimHeight = 1.05f;
            EditorUtility.SetDirty(gaze);
        }
        else
        {
            Debug.LogWarning("Last Pawn Upgrade: Rook Eye Assembly was not found. " +
                "The existing boss and combat components were preserved.", rook);
        }

        RookAdvancedBossMoves advancedMoves = rook.GetComponent<RookAdvancedBossMoves>();
        if (advancedMoves == null)
            advancedMoves = Undo.AddComponent<RookAdvancedBossMoves>(rook);
        Undo.RecordObject(advancedMoves, "Configure Five New Rook Moves");
        advancedMoves.bossBrain = bossBrain;
        advancedMoves.swordCombat = swordCombat;
        advancedMoves.playerTarget = player.transform;
        advancedMoves.firstMoveDelay = 8f;
        advancedMoves.intervalAtFullHealth = 15f;
        advancedMoves.intervalAtLowHealth = 9f;
        advancedMoves.teleportMinDistance = 4.5f;
        advancedMoves.teleportMaxDistance = 7.5f;
        EditorUtility.SetDirty(advancedMoves);

        RookProceduralAppearance appearance = rook.GetComponent<RookProceduralAppearance>();
        if (appearance == null)
            appearance = Undo.AddComponent<RookProceduralAppearance>(rook);
        Undo.RecordObject(appearance, "Configure Rook Visual Upgrade");
        appearance.buildOnStart = true;
        EditorUtility.SetDirty(appearance);

        PlayerInteractionPrompt prompt = player.GetComponent<PlayerInteractionPrompt>();
        if (prompt == null)
            prompt = Undo.AddComponent<PlayerInteractionPrompt>(player);
        Undo.RecordObject(prompt, "Configure F Interaction Prompt");
        prompt.viewTransform = Camera.main != null ? Camera.main.transform : null;
        EditorUtility.SetDirty(prompt);

        RookFirstAttackDodgeHint dodgeHint = player.GetComponent<RookFirstAttackDodgeHint>();
        if (dodgeHint == null)
            dodgeHint = Undo.AddComponent<RookFirstAttackDodgeHint>(player);

        LastPawnAudioDirector audioDirector = player.GetComponent<LastPawnAudioDirector>();
        if (audioDirector == null)
            audioDirector = Undo.AddComponent<LastPawnAudioDirector>(player);
        Undo.RecordObject(audioDirector, "Configure Last Pawn Audio");
        audioDirector.footstepClips = LoadFootstepClips();
        audioDirector.landingClip = AssetDatabase.LoadAssetAtPath<AudioClip>(
            "Assets/Starter Assets/Runtime/ThirdPersonController/Character/Sfx/Player_Land.wav");
        EditorUtility.SetDirty(audioDirector);

        // The existing PlayerSword pivot and Rook sword mesh are retained.
        PlayerSword playerSword = player.GetComponent<PlayerSword>();
        if (playerSword == null)
            playerSword = player.GetComponentInChildren<PlayerSword>(true);
        if (playerSword != null)
        {
            // PlayerSword normally resolves this in Start(), but the installer
            // runs in Edit mode, so resolve and serialize it here as well.
            if (playerSword.swordPivot == null)
                playerSword.swordPivot = FindDescendant(playerSword.transform, "SwordPivot");

            if (playerSword.swordPivot != null)
            {
                Undo.RecordObject(playerSword, "Assign Player Dagger Pivot");
                EditorUtility.SetDirty(playerSword);
                AddWeaponTrail(playerSword.swordPivot.gameObject,
                    new Color(0.5f, 0.82f, 1f, 0.9f));
                AddWeaponPolish(playerSword.swordPivot.gameObject, 0.66f, 0.84f,
                    new Color(0.08f, 0.18f, 0.28f, 1f));
            }
            else
            {
                Debug.LogWarning("Last Pawn Upgrade: PlayerSword was found, but no SwordPivot child was found. " +
                    "The player's dagger was left unchanged.", playerSword);
            }
        }

        // Style the two Slider objects already wired into PlayerHealth and the Rook.
        Slider playerBar = FindSlider(scene, "PlayerHealthBar");
        Slider bossBar = FindSlider(scene, "BossHealthBar");

        if (playerBar != null)
        {
            Undo.RecordObject(playerHealth, "Wire Player Health Bar");
            playerHealth.healthBarUI = playerBar;
            AddHealthBarStyle(playerBar, false);
        }

        if (bossBar != null)
        {
            Undo.RecordObject(bossBrain, "Wire Boss Health Bar");
            bossBrain.healthBarUI = bossBar;
            AddHealthBarStyle(bossBar, true);
        }

        GameObject runtimeRoot = FindInScene(scene, "__LastPawnUpgradeRuntime");
        if (runtimeRoot == null)
        {
            runtimeRoot = new GameObject("__LastPawnUpgradeRuntime");
            Undo.RegisterCreatedObjectUndo(runtimeRoot, "Create Last Pawn Upgrade Runtime");
            SceneManager.MoveGameObjectToScene(runtimeRoot, scene);
        }

        InteractiveDungeonMap map = runtimeRoot.GetComponent<InteractiveDungeonMap>();
        if (map == null)
            map = Undo.AddComponent<InteractiveDungeonMap>(runtimeRoot);
        Undo.RecordObject(map, "Configure Interactive Dungeon Map");
        map.playerTarget = player.transform;
        map.bossTarget = rook.transform;
        EditorUtility.SetDirty(map);

        EditorUtility.SetDirty(playerHealth);
        EditorUtility.SetDirty(bossBrain);
        EditorSceneManager.MarkSceneDirty(scene);

        if (!EditorSceneManager.SaveScene(scene))
        {
            EditorUtility.DisplayDialog("Last Pawn Upgrade",
                "The components were configured, but Unity did not save the scene. Press Ctrl+S manually.", "OK");
            return;
        }

        EditorUtility.DisplayDialog("Last Pawn Upgrade Installed",
            "Installed against your current project:\n\n" +
            "• Repaired the Rook sword parent under Black Rook\n" +
            "• Configured the existing eye assembly for local-space pupil tracking\n" +
            "• Added five telegraphed boss moves, including safe random teleportation\n" +
            "• Added a procedural Rook armour silhouette and weapon motion trails\n" +
            "• Added an expandable top-down dungeon map\n" +
            "• Added the nearby F interaction prompt\n" +
            "• Added smooth health-bar drain styling and audio cues\n\n" +
            "Your existing boss controller, PlayerHealth, PlayerDodge, sword combat, and tendril components remain in place. " +
            "Press Play and test the features one at a time. Add FKeyInteractable to any door/chest/switch you want to interact with.",
            "OK");
    }

    private static void AddWeaponTrail(GameObject target, Color color)
    {
        if (target == null) return;
        AdaptiveWeaponTrail trail = target.GetComponent<AdaptiveWeaponTrail>();
        if (trail == null) trail = Undo.AddComponent<AdaptiveWeaponTrail>(target);
        Undo.RecordObject(trail, "Add Weapon Trail");
        trail.trailColor = color;
        EditorUtility.SetDirty(trail);
    }

    private static void AddWeaponPolish(GameObject target, float metallic,
        float smoothness, Color accent)
    {
        if (target == null) return;
        WeaponSurfacePolish polish = target.GetComponent<WeaponSurfacePolish>();
        if (polish == null) polish = Undo.AddComponent<WeaponSurfacePolish>(target);
        Undo.RecordObject(polish, "Polish Existing Weapon Materials");
        polish.metallic = metallic;
        polish.smoothness = smoothness;
        polish.emissionStrength = 0.035f;
        polish.subtleEmission = accent;
        EditorUtility.SetDirty(polish);
    }

    private static void AddHealthBarStyle(Slider slider, bool boss)
    {
        SmoothHealthBarStyle style = slider.GetComponent<SmoothHealthBarStyle>();
        if (style == null) style = Undo.AddComponent<SmoothHealthBarStyle>(slider.gameObject);
        Undo.RecordObject(style, "Add Smooth Health Bar Styling");
        style.useBossTheme = boss;
        EditorUtility.SetDirty(style);
    }

    private static AudioClip[] LoadFootstepClips()
    {
        string folder = "Assets/Starter Assets/Runtime/ThirdPersonController/Character/Sfx/";
        string[] paths =
        {
            folder + "Player_Footstep_01.wav",
            folder + "Player_Footstep_02.wav",
            folder + "Player_Footstep_03.wav",
            folder + "Player_Footstep_04.wav",
            folder + "Player_Footstep_05.wav",
            folder + "Player_Footstep_06.wav",
            folder + "Player_Footstep_07.wav",
            folder + "Player_Footstep_08.wav",
            folder + "Player_Footstep_09.wav",
            folder + "Player_Footstep_10.wav"
        };

        System.Collections.Generic.List<AudioClip> clips =
            new System.Collections.Generic.List<AudioClip>();

        for (int i = 0; i < paths.Length; i++)
        {
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(paths[i]);
            if (clip != null)
                clips.Add(clip);
        }

        return clips.ToArray();
    }

    private static Slider FindSlider(Scene scene, string objectName)
    {
        GameObject found = FindInScene(scene, objectName);
        return found != null ? found.GetComponent<Slider>() : null;
    }

    private static GameObject FindPlayerInScene(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                try
                {
                    if (all[i].CompareTag("Player"))
                        return all[i].gameObject;
                }
                catch (UnityException) { break; }

                if (all[i].name == "PlayerCapsule")
                    return all[i].gameObject;
            }
        }
        return null;
    }

    private static GameObject FindInScene(Scene scene, string objectName)
    {
        if (!scene.IsValid() || !scene.isLoaded)
            return null;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            Transform found = FindDescendant(root.transform, objectName);
            if (found != null)
                return found.gameObject;
        }
        return null;
    }

    private static Transform FindDescendant(Transform root, string objectName)
    {
        if (root == null)
            return null;

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (string.Equals(all[i].name, objectName, System.StringComparison.OrdinalIgnoreCase))
                return all[i];
        }
        return null;
    }
}
#endif
