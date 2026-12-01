using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>Runtime-built chest loot window. Items transfer only when the player presses TAKE.</summary>
[DefaultExecutionOrder(-650)]
public sealed class LastPawnChestLootUI : MonoBehaviour
{
    private static LastPawnChestLootUI instance;
    private Canvas canvas;
    private GameObject root;
    private RectTransform rowsRoot;
    private LowPolyWorldInteractable activeChest;
    private float previousTimeScale = 1f;
    private bool previousCursorVisible;
    private CursorLockMode previousCursorLock;
    private Font font;
    private int openedFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null) return;
        GameObject go = new GameObject("Last Pawn Chest Loot UI");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<LastPawnChestLootUI>();
    }

    private void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        if (EventSystem.current == null)
        {
            GameObject es = new GameObject("Last Pawn Chest UI Event System", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
            DontDestroyOnLoad(es);
            es.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>().AssignDefaultActions();
        }
        Build();
    }

    private void Update()
    {
        if (root == null || !root.activeSelf) return;
        Keyboard keyboard = Keyboard.current;
        if (Time.frameCount > openedFrame && keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.fKey.wasPressedThisFrame)) Close();
    }

    public static void Show(LowPolyWorldInteractable chest)
    {
        if (chest == null || instance == null) return;
        instance.Open(chest);
    }

    private void Build()
    {
        GameObject canvasGo = new GameObject("Chest Loot Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1050;
        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        root = Panel(canvasGo.transform, "Chest Loot Panel", new Color(0.018f, 0.035f, 0.045f, 0.97f));
        RectTransform rt = root.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(650, 510);
        Text title = Label(root.transform, "CHEST CONTENTS", 28, new Vector2(0, -34), new Vector2(580, 48), TextAnchor.MiddleCenter);
        title.color = new Color(0.86f, 0.72f, 0.45f);
        rowsRoot = new GameObject("Loot Rows", typeof(RectTransform), typeof(VerticalLayoutGroup)).GetComponent<RectTransform>();
        rowsRoot.SetParent(root.transform, false);
        rowsRoot.anchorMin = new Vector2(0.08f, 0.2f); rowsRoot.anchorMax = new Vector2(0.92f, 0.82f);
        rowsRoot.offsetMin = Vector2.zero; rowsRoot.offsetMax = Vector2.zero;
        VerticalLayoutGroup layout = rowsRoot.GetComponent<VerticalLayoutGroup>();
        layout.spacing = 9; layout.childControlHeight = true; layout.childControlWidth = true; layout.childForceExpandHeight = false; layout.childForceExpandWidth = true;
        Button close = MakeButton(root.transform, "CLOSE  [F / ESC]", Close, new Vector2(0, 35), new Vector2(230, 48));
        close.transform.SetAsLastSibling();
        root.SetActive(false);
    }

    private void Open(LowPolyWorldInteractable chest)
    {
        if (LastPawnSettingsMenu.IsPaused) return;
        if (LastPawnInventoryUI.IsOpen && LastPawnInventoryUI.Instance != null) LastPawnInventoryUI.Instance.CloseFromExternal();
        activeChest = chest;
        openedFrame = Time.frameCount;
        previousTimeScale = Time.timeScale;
        previousCursorVisible = Cursor.visible;
        previousCursorLock = Cursor.lockState;
        Time.timeScale = 0f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        LastPawnCameraSettings.UIRequiresUnlockedCursor = true;
        Refresh();
        root.SetActive(true);
    }

    private void Refresh()
    {
        for (int i = rowsRoot.childCount - 1; i >= 0; i--) Destroy(rowsRoot.GetChild(i).gameObject);
        if (activeChest == null) return;
        bool any = false;
        for (int i = 0; i < activeChest.Loot.Count; i++)
        {
            LowPolyWorldInteractable.ChestLootEntry entry = activeChest.Loot[i];
            LastPawnItemDefinition def = LastPawnInventoryCatalog.Get(entry.itemId);
            if (def == null || entry.count <= 0) continue;
            any = true;
            string itemId = entry.itemId;
            int amount = entry.count;
            GameObject row = Panel(rowsRoot, "Loot - " + def.title, new Color(0.055f, 0.085f, 0.10f, 1f));
            row.GetComponent<LayoutElement>().preferredHeight = 62;
            Label(row.transform, def.title + "  x" + amount, 17, new Vector2(12, 0), new Vector2(360, 58), TextAnchor.MiddleLeft).color = LastPawnInventoryCatalog.GetRarityColor(def.rarity);
            MakeButton(row.transform, "TAKE", () => Take(itemId, amount), new Vector2(-75, 0), new Vector2(120, 42));
        }
        if (!any) Label(rowsRoot, "This chest is empty.", 18, Vector2.zero, new Vector2(560, 60), TextAnchor.MiddleCenter);
    }

    private void Take(string itemId, int amount)
    {
        if (activeChest == null) return;
        LastPawnInventoryModel inventory = LastPawnInventoryModel.GetOrCreateForPlayer();
        if (inventory == null || !inventory.CanAddItem(itemId, amount))
        {
            Debug.Log("Inventory is full. Make room before taking this loot.");
            return;
        }
        if (inventory.AddItem(itemId, amount)) activeChest.RemoveLoot(itemId, amount);
        Refresh();
        if (activeChest == null || activeChest.Loot.Count == 0) Close();
    }

    private void Close()
    {
        if (root == null || !root.activeSelf) return;
        root.SetActive(false);
        Time.timeScale = previousTimeScale <= 0f ? 1f : previousTimeScale;
        Cursor.visible = previousCursorVisible;
        Cursor.lockState = previousCursorLock;
        LastPawnCameraSettings.UIRequiresUnlockedCursor = false;
        activeChest = null;
    }

    private GameObject Panel(Transform parent, string name, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
        go.transform.SetParent(parent, false); go.GetComponent<Image>().color = color;
        return go;
    }
    private Text Label(Transform parent, string value, int size, Vector2 pos, Vector2 dimensions, TextAnchor anchor)
    {
        GameObject go = new GameObject("Text - " + value, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false); RectTransform rt = go.GetComponent<RectTransform>(); rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.anchoredPosition = pos; rt.sizeDelta = dimensions;
        Text t = go.GetComponent<Text>(); t.font = font; t.text = value; t.fontSize = size; t.alignment = anchor; t.color = Color.white; t.raycastTarget = false; return t;
    }
    private Button MakeButton(Transform parent, string caption, UnityEngine.Events.UnityAction action, Vector2 pos, Vector2 dimensions)
    {
        GameObject go = new GameObject("Button - " + caption, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false); RectTransform rt = go.GetComponent<RectTransform>(); rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.anchoredPosition = pos; rt.sizeDelta = dimensions;
        Image image = go.GetComponent<Image>(); image.color = new Color(0.22f, 0.18f, 0.12f, 1f);
        Button button = go.GetComponent<Button>(); button.onClick.AddListener(action);
        Label(go.transform, caption, 15, Vector2.zero, dimensions, TextAnchor.MiddleCenter);
        return button;
    }
}
