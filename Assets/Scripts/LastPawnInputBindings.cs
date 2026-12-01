using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Small, persistent Input System actions for game-specific controls which are
/// not part of Starter Assets (attack, dodge, dash, interaction, inventory, pause).
/// Defaults: F dodge, E interact/pickup, Tab inventory, Q pause, M map,
/// left mouse attack and left Alt dash. Old default bindings are migrated once.
/// </summary>
public static class LastPawnInputBindings
{
    private const string Prefix = "LastPawn.Binding.";
    private static InputAction dodge, interact, map, attack, dash, inventory, pause;

    private static InputAction Make(string name, string defaultPath)
    {
        var action = new InputAction(name, InputActionType.Button, defaultPath, expectedControlType: "Button");
        string savedPath = PlayerPrefs.GetString(Prefix + name, string.Empty);
        if (!string.IsNullOrEmpty(savedPath))
        {
            try { action.ApplyBindingOverride(0, savedPath); }
            catch (Exception ex) { Debug.LogWarning("Could not load " + name + " binding: " + ex.Message); }
        }
        action.Enable();
        return action;
    }

    private static void Ensure()
    {
        if (dodge != null) return;
        MigrateOldDefault("Interact", "<Keyboard>/f", "<Keyboard>/e");
        MigrateOldDefault("Inventory", "<Keyboard>/e", "<Keyboard>/tab");
        dodge = Make("Dodge", "<Keyboard>/f");
        interact = Make("Interact", "<Keyboard>/e");
        map = Make("Map", "<Keyboard>/m");
        attack = Make("Attack", "<Mouse>/leftButton");
        dash = Make("Dash", "<Keyboard>/leftAlt");
        inventory = Make("Inventory", "<Keyboard>/tab");
        pause = Make("Pause", "<Keyboard>/q");
        PlayerPrefs.Save();
    }

    private static void MigrateOldDefault(string actionName, string oldPath, string newPath)
    {
        string key = Prefix + actionName;
        string savedPath = PlayerPrefs.GetString(key, string.Empty);
        if (string.Equals(savedPath, oldPath, StringComparison.OrdinalIgnoreCase))
            PlayerPrefs.SetString(key, newPath);
    }

    public static bool DodgePressedThisFrame { get { Ensure(); return dodge.WasPressedThisFrame(); } }
    public static bool InteractPressedThisFrame { get { Ensure(); return interact.WasPressedThisFrame(); } }
    public static bool MapPressedThisFrame { get { Ensure(); return map.WasPressedThisFrame(); } }
    public static bool AttackPressedThisFrame { get { Ensure(); return attack.WasPressedThisFrame(); } }
    public static bool DashPressedThisFrame { get { Ensure(); return dash.WasPressedThisFrame(); } }
    public static bool InventoryPressedThisFrame { get { Ensure(); return inventory.WasPressedThisFrame(); } }
    public static bool PausePressedThisFrame { get { Ensure(); return pause.WasPressedThisFrame(); } }

    public static string GetDisplayName(string name)
    {
        Ensure();
        InputAction action = Get(name);
        return action == null ? "—" : action.GetBindingDisplayString(0);
    }

    public static InputAction GetAction(string name)
    {
        Ensure();
        return Get(name);
    }

    private static InputAction Get(string name)
    {
        switch (name)
        {
            case "Dodge": return dodge;
            case "Interact": return interact;
            case "Map": return map;
            case "Attack": return attack;
            case "Dash": return dash;
            case "Inventory": return inventory;
            case "Pause": return pause;
            default: return null;
        }
    }

    public static void BeginRebind(string name, Action<string> completed, Action cancelled = null)
    {
        Ensure();
        InputAction action = Get(name);
        if (action == null || action.bindings.Count == 0) return;
        string previousPath = action.bindings[0].effectivePath;
        action.Disable();
        InputActionRebindingExtensions.RebindingOperation operation = action.PerformInteractiveRebinding(0)
            .WithExpectedControlType("Button")
            .WithCancelingThrough("<Keyboard>/escape")
            .OnComplete(op =>
            {
                op.Dispose();
                action.Enable();
                string newPath = action.bindings[0].effectivePath;
                // Match the HTML menu's conflict-swap behaviour. Only one conflicting
                // The conflicting action is moved to the binding that was just released.
                string[] names = { "Dodge", "Interact", "Map", "Attack", "Dash", "Inventory", "Pause" };
                for (int i = 0; i < names.Length; i++)
                {
                    if (names[i] == name) continue;
                    InputAction other = Get(names[i]);
                    if (other == null || other.bindings.Count == 0) continue;
                    if (string.Equals(other.bindings[0].effectivePath, newPath, StringComparison.OrdinalIgnoreCase))
                    {
                        other.ApplyBindingOverride(0, previousPath);
                        PlayerPrefs.SetString(Prefix + names[i], other.bindings[0].effectivePath);
                        break;
                    }
                }
                PlayerPrefs.SetString(Prefix + name, newPath);
                PlayerPrefs.Save();
                if (completed != null) completed(action.GetBindingDisplayString(0));
            })
            .OnCancel(op =>
            {
                op.Dispose();
                action.Enable();
                if (cancelled != null) cancelled();
            });
        operation.Start();
    }

    public static string GetBindingPath(string name)
    {
        Ensure();
        InputAction action = Get(name);
        return action != null && action.bindings.Count > 0 ? action.bindings[0].effectivePath : string.Empty;
    }

    public static bool SetBindingPath(string name, string path)
    {
        Ensure();
        InputAction action = Get(name);
        if (action == null || action.bindings.Count == 0 || string.IsNullOrEmpty(path)) return false;
        try
        {
            action.ApplyBindingOverride(0, path);
            PlayerPrefs.SetString(Prefix + name, action.bindings[0].effectivePath);
            PlayerPrefs.Save();
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning("Could not apply " + name + " binding: " + ex.Message);
            return false;
        }
    }

    public static void ResetCustomDefaults()
    {
        Ensure();
        Reset(dodge, "Dodge"); Reset(interact, "Interact");
        Reset(map, "Map"); Reset(attack, "Attack"); Reset(dash, "Dash");
        Reset(inventory, "Inventory"); Reset(pause, "Pause");
        PlayerPrefs.Save();
    }

    private static void Reset(InputAction action, string name)
    {
        if (action == null) return;
        action.RemoveAllBindingOverrides();
        PlayerPrefs.DeleteKey(Prefix + name);
    }
}
