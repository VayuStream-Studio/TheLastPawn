#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using StarterAssets;

/// <summary>Idempotently adds stamina/dash and Rook-defeat presentation to the existing PlayerCapsule.</summary>
public static class InstallPlayerMovementAndDefeatUpgrade
{
    [MenuItem("Tools/Last Pawn/Install Movement, Stamina & Defeat Sequence")]
    public static void Install()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            EditorUtility.DisplayDialog("Last Pawn Movement Upgrade", "Open Playground.unity first. No changes were made.", "OK");
            return;
        }

        GameObject player = FindPlayer();
        if (player == null || player.GetComponent<CharacterController>() == null || player.GetComponent<FirstPersonController>() == null)
        {
            EditorUtility.DisplayDialog("Last Pawn Movement Upgrade", "Could not find the existing Player-tagged object with CharacterController and FirstPersonController. No changes were made.", "OK");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Undo.RegisterFullObjectHierarchyUndo(player, "Install Player Stamina and Defeat Sequence");
        PlayerStaminaDash stamina = player.GetComponent<PlayerStaminaDash>();
        if (stamina == null) stamina = Undo.AddComponent<PlayerStaminaDash>(player);
        stamina.viewTransform = Camera.main != null ? Camera.main.transform : null;
        stamina.maximumStamina = 100f;
        stamina.sprintDrainPerSecond = 18f;
        stamina.regenerationPerSecond = 17f;
        stamina.dashStaminaCost = 28f;
        stamina.dashDistance = 3.6f;
        stamina.dashDuration = 0.23f;
        stamina.dashCooldown = 0.72f;

        PlayerDodge dodge = player.GetComponent<PlayerDodge>();
        if (dodge != null)
        {
            Undo.RecordObject(dodge, "Restrict F Dodge to Rook Fight");
            dodge.requireActiveBossFight = true;
            dodge.bossFightActivationDistance = 30f;
            if (Camera.main != null) dodge.viewTransform = Camera.main.transform;
            EditorUtility.SetDirty(dodge);
        }

        PlayerDefeatFallSequence defeat = player.GetComponent<PlayerDefeatFallSequence>();
        if (defeat == null) defeat = Undo.AddComponent<PlayerDefeatFallSequence>(player);
        defeat.fallDuration = 0.62f;
        defeat.landingShakeDuration = 0.42f;
        defeat.landingShakeMagnitude = 0.22f;

        EditorUtility.SetDirty(stamina);
        EditorUtility.SetDirty(defeat);
        PrefabUtility.RecordPrefabInstancePropertyModifications(stamina);
        PrefabUtility.RecordPrefabInstancePropertyModifications(defeat);
        if (dodge != null) PrefabUtility.RecordPrefabInstancePropertyModifications(dodge);

        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        if (!EditorSceneManager.SaveScene(scene))
        {
            EditorUtility.DisplayDialog("Last Pawn Movement Upgrade", "Components were added but Unity did not save the scene. Press Ctrl+S manually.", "OK");
            return;
        }

        EditorUtility.DisplayDialog("Movement & Defeat Upgrade Installed",
            "Added to the existing PlayerCapsule:\n" +
            "• Stamina bar and sprint indicator (Shift)\n" +
            "• Stamina-backed sprint and Left Alt dash\n" +
            "• F dodge gated to the living Rook fight area\n" +
            "• Rook defeat fall/landing animation state, landing SFX and impact shake\n\n" +
            "The existing CharacterController, Starter Assets movement, dagger and health systems are preserved.\n" +
            "Enter Play Mode and test sprint, dash, F outside/inside the Rook arena, then defeat Rook.", "OK");
        Selection.activeGameObject = player;
    }

    private static GameObject FindPlayer()
    {
        try
        {
            GameObject tagged = GameObject.FindGameObjectWithTag("Player");
            if (tagged != null) return tagged;
        }
        catch (UnityException) { }

        FirstPersonController[] controllers = Object.FindObjectsOfType<FirstPersonController>();
        for (int i = 0; i < controllers.Length; i++)
            if (controllers[i] != null && controllers[i].GetComponent<CharacterController>() != null)
                return controllers[i].gameObject;
        return null;
    }
}
#endif
