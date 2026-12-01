#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Measured repair utility. Does not move the Environment root or alter unrelated scene transforms.</summary>
public static class LastPawnMasterRepairTools
{
    private const string ReportPath = "Assets/LastPawn_Master_Repair_Verification.txt";

    [MenuItem("Tools/Last Pawn/Master Repair/Audit & Repair Floors, Props and Doors")]
    public static void AuditAndRepair()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded || scene.name != "Playground")
        {
            EditorUtility.DisplayDialog("Last Pawn Master Repair", "Open the Playground scene first. No scene changes were made.", "OK");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        var report = new StringBuilder();
        report.AppendLine("THE LAST PAWN — MASTER REPAIR REPORT");
        report.AppendLine("Scene: " + scene.path);
        report.AppendLine("UTC: " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss"));
        report.AppendLine();

        var roots = scene.GetRootGameObjects();
        var allTransforms = new List<Transform>();
        var floorColliders = new List<Collider>();
        var doors = new List<HingedDungeonDoor>();
        var props = new List<Transform>();
        Transform environment = null;
        foreach (var root in roots)
        {
            if (root.name == "Environment") environment = root.transform;
            allTransforms.AddRange(root.GetComponentsInChildren<Transform>(true));
        }

        report.AppendLine("ENVIRONMENT ROOT (NOT SHIFTED BY THIS TOOL)");
        if (environment != null)
        {
            report.AppendLine("  worldPosition=" + environment.position.ToString("F6") + " localScale=" + environment.localScale.ToString("F6"));
            report.AppendLine("  Tool leaves this root and all non-measured transforms unchanged.");
        }
        else report.AppendLine("  No root named Environment found.");
        report.AppendLine();

        // Ensure floor MeshColliders use exactly the render mesh and are solid.
        foreach (Transform t in allTransforms)
        {
            string n = t.name.ToLowerInvariant();
            bool isFloor = n.Contains("floor_flat") || n.Contains("floor_upper");
            if (isFloor)
            {
                MeshFilter filter = t.GetComponent<MeshFilter>();
                MeshCollider mc = t.GetComponent<MeshCollider>();
                if (mc == null && filter != null && filter.sharedMesh != null)
                {
                    Undo.AddComponent<MeshCollider>(t.gameObject);
                    mc = t.GetComponent<MeshCollider>();
                    report.AppendLine("ADDED MeshCollider: " + HierarchyPath(t));
                }
                if (mc != null)
                {
                    Undo.RecordObject(mc, "Repair floor collider");
                    bool changed = false;
                    if (filter != null && mc.sharedMesh != filter.sharedMesh) { mc.sharedMesh = filter.sharedMesh; changed = true; }
                    if (!mc.enabled) { mc.enabled = true; changed = true; }
                    if (mc.isTrigger) { mc.isTrigger = false; changed = true; }
                    if (mc.convex) { mc.convex = false; changed = true; }
                    if (changed) { EditorUtility.SetDirty(mc); PrefabUtility.RecordPrefabInstancePropertyModifications(mc); }
                }
                // Include every collider type (including any BoxCollider) on
                // each floor tile in the actual-world-bounds report.
                Collider[] tileColliders = t.GetComponents<Collider>();
                foreach (Collider tileCollider in tileColliders)
                {
                    if (tileCollider == null) continue;
                    Undo.RecordObject(tileCollider, "Repair floor collision");
                    if (!tileCollider.enabled) tileCollider.enabled = true;
                    if (tileCollider.isTrigger) tileCollider.isTrigger = false;
                    EditorUtility.SetDirty(tileCollider);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(tileCollider);
                    if (!floorColliders.Contains(tileCollider)) floorColliders.Add(tileCollider);
                }
            }

            if (n.Contains("cauldron") || n.Contains("barrel") || n.Contains("pot")) props.Add(t);
            HingedDungeonDoor door = t.GetComponent<HingedDungeonDoor>();
            if (door != null) doors.Add(door);
        }

        Physics.SyncTransforms();
        report.AppendLine("FLOOR COLLIDER SURFACES (WORLD BOUNDS)");
        foreach (Collider col in floorColliders)
        {
            if (col == null || !col.enabled) continue;
            MeshFilter floorFilter = col.GetComponent<MeshFilter>();
            Renderer floorRenderer = col.GetComponent<Renderer>();
            string meshBounds = floorFilter != null && floorFilter.sharedMesh != null
                ? " | meshLocalY=[" + floorFilter.sharedMesh.bounds.min.y.ToString("F6") + "," + floorFilter.sharedMesh.bounds.max.y.ToString("F6") + "]"
                : string.Empty;
            string renderBounds = floorRenderer != null
                ? " | rendererWorldY=[" + floorRenderer.bounds.min.y.ToString("F6") + "," + floorRenderer.bounds.max.y.ToString("F6") + "]"
                : string.Empty;
            report.AppendLine("  " + HierarchyPath(col.transform) + " | type=" + col.GetType().Name + " | mesh=" + (col is MeshCollider m && m.sharedMesh != null ? m.sharedMesh.name : "n/a") +
                meshBounds + " | transformY=" + col.transform.position.y.ToString("F6") + " | colliderWorldY=[" + col.bounds.min.y.ToString("F6") + "," + col.bounds.max.y.ToString("F6") + "]" +
                renderBounds + " | enabled=" + col.enabled + " | trigger=" + col.isTrigger);
        }

        report.AppendLine();
        report.AppendLine("MEASURED PROP SNAP (ONLY WHEN VISIBLY BELOW THE NEAREST FLAT FLOOR)");
        int movedProps = 0;
        foreach (Transform prop in props)
        {
            if (prop == null || !prop.gameObject.scene.IsValid()) continue;
            bool nestedPropPart = false;
            for (Transform parent = prop.parent; parent != null; parent = parent.parent)
                if (props.Contains(parent)) { nestedPropPart = true; break; }
            if (nestedPropPart)
            {
                report.AppendLine("  SKIPPED nested prop part (parent is handled once): " + HierarchyPath(prop));
                continue;
            }
            Renderer[] renderers = prop.GetComponentsInChildren<Renderer>(true);
            bool gotBounds = false;
            Bounds b = new Bounds(prop.position, Vector3.zero);
            foreach (Renderer r in renderers)
            {
                if (r == null || !r.enabled) continue;
                if (!gotBounds) { b = r.bounds; gotBounds = true; } else b.Encapsulate(r.bounds);
            }
            if (!gotBounds) continue;
            Collider nearest = null;
            float surfaceY = float.NegativeInfinity;
            float bestVertical = float.MaxValue;
            foreach (Collider floor in floorColliders)
            {
                if (floor == null || !floor.enabled) continue;
                Bounds fb = floor.bounds;
                if (b.center.x < fb.min.x || b.center.x > fb.max.x || b.center.z < fb.min.z || b.center.z > fb.max.z) continue;
                float candidate = fb.max.y;
                float vertical = Mathf.Abs(candidate - b.min.y);
                if (vertical < bestVertical && vertical <= 1.25f)
                { bestVertical = vertical; surfaceY = candidate; nearest = floor; }
            }
            if (nearest == null) { report.AppendLine("  NO FLOOR MATCH: " + HierarchyPath(prop)); continue; }
            float delta = surfaceY + 0.018f - b.min.y;
            if (delta > 0.06f && delta < 1.25f)
            {
                Undo.RecordObject(prop, "Snap sunken dungeon prop to floor");
                prop.position += Vector3.up * delta;
                EditorUtility.SetDirty(prop);
                PrefabUtility.RecordPrefabInstancePropertyModifications(prop);
                movedProps++;
                report.AppendLine("  MOVED +" + delta.ToString("F4") + " Y: " + HierarchyPath(prop) + " | floor=" + surfaceY.ToString("F6"));
            }
            else report.AppendLine("  OK (unchanged): " + HierarchyPath(prop) + " | bottom=" + b.min.y.ToString("F6") + " floor=" + surfaceY.ToString("F6"));
        }

        report.AppendLine();
        report.AppendLine("DOORS");
        foreach (HingedDungeonDoor door in doors)
        {
            if (door == null) continue;
            Undo.RecordObject(door, "Repair hinged dungeon door");
            door.interactionRadius = 1.9f;
            if (door.interaction == null) door.interaction = door.GetComponent<FKeyInteractable>();
            if (door.interaction == null) door.interaction = Undo.AddComponent<FKeyInteractable>(door.gameObject);
            if (door.hingePivot == null)
            {
                foreach (Transform child in door.GetComponentsInChildren<Transform>(true))
                    if (child.name == "Door_Hinge_Pivot") { door.hingePivot = child; break; }
            }
            if (door.hingePivot != null)
            {
                Rigidbody rb = door.hingePivot.GetComponent<Rigidbody>();
                if (rb == null) rb = Undo.AddComponent<Rigidbody>(door.hingePivot.gameObject);
                rb.isKinematic = true; rb.useGravity = false;
                EditorUtility.SetDirty(rb);
                PrefabUtility.RecordPrefabInstancePropertyModifications(rb);
                Collider[] childCols = door.GetComponentsInChildren<Collider>(true);
                foreach (Collider c in childCols)
                {
                    if (c == null) continue;
                    string cn = c.gameObject.name.ToLowerInvariant();
                    if (cn.Contains("interaction") || cn.Contains("trigger") || cn.Contains("zone"))
                    { c.enabled = true; c.isTrigger = true; }
                    else if (c.transform.IsChildOf(door.hingePivot))
                    { c.enabled = true; c.isTrigger = false; }
                }
            }
            bool hasTriggerZone = false;
            foreach (Collider c in door.GetComponentsInChildren<Collider>(true))
                if (c != null && c.enabled && c.isTrigger) { hasTriggerZone = true; break; }
            if (!hasTriggerZone)
            {
                BoxCollider zone = Undo.AddComponent<BoxCollider>(door.gameObject);
                zone.center = new Vector3(0f, 1.55f, 0f);
                zone.size = new Vector3(2.8f, 3.4f, 3.1f);
                zone.isTrigger = true;
                EditorUtility.SetDirty(zone);
                PrefabUtility.RecordPrefabInstancePropertyModifications(zone);
                report.AppendLine("  ADDED missing interaction trigger to " + HierarchyPath(door.transform));
            }
            if (door.interaction != null)
            {
                door.interaction.oneUseOnly = false;
                door.interaction.interactionRadius = 1.9f;
                door.interaction.promptText = door.IsOpen ? "CLOSE DOOR" : "OPEN DOOR";
                door.interaction.RefreshColliderCache();
                EditorUtility.SetDirty(door.interaction);
            }
            EditorUtility.SetDirty(door);
            PrefabUtility.RecordPrefabInstancePropertyModifications(door);
            report.AppendLine("  " + HierarchyPath(door.transform) + " | worldPosition=" + door.transform.position.ToString("F3") + " | yaw=" + door.transform.eulerAngles.y.ToString("F2") +
                " | pivot=" + (door.hingePivot != null ? HierarchyPath(door.hingePivot) : "MISSING") + " | FKeyInteractable=" + (door.interaction != null ? "OK" : "MISSING") + " | radius=" + door.interactionRadius.ToString("F2"));
        }

        report.AppendLine();
        report.AppendLine("COLLISION MATRIX");
        int playerLayer = LayerMask.NameToLayer("Player");
        int defaultLayer = 0;
        if (playerLayer >= 0)
        {
            bool ignored = Physics.GetIgnoreLayerCollision(playerLayer, defaultLayer);
            if (ignored) Physics.IgnoreLayerCollision(playerLayer, defaultLayer, false);
            report.AppendLine("  Player vs Default ignored before repair=" + ignored + "; now=" + Physics.GetIgnoreLayerCollision(playerLayer, defaultLayer));
        }
        else report.AppendLine("  No Player layer found; project default collision matrix left unchanged.");

        report.AppendLine();
        report.AppendLine("SUMMARY: props moved=" + movedProps + ", floor colliders checked=" + floorColliders.Count + ", doors checked=" + doors.Count);
        report.AppendLine("No Environment root transform was shifted. Open Play Mode and verify the written bounds before committing.");
        File.WriteAllText(ReportPath, report.ToString());
        AssetDatabase.ImportAsset(ReportPath);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log(report.ToString());
        EditorUtility.DisplayDialog("Last Pawn Master Repair", "Audit and measured repairs completed. Exact collider bounds and all door results are written to " + ReportPath + ". Please inspect that report and test the scene in Play Mode.", "OK");
    }

    private static string HierarchyPath(Transform t)
    {
        if (t == null) return "<null>";
        string path = t.name;
        while (t.parent != null) { t = t.parent; path = t.name + "/" + path; }
        return path;
    }
}
#endif
