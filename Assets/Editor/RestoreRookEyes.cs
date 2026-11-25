using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class RestoreRookEyes
{
    private const string TargetScenePath =
        "Assets/Starter Assets/Sample/FirstPersonController/Playground.unity";
    private const string BackupScenePath =
        "Assets/RecoverySource/BackupPlayground.unity";

    [MenuItem("Tools/Last Pawn/Restore Rook Eyes From Backup")]
    public static void Restore()
    {
        Scene targetScene = SceneManager.GetActiveScene();

        if (!targetScene.IsValid() || targetScene.path != TargetScenePath)
        {
            EditorUtility.DisplayDialog(
                "Restore Rook Eyes",
                "Open Playground.unity first, then run this command again.",
                "OK");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        Scene backupScene = default;

        try
        {
            backupScene = EditorSceneManager.OpenScene(
                BackupScenePath, OpenSceneMode.Additive);

            GameObject sourceAssembly = FindInScene(backupScene, "Rook Eye Assembly");
            GameObject sourceBloom = FindInScene(backupScene, "Rook Eyes - Global Bloom");
            GameObject targetRook = FindInScene(targetScene, "Black Rook");

            if (sourceAssembly == null || sourceBloom == null || targetRook == null)
            {
                EditorUtility.DisplayDialog(
                    "Restore Rook Eyes",
                    "Could not find all required objects. Nothing was restored.\n\n" +
                    "Backup eye assembly: " + (sourceAssembly != null) + "\n" +
                    "Backup global bloom: " + (sourceBloom != null) + "\n" +
                    "Latest Black Rook: " + (targetRook != null),
                    "OK");
                return;
            }

            if (FindInScene(targetScene, "Rook Eye Assembly") != null ||
                FindInScene(targetScene, "Rook Eyes - Global Bloom") != null)
            {
                EditorUtility.DisplayDialog(
                    "Restore Rook Eyes",
                    "At least one restored object already exists in Playground. " +
                    "Nothing was duplicated or changed.",
                    "OK");
                return;
            }

            EditorSceneManager.SetActiveScene(targetScene);

            GameObject restoredAssembly =
                Object.Instantiate(sourceAssembly, targetRook.transform, false);
            restoredAssembly.name = "Rook Eye Assembly";
            SceneManager.MoveGameObjectToScene(restoredAssembly, targetScene);

            GameObject restoredBloom = Object.Instantiate(sourceBloom);
            restoredBloom.name = "Rook Eyes - Global Bloom";
            SceneManager.MoveGameObjectToScene(restoredBloom, targetScene);

            EditorSceneManager.MarkSceneDirty(targetScene);

            if (!EditorSceneManager.SaveScene(targetScene))
                throw new System.Exception("Unity could not save Playground.unity.");

            EditorUtility.DisplayDialog(
                "Rook Eyes Restored",
                "Restored successfully:\n" +
                "- Rook Eye Assembly under Black Rook\n" +
                "- Rook Eyes - Global Bloom\n\n" +
                "The backup scene was not changed.",
                "Great");
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
            EditorUtility.DisplayDialog(
                "Restore Rook Eyes - Error",
                ex.Message + "\n\nCheck the Unity Console.",
                "OK");
        }
        finally
        {
            if (backupScene.IsValid() && backupScene.isLoaded)
                EditorSceneManager.CloseScene(backupScene, true);

            EditorSceneManager.SetActiveScene(targetScene);
        }
    }

    private static GameObject FindInScene(Scene scene, string objectName)
    {
        if (!scene.IsValid() || !scene.isLoaded)
            return null;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            GameObject found = FindRecursive(root.transform, objectName);
            if (found != null)
                return found;
        }

        return null;
    }

    private static GameObject FindRecursive(Transform parent, string objectName)
    {
        if (parent.name == objectName)
            return parent.gameObject;

        for (int i = 0; i < parent.childCount; i++)
        {
            GameObject found = FindRecursive(parent.GetChild(i), objectName);
            if (found != null)
                return found;
        }

        return null;
    }
}
