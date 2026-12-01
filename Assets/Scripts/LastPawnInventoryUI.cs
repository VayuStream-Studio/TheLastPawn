using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using StarterAssets;

/// <summary>Runtime-built, image-matched inventory panel and persistent 9-slot hotbar.</summary>
[DefaultExecutionOrder(-700)]
public sealed class LastPawnInventoryUI : MonoBehaviour
{
    private static LastPawnInventoryUI instance;
    public static LastPawnInventoryUI Instance => instance;
    public static bool IsOpen => instance != null && instance.isOpen;
    private const int CanvasOrder = 120;
    private Canvas canvas;
    private CanvasGroup panelGroup;
    private GameObject panelRoot;
    private RectTransform gridRoot;
    private Text itemCountText;
    private Text statusText;
    private Text selectedTitle;
    private Text selectedDescription;
    private Button useButton;
    private Text levelValue, damageValue, armorValue, critValue;
    private readonly List<SlotVisual> inventorySlots = new List<SlotVisual>();
    private readonly List<SlotVisual> hotbarSlots = new List<SlotVisual>();
    private LastPawnInventoryModel model;
    private bool isOpen;
    private float previousTimeScale = 1f;
    private bool previousAudioPaused;
    private bool previousCursorVisible;
    private CursorLockMode previousCursorLock;
    private readonly List<Behaviour> suspendedBehaviours = new List<Behaviour>();
    private readonly List<bool> suspendedStates = new List<bool>();
    private int selectedInventorySlot = -1;
    private int selectedHotbarSlot = -1;
    private int selectedEquipmentSlot = -1;
    private LastPawnInventorySlotControl.SlotKind selectedSlotKind = LastPawnInventorySlotControl.SlotKind.Inventory;
    private SlotVisual mainHandVisual;
    private SlotVisual offHandVisual;
    private float lastClickTime;
    private int lastClickedSlot = -1;
    private string lastClickedType;
    private CanvasGroup hotbarGroup;
    private Image dragGhost;
    private string dragType;
    private int dragIndex = -1;
    private string dragItemId;

    private static readonly Color PanelColor = new Color(0.025f, 0.055f, 0.075f, 0.97f);
    private static readonly Color SlotColor = new Color(0.055f, 0.095f, 0.12f, 0.97f);
    private static readonly Color LineColor = new Color(0.25f, 0.36f, 0.42f, 0.85f);
    private static readonly Color Gold = new Color(0.78f, 0.62f, 0.32f, 1f);
    private Font font;

    private sealed class SlotVisual
    {
        public GameObject root;
        public Image frame;
        public Image inner;
        public Image icon;
        public Text count;
        public Text number;
        public Outline selection;
        public LastPawnInventorySlotControl control;
        public bool isHotbar;
        public bool isEquipment;
        public bool isOffHand;
        public int index;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null) return;
        GameObject manager = new GameObject("Last Pawn Inventory UI");
        DontDestroyOnLoad(manager);
        instance = manager.AddComponent<LastPawnInventoryUI>();
    }

    private void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        EnsureEventSystem();
        BuildCanvas();
        SceneManager.sceneLoaded += OnSceneLoaded;
        AttachModel();
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (model != null) model.Changed -= Refresh;
        if (isOpen)
        {
            RestoreGameplay();
            Time.timeScale = previousTimeScale <= 0f ? 1f : previousTimeScale;
            AudioListener.pause = previousAudioPaused;
            Cursor.visible = previousCursorVisible;
            Cursor.lockState = previousCursorLock;
            LastPawnCameraSettings.UIRequiresUnlockedCursor = false;
        }
        if (dragGhost != null) Destroy(dragGhost.gameObject);
        if (instance == this) instance = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureEventSystem();
        AttachModel();
        Refresh();
    }

    private void AttachModel()
    {
        LastPawnInventoryModel next = LastPawnInventoryModel.GetOrCreateForPlayer();
        if (next == model) return;
        if (model != null) model.Changed -= Refresh;
        model = next;
        if (model != null) model.Changed += Refresh;
        Refresh();
    }

    private void Update()
    {
        if (model == null) AttachModel();
        if (LastPawnSettingsMenu.IsPaused) return;
        if (LastPawnInputBindings.InventoryPressedThisFrame)
        {
            if (isOpen) Close(); else Open();
        }
        if (model == null) return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        for (int i = 0; i < 9; i++)
        {
            KeyControl key = GetNumberKey(keyboard, i);
            if (key != null && key.wasPressedThisFrame)
            {
                model.SelectHotbar(i);
                if (isOpen) SelectHotbarItem(i);
            }
        }
    }

    private static KeyControl GetNumberKey(Keyboard keyboard, int index)
    {
        switch (index)
        {
            case 0: return keyboard.digit1Key;
            case 1: return keyboard.digit2Key;
            case 2: return keyboard.digit3Key;
            case 3: return keyboard.digit4Key;
            case 4: return keyboard.digit5Key;
            case 5: return keyboard.digit6Key;
            case 6: return keyboard.digit7Key;
            case 7: return keyboard.digit8Key;
            default: return keyboard.digit9Key;
        }
    }

    private void EnsureEventSystem()
    {
        EventSystem system = EventSystem.current;
        if (system == null) system = FindFirstObjectByType<EventSystem>();
        if (system == null)
        {
            GameObject eventObject = new GameObject("Last Pawn UI Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
            DontDestroyOnLoad(eventObject);
            system = eventObject.GetComponent<EventSystem>();
        }
        InputSystemUIInputModule module = system.GetComponent<InputSystemUIInputModule>();
        if (module == null) module = system.gameObject.AddComponent<InputSystemUIInputModule>();
        BaseInputModule[] modules = system.GetComponents<BaseInputModule>();
        for (int i = 0; i < modules.Length; i++)
            if (modules[i] != null && modules[i] != module) modules[i].enabled = false;
        module.enabled = true;
        if (module.actionsAsset == null) module.AssignDefaultActions();
    }

    private void BuildCanvas()
    {
        GameObject canvasObject = new GameObject("Last Pawn Inventory Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = CanvasOrder;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        BuildHotbar(canvasObject.transform);
        BuildInventoryPanel(canvasObject.transform);
        panelRoot.SetActive(false);
    }

    private void BuildHotbar(Transform parent)
    {
        GameObject bar = MakePanel(parent, "Hotbar Dock", new Color(0.018f, 0.035f, 0.045f, 0.92f));
        RectTransform rect = bar.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, 14f);
        rect.sizeDelta = new Vector2(704f, 88f);
        Outline outline = bar.AddComponent<Outline>(); outline.effectColor = new Color(0.44f, 0.34f, 0.20f, 0.9f); outline.effectDistance = new Vector2(1f, 1f);
        hotbarGroup = bar.AddComponent<CanvasGroup>();
        HorizontalLayoutGroup layout = bar.AddComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(8, 8, 8, 8); layout.spacing = 5;
        layout.childControlWidth = false; layout.childControlHeight = false;
        layout.childForceExpandWidth = false; layout.childForceExpandHeight = false;
        for (int i = 0; i < LastPawnInventoryModel.HotbarCapacity; i++)
        {
            SlotVisual slot = CreateSlot(bar.transform, true, i, 72f);
            hotbarSlots.Add(slot);
        }
    }

    private void BuildInventoryPanel(Transform parent)
    {
        panelRoot = MakePanel(parent, "Inventory Screen", new Color(0.005f, 0.012f, 0.02f, 0.86f));
        Stretch(panelRoot.GetComponent<RectTransform>());
        panelRoot.GetComponent<Image>().raycastTarget = false;
        panelGroup = panelRoot.AddComponent<CanvasGroup>();
        panelGroup.alpha = 1f; panelGroup.interactable = true; panelGroup.blocksRaycasts = true;

        GameObject panel = MakePanel(panelRoot.transform, "Inventory Frame", PanelColor);
        RectTransform pr = panel.GetComponent<RectTransform>();
        pr.anchorMin = new Vector2(0.035f, 0.235f); pr.anchorMax = new Vector2(0.965f, 0.825f);
        pr.offsetMin = Vector2.zero; pr.offsetMax = Vector2.zero;
        Outline outline = panel.AddComponent<Outline>(); outline.effectColor = LineColor; outline.effectDistance = new Vector2(1f, 1f);
        GameObject topLine = MakePanel(panel.transform, "Gold Top Rule", Gold);
        RectTransform tl = topLine.GetComponent<RectTransform>(); tl.anchorMin = new Vector2(0f, 1f); tl.anchorMax = new Vector2(1f, 1f); tl.pivot = new Vector2(0.5f, 1f); tl.sizeDelta = new Vector2(0f, 3f); tl.anchoredPosition = Vector2.zero;

        MakeText(panel.transform, "Inventory", 28, TextAnchor.MiddleLeft, new Color(0.88f, 0.93f, 0.96f), new Vector2(30f, -13f), new Vector2(400f, 54f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        itemCountText = MakeText(panel.transform, "0 / 40 slots", 18, TextAnchor.MiddleRight, new Color(0.54f, 0.66f, 0.72f), new Vector2(-330f, -13f), new Vector2(280f, 48f), new Vector2(1f, 1f), new Vector2(1f, 1f));

        GameObject divider = MakePanel(panel.transform, "Sidebar Divider", new Color(0.22f, 0.32f, 0.37f, 0.9f));
        RectTransform dr = divider.GetComponent<RectTransform>(); dr.anchorMin = new Vector2(0.715f, 0.045f); dr.anchorMax = new Vector2(0.715f, 0.88f); dr.offsetMin = Vector2.zero; dr.offsetMax = Vector2.zero; dr.sizeDelta = new Vector2(1.5f, 0f);

        GameObject gridPanel = new GameObject("Inventory Slots", typeof(RectTransform), typeof(GridLayoutGroup));
        gridPanel.transform.SetParent(panel.transform, false);
        gridRoot = gridPanel.GetComponent<RectTransform>();
        gridRoot.anchorMin = new Vector2(0.018f, 0.055f); gridRoot.anchorMax = new Vector2(0.70f, 0.875f);
        gridRoot.offsetMin = Vector2.zero; gridRoot.offsetMax = Vector2.zero;
        GridLayoutGroup grid = gridPanel.GetComponent<GridLayoutGroup>();
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 8;
        grid.cellSize = new Vector2(94f, 94f); grid.spacing = new Vector2(8f, 8f);
        grid.startCorner = GridLayoutGroup.Corner.UpperLeft; grid.startAxis = GridLayoutGroup.Axis.Horizontal;
        grid.childAlignment = TextAnchor.UpperLeft;
        for (int i = 0; i < LastPawnInventoryModel.InventoryCapacity; i++)
        {
            SlotVisual slot = CreateSlot(gridRoot, false, i, 102f);
            inventorySlots.Add(slot);
        }

        GameObject sidebar = new GameObject("Character and Rarity", typeof(RectTransform)); sidebar.transform.SetParent(panel.transform, false);
        RectTransform sr = sidebar.GetComponent<RectTransform>(); sr.anchorMin = new Vector2(0.735f, 0.045f); sr.anchorMax = new Vector2(0.985f, 0.88f); sr.offsetMin = Vector2.zero; sr.offsetMax = Vector2.zero;
        MakeText(sidebar.transform, "Character", 22, TextAnchor.MiddleLeft, new Color(0.87f, 0.92f, 0.95f), new Vector2(0f, -5f), new Vector2(280f, 35f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        MakeText(sidebar.transform, "EQUIPMENT", 13, TextAnchor.MiddleLeft, Gold, new Vector2(0f, -38f), new Vector2(150f, 20f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        mainHandVisual = CreateEquipmentSlot(sidebar.transform, false);
        offHandVisual = CreateEquipmentSlot(sidebar.transform, true);
        RectTransform mainRect = mainHandVisual.root.GetComponent<RectTransform>();
        mainRect.anchorMin = mainRect.anchorMax = new Vector2(0f, 1f); mainRect.pivot = new Vector2(0f, 1f);
        mainRect.anchoredPosition = new Vector2(0f, -60f); mainRect.sizeDelta = new Vector2(58f, 58f);
        RectTransform offRect = offHandVisual.root.GetComponent<RectTransform>();
        offRect.anchorMin = offRect.anchorMax = new Vector2(0f, 1f); offRect.pivot = new Vector2(0f, 1f);
        offRect.anchoredPosition = new Vector2(78f, -60f); offRect.sizeDelta = new Vector2(58f, 58f);
        levelValue = MakeStatRow(sidebar.transform, "Level", 1, 132f);
        damageValue = MakeStatRow(sidebar.transform, "Damage", 1, 165f);
        armorValue = MakeStatRow(sidebar.transform, "Armor", 0, 198f);
        critValue = MakeStatRow(sidebar.transform, "Crit", 5, 231f, "%");
        MakeText(sidebar.transform, "Rarity", 19, TextAnchor.MiddleLeft, new Color(0.87f, 0.92f, 0.95f), new Vector2(0f, -265f), new Vector2(250f, 30f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        CreateRarityLine(sidebar.transform, "Common", LastPawnItemRarity.Common, -296f);
        CreateRarityLine(sidebar.transform, "Uncommon", LastPawnItemRarity.Uncommon, -323f);
        CreateRarityLine(sidebar.transform, "Rare", LastPawnItemRarity.Rare, -350f);
        CreateRarityLine(sidebar.transform, "Epic", LastPawnItemRarity.Epic, -377f);
        CreateRarityLine(sidebar.transform, "Legendary", LastPawnItemRarity.Legendary, -404f);

        GameObject selectedPanel = MakePanel(sidebar.transform, "Selected Item Details", new Color(0.018f, 0.04f, 0.055f, 0.9f));
        RectTransform spr = selectedPanel.GetComponent<RectTransform>(); spr.anchorMin = new Vector2(0f, 0f); spr.anchorMax = new Vector2(1f, 0f); spr.pivot = new Vector2(0.5f, 0f); spr.sizeDelta = new Vector2(0f, 112f); spr.anchoredPosition = new Vector2(0f, 0f);
        selectedTitle = MakeText(selectedPanel.transform, "Select an item", 17, TextAnchor.MiddleLeft, new Color(0.9f, 0.93f, 0.95f), new Vector2(7f, -6f), new Vector2(250f, 26f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        selectedDescription = MakeText(selectedPanel.transform, "Click a slot to inspect it. Right-click or double-click to use consumables.", 13, TextAnchor.UpperLeft, new Color(0.55f, 0.68f, 0.73f), new Vector2(7f, -34f), new Vector2(260f, 46f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        useButton = MakeButton(selectedPanel.transform, "USE ITEM", UseSelectedItem);
        RectTransform ubr = useButton.GetComponent<RectTransform>(); ubr.anchorMin = new Vector2(1f, 0f); ubr.anchorMax = new Vector2(1f, 0f); ubr.pivot = new Vector2(1f, 0f); ubr.sizeDelta = new Vector2(106f, 30f); ubr.anchoredPosition = new Vector2(-8f, 8f);

        statusText = MakeText(panel.transform, "TAB  CLOSE     •     DRAG TO MOVE / EQUIP     •     RIGHT CLICK TO USE", 13, TextAnchor.MiddleLeft, new Color(0.51f, 0.65f, 0.71f), new Vector2(27f, 9f), new Vector2(900f, 28f), Vector2.zero, Vector2.zero);
    }

    private SlotVisual CreateSlot(Transform parent, bool hotbar, int index, float size)
    {
        GameObject root = MakePanel(parent, hotbar ? "Hotbar Slot " + (index + 1) : "Inventory Slot " + (index + 1), SlotColor);
        LayoutElement layout = root.AddComponent<LayoutElement>(); layout.minWidth = size; layout.minHeight = size; layout.preferredWidth = size; layout.preferredHeight = size;
        Image frame = root.GetComponent<Image>();
        Image inner = MakeImage(root.transform, "Slot Inner", new Color(0.035f, 0.065f, 0.08f, 1f));
        RectTransform ir = inner.rectTransform; ir.anchorMin = new Vector2(0.045f, 0.045f); ir.anchorMax = new Vector2(0.955f, 0.955f); ir.offsetMin = Vector2.zero; ir.offsetMax = Vector2.zero;
        Image icon = MakeImage(root.transform, "Item Icon", Color.white);
        icon.preserveAspect = true; icon.raycastTarget = false;
        RectTransform iconRect = icon.rectTransform; iconRect.anchorMin = new Vector2(0.17f, 0.14f); iconRect.anchorMax = new Vector2(0.83f, 0.86f); iconRect.offsetMin = Vector2.zero; iconRect.offsetMax = Vector2.zero;
        Text count = MakeText(root.transform, string.Empty, hotbar ? 16 : 17, TextAnchor.LowerRight, Color.white, new Vector2(-4f, 2f), new Vector2(39f, 26f), new Vector2(1f, 0f), new Vector2(1f, 0f));
        Text number = MakeText(root.transform, (index + 1).ToString(), 13, TextAnchor.UpperLeft, new Color(0.57f, 0.68f, 0.73f), new Vector2(4f, -3f), new Vector2(23f, 20f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        Outline selection = root.AddComponent<Outline>(); selection.effectColor = Gold; selection.effectDistance = new Vector2(2f, 2f); selection.enabled = false;
        LastPawnInventorySlotControl control = root.AddComponent<LastPawnInventorySlotControl>();
        control.Configure(this, hotbar, index);
        return new SlotVisual { root = root, frame = frame, inner = inner, icon = icon, count = count, number = number, selection = selection, control = control, isHotbar = hotbar, index = index };
    }

    private SlotVisual CreateEquipmentSlot(Transform parent, bool offHand)
    {
        SlotVisual slot = CreateSlot(parent, false, -1, 58f);
        slot.isEquipment = true;
        slot.isOffHand = offHand;
        slot.control.ConfigureEquipment(this, offHand);
        slot.root.name = offHand ? "Off Hand Slot" : "Main Hand Slot";
        slot.number.text = offHand ? "OFF" : "MAIN";
        slot.number.fontSize = 9;
        slot.number.enabled = true;
        return slot;
    }

    private void Refresh()
    {
        if (model == null) return;
        if (itemCountText != null) itemCountText.text = model.UsedSlots + " / 40 slots";
        for (int i = 0; i < inventorySlots.Count; i++)
        {
            LastPawnInventoryModel.ItemStack stack = model.GetSlot(i);
            UpdateSlot(inventorySlots[i], stack != null ? stack.itemId : null, stack != null ? stack.count : 0);
        }
        for (int i = 0; i < hotbarSlots.Count; i++)
        {
            string itemId = model.GetHotbarItem(i);
            UpdateSlot(hotbarSlots[i], itemId, model.GetHotbarCount(i));
            hotbarSlots[i].selection.enabled = i == model.SelectedHotbar;
        }
        if (mainHandVisual != null)
        {
            UpdateSlot(mainHandVisual, model.MainHandItemId, model.MainHandCount);
            mainHandVisual.selection.enabled = selectedSlotKind == LastPawnInventorySlotControl.SlotKind.MainHand;
        }
        if (offHandVisual != null)
        {
            UpdateSlot(offHandVisual, model.ActiveOffHandItemId, model.ActiveOffHandCount);
            offHandVisual.selection.enabled = selectedSlotKind == LastPawnInventorySlotControl.SlotKind.OffHand;
        }
        UpdateStats();
        UpdateSelectedDetails();
    }

    private void UpdateSlot(SlotVisual slot, string itemId, int count)
    {
        LastPawnItemDefinition item = LastPawnInventoryCatalog.Get(itemId);
        bool filled = item != null && count > 0;
        slot.frame.color = filled ? LastPawnInventoryCatalog.GetRarityColor(item.rarity) : LineColor;
        slot.inner.color = SlotColor;
        slot.icon.sprite = filled ? Resources.Load<Sprite>("InventoryIcons/" + item.icon) : null;
        slot.icon.enabled = filled && slot.icon.sprite != null;
        slot.count.text = filled && count > 1 ? count.ToString() : string.Empty;
        slot.number.enabled = slot.isEquipment || slot.isHotbar;
        slot.number.text = slot.isEquipment ? (slot.isOffHand ? "OFF" : "MAIN") : (slot.isHotbar ? (slot.index + 1).ToString() : string.Empty);
    }

    private void UpdateStats()
    {
        PlayerSword sword = FindFirstObjectByType<PlayerSword>();
        PlayerHealth health = FindFirstObjectByType<PlayerHealth>();
        if (levelValue != null) levelValue.text = PlayerPrefs.GetInt("LastPawn.Character.Level", 1).ToString();
        if (damageValue != null) damageValue.text = sword != null ? sword.attackDamage.ToString() : "1";
        if (armorValue != null) armorValue.text = "0";
        // There is no implemented critical-hit stat in the current combat model.
        if (critValue != null) critValue.text = "0%";
    }

    private Text MakeStatRow(Transform parent, string label, int value, float y, string suffix = "")
    {
        MakeText(parent, label, 17, TextAnchor.MiddleLeft, new Color(0.55f, 0.67f, 0.72f), new Vector2(0f, -y), new Vector2(150f, 28f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        return MakeText(parent, value + suffix, 17, TextAnchor.MiddleRight, new Color(0.87f, 0.92f, 0.95f), new Vector2(0f, -y), new Vector2(265f, 28f), new Vector2(0f, 1f), new Vector2(1f, 1f));
    }

    private void CreateRarityLine(Transform parent, string label, LastPawnItemRarity rarity, float y)
    {
        MakeText(parent, label, 17, TextAnchor.MiddleLeft, LastPawnInventoryCatalog.GetRarityColor(rarity), new Vector2(0f, y), new Vector2(250f, 29f), new Vector2(0f, 1f), new Vector2(0f, 1f));
    }

    private void UpdateSelectedDetails()
    {
        string itemId = null;
        int count = 0;
        if (selectedHotbarSlot >= 0 && selectedHotbarSlot < LastPawnInventoryModel.HotbarCapacity)
        {
            itemId = model.GetHotbarItem(selectedHotbarSlot);
            count = model.GetHotbarCount(selectedHotbarSlot);
        }
        else if (selectedInventorySlot >= 0 && selectedInventorySlot < LastPawnInventoryModel.InventoryCapacity)
        {
            LastPawnInventoryModel.ItemStack stack = model.GetSlot(selectedInventorySlot);
            if (stack != null) { itemId = stack.itemId; count = stack.count; }
        }
        else if (selectedEquipmentSlot >= 0)
        {
            LastPawnEquipmentSlot equipmentSlot = selectedEquipmentSlot == 0 ? LastPawnEquipmentSlot.MainHand : LastPawnEquipmentSlot.OffHand;
            LastPawnInventoryModel.ItemStack stack = model.GetEquipmentStack(equipmentSlot);
            if (stack != null) { itemId = stack.itemId; count = stack.count; }
            else if (equipmentSlot == LastPawnEquipmentSlot.OffHand)
            {
                itemId = model.ActiveOffHandItemId;
                count = model.ActiveOffHandCount;
            }
        }

        LastPawnItemDefinition item = LastPawnInventoryCatalog.Get(itemId);
        if (selectedTitle != null) selectedTitle.text = item != null ? item.title + (count > 1 ? "  x" + count : string.Empty) : "Select an item";
        if (selectedDescription != null) selectedDescription.text = item != null ? item.description : "Select an inventory or hotbar item to inspect it. Right-click or double-click consumables to use them.";
        if (useButton != null) useButton.interactable = item != null && item.kind == LastPawnItemKind.Consumable;
    }

    internal void HandleSlotClick(LastPawnInventorySlotControl.SlotClickArgs args)
    {
        if (model == null) return;
        selectedSlotKind = args.kind;
        if (args.kind == LastPawnInventorySlotControl.SlotKind.Hotbar)
        {
            selectedHotbarSlot = args.index;
            selectedInventorySlot = -1;
            selectedEquipmentSlot = -1;
            model.SelectHotbar(args.index);
            if (args.button == PointerEventData.InputButton.Right) model.UseHotbarSlot(args.index);
        }
        else if (args.kind == LastPawnInventorySlotControl.SlotKind.Inventory)
        {
            selectedInventorySlot = args.index;
            selectedHotbarSlot = -1;
            selectedEquipmentSlot = -1;
            if (args.button == PointerEventData.InputButton.Right) model.UseInventorySlot(args.index);
            else
            {
                float now = Time.unscaledTime;
                if (lastClickedSlot == args.index && lastClickedType == "inventory" && now - lastClickTime <= 0.32f)
                    model.UseInventorySlot(args.index);
                lastClickTime = now; lastClickedSlot = args.index; lastClickedType = "inventory";
            }
        }
        else
        {
            selectedInventorySlot = -1;
            selectedHotbarSlot = -1;
            selectedEquipmentSlot = args.kind == LastPawnInventorySlotControl.SlotKind.MainHand ? 0 : 1;
            if (args.button == PointerEventData.InputButton.Right)
            {
                if (selectedEquipmentSlot == 1 && model.OffHandItemId == null && model.ActiveOffHandItemId != null)
                    model.UseHotbarSlot(model.SelectedHotbar);
                else
                    model.UseEquipmentSlot(selectedEquipmentSlot == 0 ? LastPawnEquipmentSlot.MainHand : LastPawnEquipmentSlot.OffHand);
            }
        }
        Refresh();
    }

    private void SelectHotbarItem(int index)
    {
        selectedHotbarSlot = index;
        selectedInventorySlot = -1;
        selectedEquipmentSlot = -1;
        selectedSlotKind = LastPawnInventorySlotControl.SlotKind.Hotbar;
        UpdateSelectedDetails();
        Refresh();
    }

    private void UseSelectedItem()
    {
        if (model == null) return;
        bool used = false;
        if (selectedHotbarSlot >= 0 && selectedHotbarSlot < LastPawnInventoryModel.HotbarCapacity)
            used = model.UseHotbarSlot(selectedHotbarSlot);
        else if (selectedInventorySlot >= 0 && selectedInventorySlot < LastPawnInventoryModel.InventoryCapacity)
            used = model.UseInventorySlot(selectedInventorySlot);
        else if (selectedEquipmentSlot >= 0)
        {
            if (selectedEquipmentSlot == 1 && model.OffHandItemId == null && model.ActiveOffHandItemId != null)
                used = model.UseHotbarSlot(model.SelectedHotbar);
            else
                used = model.UseEquipmentSlot(selectedEquipmentSlot == 0 ? LastPawnEquipmentSlot.MainHand : LastPawnEquipmentSlot.OffHand);
        }
        if (statusText != null) statusText.text = used ? "ITEM USED" : "ITEM CANNOT BE USED RIGHT NOW";
        Refresh();
    }

    internal void BeginDrag(LastPawnInventorySlotControl.SlotKind kind, int index, PointerEventData eventData)
    {
        if (model == null) return;
        dragType = kind.ToString();
        dragIndex = index;
        // The selected hotbar consumable is the active visual off-hand while the
        // physical Off Hand slot is empty. Dragging that visual moves its real
        // hotbar stack rather than trying to transfer a non-existent copy.
        if (kind == LastPawnInventorySlotControl.SlotKind.OffHand &&
            model.OffHandItemId == null && model.ActiveOffHandItemId != null)
        {
            dragType = LastPawnInventorySlotControl.SlotKind.Hotbar.ToString();
            dragIndex = model.SelectedHotbar;
            dragItemId = model.ActiveOffHandItemId;
        }
        else if (kind == LastPawnInventorySlotControl.SlotKind.Hotbar)
            dragItemId = model.GetHotbarItem(index);
        else if (kind == LastPawnInventorySlotControl.SlotKind.Inventory)
            dragItemId = model.GetSlot(index) != null ? model.GetSlot(index).itemId : null;
        else
        {
            LastPawnEquipmentSlot equipmentSlot = kind == LastPawnInventorySlotControl.SlotKind.MainHand ? LastPawnEquipmentSlot.MainHand : LastPawnEquipmentSlot.OffHand;
            LastPawnInventoryModel.ItemStack stack = model.GetEquipmentStack(equipmentSlot);
            dragItemId = stack != null ? stack.itemId : null;
        }
        if (string.IsNullOrEmpty(dragItemId)) { dragType = null; return; }
        if (dragGhost == null)
        {
            GameObject ghost = new GameObject("Inventory Drag Ghost", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            ghost.transform.SetParent(canvas.transform, false);
            dragGhost = ghost.GetComponent<Image>(); dragGhost.raycastTarget = false; dragGhost.color = new Color(1f, 1f, 1f, 0.82f);
            RectTransform r = dragGhost.rectTransform; r.sizeDelta = new Vector2(70f, 70f);
        }
        LastPawnItemDefinition item = LastPawnInventoryCatalog.Get(dragItemId);
        dragGhost.sprite = item != null ? Resources.Load<Sprite>("InventoryIcons/" + item.icon) : null;
        dragGhost.enabled = dragGhost.sprite != null;
        UpdateDrag(eventData);
    }

    internal void UpdateDrag(PointerEventData eventData)
    {
        if (dragGhost != null && dragGhost.enabled) dragGhost.rectTransform.position = eventData.position;
    }

    internal void EndDrag()
    {
        if (dragGhost != null) dragGhost.enabled = false;
        dragType = null; dragIndex = -1; dragItemId = null;
    }

    internal void DropOn(LastPawnInventorySlotControl.SlotKind targetKind, int targetIndex)
    {
        if (model == null || string.IsNullOrEmpty(dragType)) return;
        LastPawnInventorySlotControl.SlotKind sourceKind;
        if (!Enum.TryParse(dragType, out sourceKind)) { EndDrag(); return; }
        if (sourceKind == targetKind && sourceKind == LastPawnInventorySlotControl.SlotKind.Inventory)
            model.MoveInventorySlot(dragIndex, targetIndex);
        else if (sourceKind == targetKind && sourceKind == LastPawnInventorySlotControl.SlotKind.Hotbar)
            model.MoveHotbarSlot(dragIndex, targetIndex);
        else if (sourceKind == LastPawnInventorySlotControl.SlotKind.Inventory && targetKind == LastPawnInventorySlotControl.SlotKind.Hotbar)
            model.MoveInventoryToHotbar(dragIndex, targetIndex);
        else if (sourceKind == LastPawnInventorySlotControl.SlotKind.Hotbar && targetKind == LastPawnInventorySlotControl.SlotKind.Inventory)
            model.MoveHotbarToInventory(dragIndex, targetIndex);
        else if (sourceKind == LastPawnInventorySlotControl.SlotKind.Inventory && IsEquipmentKind(targetKind))
            model.MoveInventoryToEquipment(dragIndex, GetEquipmentSlot(targetKind));
        else if (sourceKind == LastPawnInventorySlotControl.SlotKind.Hotbar && IsEquipmentKind(targetKind))
            model.MoveHotbarToEquipment(dragIndex, GetEquipmentSlot(targetKind));
        else if (IsEquipmentKind(sourceKind) && targetKind == LastPawnInventorySlotControl.SlotKind.Inventory)
            model.MoveEquipmentToInventory(GetEquipmentSlot(sourceKind), targetIndex);
        else if (IsEquipmentKind(sourceKind) && targetKind == LastPawnInventorySlotControl.SlotKind.Hotbar)
            model.MoveEquipmentToHotbar(GetEquipmentSlot(sourceKind), targetIndex);
        else if (IsEquipmentKind(sourceKind) && IsEquipmentKind(targetKind))
            model.MoveEquipmentSlot(GetEquipmentSlot(sourceKind), GetEquipmentSlot(targetKind));
        EndDrag();
        Refresh();
    }

    private static bool IsEquipmentKind(LastPawnInventorySlotControl.SlotKind kind)
    {
        return kind == LastPawnInventorySlotControl.SlotKind.MainHand || kind == LastPawnInventorySlotControl.SlotKind.OffHand;
    }

    private static LastPawnEquipmentSlot GetEquipmentSlot(LastPawnInventorySlotControl.SlotKind kind)
    {
        return kind == LastPawnInventorySlotControl.SlotKind.MainHand ? LastPawnEquipmentSlot.MainHand : LastPawnEquipmentSlot.OffHand;
    }

    private void Open()
    {
        if (isOpen || model == null || LastPawnSettingsMenu.IsPaused) return;
        isOpen = true;
        canvas.sortingOrder = 900;
        previousTimeScale = Time.timeScale;
        previousAudioPaused = AudioListener.pause;
        previousCursorVisible = Cursor.visible;
        previousCursorLock = Cursor.lockState;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        SuspendGameplay();
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        panelRoot.SetActive(true);
        if (panelGroup != null) { panelGroup.alpha = 1f; panelGroup.interactable = true; panelGroup.blocksRaycasts = true; }
        if (hotbarGroup != null) { hotbarGroup.interactable = true; hotbarGroup.blocksRaycasts = true; hotbarGroup.transform.SetAsLastSibling(); }
        LastPawnCameraSettings.UIRequiresUnlockedCursor = true;
        Refresh();
    }

    public void CloseFromExternal()
    {
        if (isOpen) Close();
    }

    private void Close()
    {
        if (!isOpen) return;
        isOpen = false;
        canvas.sortingOrder = CanvasOrder;
        panelRoot.SetActive(false);
        Time.timeScale = previousTimeScale <= 0f ? 1f : previousTimeScale;
        AudioListener.pause = LastPawnSettingsMenu.IsPaused ? true : previousAudioPaused;
        RestoreGameplay();
        LastPawnCameraSettings.UIRequiresUnlockedCursor = false;
        Cursor.visible = previousCursorVisible;
        Cursor.lockState = previousCursorLock;
    }

    private void SuspendGameplay()
    {
        StarterAssetsInputs inputs = FindFirstObjectByType<StarterAssetsInputs>();
        if (inputs != null) { inputs.move = Vector2.zero; inputs.look = Vector2.zero; inputs.jump = false; inputs.sprint = false; }
        suspendedBehaviours.Clear(); suspendedStates.Clear();
        Type[] pauseTypes = {
            typeof(FirstPersonController), typeof(PlayerInput), typeof(PlayerSword), typeof(PlayerDodge),
            typeof(PlayerInteractionPrompt), typeof(InteractiveDungeonMap), typeof(PlayerStaminaDash),
            typeof(CameraHeadBob), typeof(CameraShake)
        };
        MonoBehaviour[] behaviours = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        HashSet<Behaviour> seen = new HashSet<Behaviour>();
        for (int i = 0; i < behaviours.Length; i++)
        {
            Behaviour b = behaviours[i];
            if (b == null || !b.gameObject.scene.IsValid() || !b.gameObject.scene.isLoaded) continue;
            bool match = false;
            for (int j = 0; j < pauseTypes.Length; j++) if (pauseTypes[j].IsInstanceOfType(b)) { match = true; break; }
            if (!match || !seen.Add(b)) continue;
            suspendedBehaviours.Add(b); suspendedStates.Add(b.enabled); b.enabled = false;
        }
    }

    private void RestoreGameplay()
    {
        for (int i = 0; i < suspendedBehaviours.Count; i++)
            if (suspendedBehaviours[i] != null) suspendedBehaviours[i].enabled = suspendedStates[i];
        suspendedBehaviours.Clear(); suspendedStates.Clear();
        StarterAssetsInputs inputs = FindFirstObjectByType<StarterAssetsInputs>();
        if (inputs != null) { inputs.move = Vector2.zero; inputs.look = Vector2.zero; inputs.jump = false; inputs.sprint = false; }
    }

    private GameObject MakePanel(Transform parent, string name, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image)); go.transform.SetParent(parent, false); go.GetComponent<Image>().color = color; return go;
    }

    private Image MakeImage(Transform parent, string name, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)); go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>(); image.color = color; return image;
    }

    private Text MakeText(Transform parent, string value, int size, TextAnchor alignment, Color color, Vector2 position, Vector2 dimensions, Vector2 anchorMin, Vector2 anchorMax)
    {
        GameObject go = new GameObject("Text - " + value, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text)); go.transform.SetParent(parent, false);
        Text text = go.GetComponent<Text>(); text.font = font; text.text = value; text.fontSize = size; text.alignment = alignment; text.color = color;
        text.raycastTarget = false; text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
        RectTransform r = text.rectTransform; r.anchorMin = anchorMin; r.anchorMax = anchorMax; r.pivot = new Vector2(anchorMin.x == anchorMax.x ? anchorMin.x : 0.5f, anchorMin.y == anchorMax.y ? anchorMin.y : 0.5f); r.anchoredPosition = position; r.sizeDelta = dimensions;
        return text;
    }

    private Button MakeButton(Transform parent, string label, Action action)
    {
        GameObject go = new GameObject(label + " Button", typeof(RectTransform), typeof(Image), typeof(Button)); go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>(); image.color = new Color(0.10f, 0.19f, 0.24f, 1f);
        Button button = go.GetComponent<Button>(); button.targetGraphic = image; button.onClick.AddListener(() => action());
        ColorBlock colors = button.colors; colors.normalColor = new Color(0.10f, 0.19f, 0.24f, 1f); colors.highlightedColor = new Color(0.20f, 0.34f, 0.38f, 1f); colors.pressedColor = new Color(0.05f, 0.12f, 0.15f, 1f); button.colors = colors;
        Text text = MakeText(go.transform, label, 14, TextAnchor.MiddleCenter, new Color(0.88f, 0.93f, 0.95f), Vector2.zero, Vector2.zero, Vector2.zero, Vector2.one); Stretch(text.rectTransform);
        return button;
    }

    private static void Stretch(RectTransform rect)
    { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero; }
}
