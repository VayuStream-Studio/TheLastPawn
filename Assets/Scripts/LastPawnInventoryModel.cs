using System;
using System.Collections.Generic;
using UnityEngine;

public enum LastPawnItemRarity { Common, Uncommon, Rare, Epic, Legendary }
public enum LastPawnItemKind { Equipment, Consumable, Material, Key }
public enum LastPawnEquipmentSlot { MainHand, OffHand }

[Serializable]
public sealed class LastPawnItemDefinition
{
    public string id;
    public string title;
    public string icon;
    public LastPawnItemRarity rarity;
    public LastPawnItemKind kind;
    public int maxStack;
    public string description;
    public int healAmount;
    public float staminaAmount;
}

public static class LastPawnInventoryCatalog
{
    private static readonly Dictionary<string, LastPawnItemDefinition> Items = new Dictionary<string, LastPawnItemDefinition>
    {
        { "light_sword", new LastPawnItemDefinition { id="light_sword", title="Light Sword", icon="sword", rarity=LastPawnItemRarity.Rare, kind=LastPawnItemKind.Equipment, maxStack=1, description="Your equipped melee weapon. Left click to attack." } },
        { "health_tonic", new LastPawnItemDefinition { id="health_tonic", title="Health Tonic", icon="health_tonic", rarity=LastPawnItemRarity.Common, kind=LastPawnItemKind.Consumable, maxStack=20, healAmount=20, description="Restores up to 20 health when used." } },
        { "stamina_flask", new LastPawnItemDefinition { id="stamina_flask", title="Stamina Flask", icon="stamina_flask", rarity=LastPawnItemRarity.Uncommon, kind=LastPawnItemKind.Consumable, maxStack=20, staminaAmount=35f, description="Restores 35 points of sprint and dash stamina." } },
        { "crystal_shard", new LastPawnItemDefinition { id="crystal_shard", title="Crystal Shard", icon="crystal", rarity=LastPawnItemRarity.Rare, kind=LastPawnItemKind.Material, maxStack=99, description="A fragment of condensed dungeon crystal." } },
        { "ancient_key", new LastPawnItemDefinition { id="ancient_key", title="Ancient Key", icon="key", rarity=LastPawnItemRarity.Epic, kind=LastPawnItemKind.Key, maxStack=10, description="An old iron key. A lock may require it later." } },
        { "sealed_bomb", new LastPawnItemDefinition { id="sealed_bomb", title="Sealed Bomb", icon="bomb", rarity=LastPawnItemRarity.Epic, kind=LastPawnItemKind.Material, maxStack=10, description="A volatile relic awaiting a combat-use system." } },
        { "ale_mug", new LastPawnItemDefinition { id="ale_mug", title="Ale Mug", icon="mug", rarity=LastPawnItemRarity.Common, kind=LastPawnItemKind.Material, maxStack=20, description="A sealed travel ration. Kept as an inventory item." } },
        { "old_scroll", new LastPawnItemDefinition { id="old_scroll", title="Old Scroll", icon="scroll", rarity=LastPawnItemRarity.Uncommon, kind=LastPawnItemKind.Material, maxStack=20, description="A weathered scrap of writing." } },
        { "water_drop", new LastPawnItemDefinition { id="water_drop", title="Water Drop", icon="water_drop", rarity=LastPawnItemRarity.Uncommon, kind=LastPawnItemKind.Material, maxStack=99, description="A purified drop of water." } },
        { "focus_orb", new LastPawnItemDefinition { id="focus_orb", title="Focus Orb", icon="orb", rarity=LastPawnItemRarity.Epic, kind=LastPawnItemKind.Material, maxStack=10, description="A faintly humming magical orb." } },
        { "iron_shield", new LastPawnItemDefinition { id="iron_shield", title="Iron Shield", icon="shield", rarity=LastPawnItemRarity.Rare, kind=LastPawnItemKind.Equipment, maxStack=1, description="A defensive relic. Equipment stats are not yet implemented." } },
        { "silver_ring", new LastPawnItemDefinition { id="silver_ring", title="Silver Ring", icon="ring", rarity=LastPawnItemRarity.Epic, kind=LastPawnItemKind.Equipment, maxStack=1, description="An engraved ring. Its equipment bonus is not configured in this build." } }
    };

    public static LastPawnItemDefinition Get(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        LastPawnItemDefinition item;
        return Items.TryGetValue(id, out item) ? item : null;
    }

    public static Color GetRarityColor(LastPawnItemRarity rarity)
    {
        switch (rarity)
        {
            case LastPawnItemRarity.Uncommon: return new Color(0.28f, 0.78f, 0.42f, 1f);
            case LastPawnItemRarity.Rare: return new Color(0.24f, 0.48f, 0.95f, 1f);
            case LastPawnItemRarity.Epic: return new Color(0.68f, 0.30f, 0.94f, 1f);
            case LastPawnItemRarity.Legendary: return new Color(0.98f, 0.54f, 0.15f, 1f);
            default: return new Color(0.55f, 0.62f, 0.68f, 1f);
        }
    }
}

/// <summary>40 inventory slots plus nine physical hotbar stacks, persisted with legacy-save migration.</summary>
[DisallowMultipleComponent]
public sealed class LastPawnInventoryModel : MonoBehaviour
{
    public const int InventoryCapacity = 40;
    public const int HotbarCapacity = 9;
    private const string SaveKey = "LastPawn.Inventory.v1";
    private static LastPawnInventoryModel current;

    [Serializable] public sealed class ItemStack
    {
        public string itemId;
        public int count;
    }

    [Serializable] private sealed class SaveData
    {
        public List<ItemStack> slots;
        // Legacy v1 saves stored hotbar item IDs as references into the inventory.
        public string[] hotbar;
        // New saves store independent stacks in the hotbar.
        public ItemStack[] hotbarStacks;
        public ItemStack mainHand;
        public ItemStack offHand;
        public int equipmentSchema;
        public int selectedHotbar;
    }

    [SerializeField] private List<ItemStack> slots = new List<ItemStack>(InventoryCapacity);
    [SerializeField] private ItemStack[] hotbarSlots = new ItemStack[HotbarCapacity];
    [SerializeField] private ItemStack mainHandSlot;
    [SerializeField] private ItemStack offHandSlot;
    [SerializeField] private int selectedHotbar;

    public static LastPawnInventoryModel Current => current;
    public int SelectedHotbar => selectedHotbar;
    public string SelectedHotbarItemId => GetHotbarItem(selectedHotbar);
    public string MainHandItemId => mainHandSlot != null ? mainHandSlot.itemId : null;
    public int MainHandCount => mainHandSlot != null ? mainHandSlot.count : 0;
    public string OffHandItemId => offHandSlot != null ? offHandSlot.itemId : null;
    public int OffHandCount => offHandSlot != null ? offHandSlot.count : 0;
    public string ActiveOffHandItemId
    {
        get
        {
            if (offHandSlot != null) return offHandSlot.itemId;
            LastPawnItemDefinition selected = LastPawnInventoryCatalog.Get(SelectedHotbarItemId);
            return selected != null && selected.kind == LastPawnItemKind.Consumable ? selected.id : null;
        }
    }
    public int ActiveOffHandCount
    {
        get
        {
            if (offHandSlot != null) return offHandSlot.count;
            return LastPawnInventoryCatalog.Get(ActiveOffHandItemId) != null ? GetHotbarCount(selectedHotbar) : 0;
        }
    }
    public event Action Changed;

    private void Awake()
    {
        current = this;
        EnsureShape();
        Load();
    }

    private void OnDestroy()
    {
        if (current == this) current = null;
    }

    public static LastPawnInventoryModel GetOrCreateForPlayer()
    {
        if (current != null) return current;
        PlayerHealth health = UnityEngine.Object.FindFirstObjectByType<PlayerHealth>();
        GameObject player = health != null ? health.gameObject : null;
        if (player == null)
        {
            try { player = GameObject.FindGameObjectWithTag("Player"); }
            catch (UnityException) { }
        }
        if (player == null) return null;
        LastPawnInventoryModel model = player.GetComponent<LastPawnInventoryModel>();
        if (model == null) model = player.AddComponent<LastPawnInventoryModel>();
        current = model;
        return model;
    }

    private void EnsureShape()
    {
        if (slots == null) slots = new List<ItemStack>();
        while (slots.Count < InventoryCapacity) slots.Add(null);
        if (slots.Count > InventoryCapacity) slots.RemoveRange(InventoryCapacity, slots.Count - InventoryCapacity);
        if (hotbarSlots == null || hotbarSlots.Length != HotbarCapacity)
        {
            ItemStack[] resized = new ItemStack[HotbarCapacity];
            if (hotbarSlots != null) Array.Copy(hotbarSlots, resized, Mathf.Min(hotbarSlots.Length, resized.Length));
            hotbarSlots = resized;
        }
        selectedHotbar = Mathf.Clamp(selectedHotbar, 0, HotbarCapacity - 1);
    }

    private void Load()
    {
        string json = PlayerPrefs.GetString(SaveKey, string.Empty);
        if (!string.IsNullOrEmpty(json))
        {
            try
            {
                SaveData data = JsonUtility.FromJson<SaveData>(json);
                if (data != null && data.slots != null)
                {
                    slots = data.slots;
                    selectedHotbar = Mathf.Clamp(data.selectedHotbar, 0, HotbarCapacity - 1);
                    if (data.hotbarStacks != null && data.hotbarStacks.Length > 0)
                    {
                        hotbarSlots = data.hotbarStacks;
                    }
                    else
                    {
                        hotbarSlots = new ItemStack[HotbarCapacity];
                        MigrateLegacyHotbar(data.hotbar);
                    }
                    mainHandSlot = data.mainHand;
                    offHandSlot = data.offHand;
                    EnsureShape();
                    if (data.equipmentSchema < 1)
                        MigrateLegacyEquipment();
                    SanitizeLoadedInventory();
                    Save();
                    return;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Inventory save could not be read; starting a clean inventory. " + ex.Message);
            }
        }

        EnsureShape();
        // Starter items are physically stored in the hotbar, never duplicated in inventory.
        slots[0] = null;
        slots[1] = null;
        mainHandSlot = new ItemStack { itemId = "light_sword", count = 1 };
        offHandSlot = null;
        hotbarSlots[0] = null;
        hotbarSlots[4] = new ItemStack { itemId = "health_tonic", count = 2 };
        selectedHotbar = 4;
        Save();
    }

    private void MigrateLegacyHotbar(string[] legacyHotbar)
    {
        if (legacyHotbar == null) return;
        HashSet<string> migratedIds = new HashSet<string>();
        for (int hotbarIndex = 0; hotbarIndex < Mathf.Min(legacyHotbar.Length, HotbarCapacity); hotbarIndex++)
        {
            string itemId = legacyHotbar[hotbarIndex];
            if (string.IsNullOrEmpty(itemId) || !migratedIds.Add(itemId)) continue;
            for (int inventoryIndex = 0; inventoryIndex < slots.Count; inventoryIndex++)
            {
                ItemStack stack = slots[inventoryIndex];
                if (stack == null || stack.itemId != itemId || stack.count <= 0) continue;
                hotbarSlots[hotbarIndex] = new ItemStack { itemId = stack.itemId, count = stack.count };
                slots[inventoryIndex] = null;
                break;
            }
        }
    }

    private void MigrateLegacyEquipment()
    {
        // Older saves treated Light Sword as an ordinary hotbar stack. Move that
        // physical stack into Main Hand exactly once; never copy it.
        if (mainHandSlot == null)
        {
            for (int i = 0; i < hotbarSlots.Length; i++)
            {
                if (hotbarSlots[i] == null || hotbarSlots[i].itemId != "light_sword") continue;
                mainHandSlot = hotbarSlots[i];
                hotbarSlots[i] = null;
                break;
            }
        }
        if (mainHandSlot == null)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i] == null || slots[i].itemId != "light_sword") continue;
                mainHandSlot = slots[i];
                slots[i] = null;
                break;
            }
        }
        if (GetHotbarItem(selectedHotbar) == null)
        {
            for (int i = 0; i < hotbarSlots.Length; i++)
            {
                LastPawnItemDefinition definition = LastPawnInventoryCatalog.Get(GetHotbarItem(i));
                if (definition != null && definition.kind == LastPawnItemKind.Consumable)
                {
                    selectedHotbar = i;
                    break;
                }
            }
        }
    }

    private void SanitizeLoadedInventory()
    {
        bool changed = false;
        for (int i = 0; i < slots.Count; i++)
        {
            ItemStack stack = slots[i];
            if (stack == null) continue;
            LastPawnItemDefinition definition = LastPawnInventoryCatalog.Get(stack.itemId);
            if (definition == null || stack.count <= 0)
            {
                slots[i] = null;
                changed = true;
            }
            else if (stack.count > definition.maxStack)
            {
                int overflow = stack.count - definition.maxStack;
                string overflowItemId = stack.itemId;
                stack.count = definition.maxStack;
                changed = true;
                if (CanAddItem(overflowItemId, overflow))
                    AddItemWithoutSave(overflowItemId, overflow);
                else
                    Debug.LogWarning("Inventory save exceeded total inventory, hotbar, and equipment capacity; some invalid overflow could not be restored.");
            }
        }

        for (int i = 0; i < hotbarSlots.Length; i++)
        {
            ItemStack stack = hotbarSlots[i];
            if (stack == null) continue;
            LastPawnItemDefinition definition = LastPawnInventoryCatalog.Get(stack.itemId);
            if (definition == null || stack.count <= 0)
            {
                hotbarSlots[i] = null;
                changed = true;
            }
            else if (stack.count > definition.maxStack)
            {
                int overflow = stack.count - definition.maxStack;
                stack.count = definition.maxStack;
                changed = true;
                if (CanAddItem(stack.itemId, overflow)) AddItemWithoutSave(stack.itemId, overflow);
                else Debug.LogWarning("Hotbar save exceeded stack capacity and inventory had no room for overflow.");
            }
        }
        SanitizeEquipment(ref mainHandSlot, ref changed);
        SanitizeEquipment(ref offHandSlot, ref changed);
        if (changed) Save();
    }

    private static void SanitizeEquipment(ref ItemStack stack, ref bool changed)
    {
        if (stack == null) return;
        LastPawnItemDefinition definition = LastPawnInventoryCatalog.Get(stack.itemId);
        if (definition == null || stack.count <= 0)
        {
            stack = null;
            changed = true;
            return;
        }
        if (stack.count > definition.maxStack)
        {
            stack.count = definition.maxStack;
            changed = true;
        }
    }

    public ItemStack GetEquipmentStack(LastPawnEquipmentSlot slot)
    {
        ItemStack stack = slot == LastPawnEquipmentSlot.MainHand ? mainHandSlot : offHandSlot;
        return stack == null ? null : new ItemStack { itemId = stack.itemId, count = stack.count };
    }

    public ItemStack GetSlot(int index)
    {
        if (index < 0 || index >= InventoryCapacity) return null;
        return slots[index];
    }

    public string GetHotbarItem(int index)
    {
        if (index < 0 || index >= HotbarCapacity || hotbarSlots[index] == null) return null;
        return hotbarSlots[index].itemId;
    }

    public int GetHotbarCount(int index)
    {
        if (index < 0 || index >= HotbarCapacity || hotbarSlots[index] == null) return 0;
        return hotbarSlots[index].count;
    }

    public int GetItemCount(string itemId)
    {
        if (string.IsNullOrEmpty(itemId)) return 0;
        int total = 0;
        for (int i = 0; i < slots.Count; i++)
            if (slots[i] != null && slots[i].itemId == itemId) total += slots[i].count;
        for (int i = 0; i < hotbarSlots.Length; i++)
            if (hotbarSlots[i] != null && hotbarSlots[i].itemId == itemId) total += hotbarSlots[i].count;
        if (mainHandSlot != null && mainHandSlot.itemId == itemId) total += mainHandSlot.count;
        if (offHandSlot != null && offHandSlot.itemId == itemId) total += offHandSlot.count;
        return total;
    }

    public int UsedSlots
    {
        get
        {
            int used = 0;
            for (int i = 0; i < slots.Count; i++) if (slots[i] != null && slots[i].count > 0) used++;
            return used;
        }
    }

    public bool CanAddItem(string itemId, int amount = 1)
    {
        LastPawnItemDefinition definition = LastPawnInventoryCatalog.Get(itemId);
        if (definition == null || amount <= 0) return false;

        int remaining = amount;
        for (int i = 0; i < slots.Count; i++)
        {
            ItemStack stack = slots[i];
            if (stack != null && stack.itemId == itemId)
                remaining -= Mathf.Max(0, definition.maxStack - stack.count);
        }
        for (int i = 0; i < hotbarSlots.Length; i++)
        {
            ItemStack stack = hotbarSlots[i];
            if (stack != null && stack.itemId == itemId)
                remaining -= Mathf.Max(0, definition.maxStack - stack.count);
        }
        if (mainHandSlot != null && mainHandSlot.itemId == itemId)
            remaining -= Mathf.Max(0, definition.maxStack - mainHandSlot.count);
        if (offHandSlot != null && offHandSlot.itemId == itemId)
            remaining -= Mathf.Max(0, definition.maxStack - offHandSlot.count);
        if (remaining <= 0) return true;

        int free = 0;
        for (int i = 0; i < slots.Count; i++) if (slots[i] == null || slots[i].count <= 0) free++;
        for (int i = 0; i < hotbarSlots.Length; i++) if (hotbarSlots[i] == null || hotbarSlots[i].count <= 0) free++;
        return free * definition.maxStack >= remaining;
    }

    public bool CanAddItems(string firstItemId, int firstAmount, string secondItemId, int secondAmount)
    {
        LastPawnItemDefinition first = LastPawnInventoryCatalog.Get(firstItemId);
        LastPawnItemDefinition second = LastPawnInventoryCatalog.Get(secondItemId);
        if (first == null || second == null || firstAmount <= 0 || secondAmount <= 0) return false;
        if (firstItemId == secondItemId)
            return CanAddItem(firstItemId, firstAmount + secondAmount);

        int freeSlots = 0;
        for (int i = 0; i < slots.Count; i++) if (slots[i] == null || slots[i].count <= 0) freeSlots++;
        for (int i = 0; i < hotbarSlots.Length; i++) if (hotbarSlots[i] == null || hotbarSlots[i].count <= 0) freeSlots++;
        int firstRoom = 0, secondRoom = 0;
        AccumulateStackRoom(slots, firstItemId, first.maxStack, ref firstRoom);
        AccumulateStackRoom(slots, secondItemId, second.maxStack, ref secondRoom);
        for (int i = 0; i < hotbarSlots.Length; i++)
        {
            ItemStack stack = hotbarSlots[i];
            if (stack == null) continue;
            if (stack.itemId == firstItemId) firstRoom += Mathf.Max(0, first.maxStack - stack.count);
            if (stack.itemId == secondItemId) secondRoom += Mathf.Max(0, second.maxStack - stack.count);
        }
        if (mainHandSlot != null)
        {
            if (mainHandSlot.itemId == firstItemId) firstRoom += Mathf.Max(0, first.maxStack - mainHandSlot.count);
            if (mainHandSlot.itemId == secondItemId) secondRoom += Mathf.Max(0, second.maxStack - mainHandSlot.count);
        }
        if (offHandSlot != null)
        {
            if (offHandSlot.itemId == firstItemId) firstRoom += Mathf.Max(0, first.maxStack - offHandSlot.count);
            if (offHandSlot.itemId == secondItemId) secondRoom += Mathf.Max(0, second.maxStack - offHandSlot.count);
        }
        int firstNewSlots = Mathf.CeilToInt(Mathf.Max(0, firstAmount - firstRoom) / (float)first.maxStack);
        int secondNewSlots = Mathf.CeilToInt(Mathf.Max(0, secondAmount - secondRoom) / (float)second.maxStack);
        return firstNewSlots + secondNewSlots <= freeSlots;
    }

    private static void AccumulateStackRoom(List<ItemStack> stacks, string itemId, int maxStack, ref int room)
    {
        for (int i = 0; i < stacks.Count; i++)
        {
            ItemStack stack = stacks[i];
            if (stack != null && stack.itemId == itemId)
                room += Mathf.Max(0, maxStack - stack.count);
        }
    }

    public bool AddItem(string itemId, int amount = 1)
    {
        if (!CanAddItem(itemId, amount)) return false;
        AddItemWithoutSave(itemId, amount);
        SaveAndNotify();
        return true;
    }

    private void AddItemWithoutSave(string itemId, int amount)
    {
        LastPawnItemDefinition definition = LastPawnInventoryCatalog.Get(itemId);
        if (definition == null || amount <= 0) return;
        int remaining = amount;

        // Prefer regular inventory stacks so pickups remain easy to find. The
        // physical hotbar is a second real storage area when the backpack is full.
        for (int i = 0; i < slots.Count && remaining > 0; i++)
            remaining = AddToExistingStack(slots[i], itemId, definition.maxStack, remaining);
        for (int i = 0; i < hotbarSlots.Length && remaining > 0; i++)
            remaining = AddToExistingStack(hotbarSlots[i], itemId, definition.maxStack, remaining);
        remaining = AddToExistingStack(mainHandSlot, itemId, definition.maxStack, remaining);
        remaining = AddToExistingStack(offHandSlot, itemId, definition.maxStack, remaining);

        for (int i = 0; i < slots.Count && remaining > 0; i++)
        {
            if (slots[i] != null && slots[i].count > 0) continue;
            int add = Mathf.Min(remaining, definition.maxStack);
            slots[i] = new ItemStack { itemId = itemId, count = add };
            remaining -= add;
        }
        for (int i = 0; i < hotbarSlots.Length && remaining > 0; i++)
        {
            if (hotbarSlots[i] != null && hotbarSlots[i].count > 0) continue;
            int add = Mathf.Min(remaining, definition.maxStack);
            hotbarSlots[i] = new ItemStack { itemId = itemId, count = add };
            remaining -= add;
        }

        // AddItem always calls CanAddItem first; this guard makes that contract
        // visible if this helper is reused later.
        if (remaining > 0)
            Debug.LogError("Inventory capacity changed during an item transfer. Unstored item count: " + remaining);
    }

    private static int AddToExistingStack(ItemStack stack, string itemId, int maxStack, int remaining)
    {
        if (stack == null || stack.itemId != itemId || stack.count >= maxStack || remaining <= 0)
            return remaining;
        int add = Mathf.Min(remaining, maxStack - stack.count);
        stack.count += add;
        return remaining - add;
    }

    public bool UseInventorySlot(int index)
    {
        ItemStack stack = GetSlot(index);
        if (stack == null) return false;
        return TryUseItem(stack.itemId, () => ConsumeInventoryStack(index, 1));
    }

    public bool UseHotbarSlot(int index)
    {
        if (index < 0 || index >= HotbarCapacity) return false;
        ItemStack stack = hotbarSlots[index];
        if (stack == null) return false;
        return TryUseItem(stack.itemId, () => ConsumeHotbarStack(index, 1));
    }

    public bool UseSelectedHotbarItem()
    {
        return UseHotbarSlot(selectedHotbar);
    }

    public bool UseEquipmentSlot(LastPawnEquipmentSlot equipmentSlot)
    {
        ItemStack stack = equipmentSlot == LastPawnEquipmentSlot.MainHand ? mainHandSlot : offHandSlot;
        if (stack == null) return false;
        return TryUseItem(stack.itemId, () => ConsumeEquipmentStack(equipmentSlot, 1));
    }

    public bool TryUseActiveOffHandItem()
    {
        if (offHandSlot != null)
            return UseEquipmentSlot(LastPawnEquipmentSlot.OffHand);
        LastPawnItemDefinition selected = LastPawnInventoryCatalog.Get(SelectedHotbarItemId);
        return selected != null && selected.kind == LastPawnItemKind.Consumable && UseHotbarSlot(selectedHotbar);
    }

    private bool TryUseItem(string itemId, Action consumeOne)
    {
        LastPawnItemDefinition definition = LastPawnInventoryCatalog.Get(itemId);
        if (definition == null || definition.kind != LastPawnItemKind.Consumable) return false;
        bool used = false;
        if (itemId == "health_tonic")
        {
            PlayerHealth health = GetComponent<PlayerHealth>();
            if (health == null) health = FindFirstObjectByType<PlayerHealth>();
            if (health != null && !health.IsDead && health.CurrentHealth < health.MaxHealth)
            {
                int before = health.CurrentHealth;
                health.Heal(definition.healAmount);
                used = health.CurrentHealth > before;
            }
        }
        else if (itemId == "stamina_flask")
        {
            PlayerStaminaDash stamina = GetComponent<PlayerStaminaDash>();
            if (stamina == null) stamina = FindFirstObjectByType<PlayerStaminaDash>();
            used = stamina != null && stamina.RestoreStamina(definition.staminaAmount);
        }
        if (!used) return false;
        consumeOne();
        SaveAndNotify();
        LastPawnAudioDirector.PlaySfx("Pickup", transform.position, 0.72f);
        return true;
    }

    private void ConsumeInventoryStack(int index, int amount)
    {
        ItemStack stack = slots[index];
        if (stack == null) return;
        stack.count -= amount;
        if (stack.count <= 0) slots[index] = null;
    }

    private void ConsumeHotbarStack(int index, int amount)
    {
        ItemStack stack = hotbarSlots[index];
        if (stack == null) return;
        stack.count -= amount;
        if (stack.count <= 0) hotbarSlots[index] = null;
    }

    private void ConsumeEquipmentStack(LastPawnEquipmentSlot equipmentSlot, int amount)
    {
        ItemStack stack = equipmentSlot == LastPawnEquipmentSlot.MainHand ? mainHandSlot : offHandSlot;
        if (stack == null) return;
        stack.count -= amount;
        if (stack.count <= 0)
        {
            if (equipmentSlot == LastPawnEquipmentSlot.MainHand) mainHandSlot = null;
            else offHandSlot = null;
        }
    }

    public bool UseItem(string itemId)
    {
        if (string.IsNullOrEmpty(itemId)) return false;
        for (int i = 0; i < slots.Count; i++)
            if (slots[i] != null && slots[i].itemId == itemId) return UseInventorySlot(i);
        for (int i = 0; i < hotbarSlots.Length; i++)
            if (hotbarSlots[i] != null && hotbarSlots[i].itemId == itemId) return UseHotbarSlot(i);
        return false;
    }

    public bool RemoveItem(string itemId, int amount)
    {
        if (string.IsNullOrEmpty(itemId) || amount <= 0 || GetItemCount(itemId) < amount) return false;
        int remaining = amount;
        for (int i = slots.Count - 1; i >= 0 && remaining > 0; i--)
        {
            ItemStack stack = slots[i];
            if (stack == null || stack.itemId != itemId) continue;
            int take = Mathf.Min(remaining, stack.count);
            stack.count -= take;
            remaining -= take;
            if (stack.count <= 0) slots[i] = null;
        }
        for (int i = hotbarSlots.Length - 1; i >= 0 && remaining > 0; i--)
        {
            ItemStack stack = hotbarSlots[i];
            if (stack == null || stack.itemId != itemId) continue;
            int take = Mathf.Min(remaining, stack.count);
            stack.count -= take;
            remaining -= take;
            if (stack.count <= 0) hotbarSlots[i] = null;
        }
        if (mainHandSlot != null && mainHandSlot.itemId == itemId && remaining > 0)
        {
            int take = Mathf.Min(remaining, mainHandSlot.count);
            mainHandSlot.count -= take; remaining -= take;
            if (mainHandSlot.count <= 0) mainHandSlot = null;
        }
        if (offHandSlot != null && offHandSlot.itemId == itemId && remaining > 0)
        {
            int take = Mathf.Min(remaining, offHandSlot.count);
            offHandSlot.count -= take; remaining -= take;
            if (offHandSlot.count <= 0) offHandSlot = null;
        }
        SaveAndNotify();
        return true;
    }

    public void SelectHotbar(int index)
    {
        if (index < 0 || index >= HotbarCapacity || selectedHotbar == index) return;
        selectedHotbar = index;
        SaveAndNotify();
    }

    public bool MoveInventorySlot(int from, int to)
    {
        if (from < 0 || from >= InventoryCapacity || to < 0 || to >= InventoryCapacity || from == to) return false;
        ItemStack nextSource, nextTarget;
        if (!TryTransfer(slots[from], slots[to], out nextSource, out nextTarget)) return false;
        slots[from] = nextSource;
        slots[to] = nextTarget;
        SaveAndNotify();
        return true;
    }

    public bool MoveInventoryToHotbar(int inventoryIndex, int hotbarIndex)
    {
        if (inventoryIndex < 0 || inventoryIndex >= InventoryCapacity || hotbarIndex < 0 || hotbarIndex >= HotbarCapacity) return false;
        ItemStack nextSource, nextTarget;
        if (!TryTransfer(slots[inventoryIndex], hotbarSlots[hotbarIndex], out nextSource, out nextTarget)) return false;
        slots[inventoryIndex] = nextSource;
        hotbarSlots[hotbarIndex] = nextTarget;
        SaveAndNotify();
        return true;
    }

    public bool MoveHotbarToInventory(int hotbarIndex, int inventoryIndex)
    {
        if (hotbarIndex < 0 || hotbarIndex >= HotbarCapacity || inventoryIndex < 0 || inventoryIndex >= InventoryCapacity) return false;
        ItemStack nextSource, nextTarget;
        if (!TryTransfer(hotbarSlots[hotbarIndex], slots[inventoryIndex], out nextSource, out nextTarget)) return false;
        hotbarSlots[hotbarIndex] = nextSource;
        slots[inventoryIndex] = nextTarget;
        SaveAndNotify();
        return true;
    }

    public bool MoveHotbarSlot(int from, int to)
    {
        if (from < 0 || from >= HotbarCapacity || to < 0 || to >= HotbarCapacity || from == to) return false;
        ItemStack nextSource, nextTarget;
        if (!TryTransfer(hotbarSlots[from], hotbarSlots[to], out nextSource, out nextTarget)) return false;
        hotbarSlots[from] = nextSource;
        hotbarSlots[to] = nextTarget;
        SaveAndNotify();
        return true;
    }

    public bool MoveInventoryToEquipment(int inventoryIndex, LastPawnEquipmentSlot targetSlot)
    {
        if (inventoryIndex < 0 || inventoryIndex >= InventoryCapacity || slots[inventoryIndex] == null) return false;
        ItemStack target = targetSlot == LastPawnEquipmentSlot.MainHand ? mainHandSlot : offHandSlot;
        ItemStack nextSource, nextTarget;
        if (!TryTransfer(slots[inventoryIndex], target, out nextSource, out nextTarget)) return false;
        slots[inventoryIndex] = nextSource;
        SetEquipmentStack(targetSlot, nextTarget);
        SaveAndNotify();
        return true;
    }

    public bool MoveHotbarToEquipment(int hotbarIndex, LastPawnEquipmentSlot targetSlot)
    {
        if (hotbarIndex < 0 || hotbarIndex >= HotbarCapacity || hotbarSlots[hotbarIndex] == null) return false;
        ItemStack target = targetSlot == LastPawnEquipmentSlot.MainHand ? mainHandSlot : offHandSlot;
        ItemStack nextSource, nextTarget;
        if (!TryTransfer(hotbarSlots[hotbarIndex], target, out nextSource, out nextTarget)) return false;
        hotbarSlots[hotbarIndex] = nextSource;
        SetEquipmentStack(targetSlot, nextTarget);
        SaveAndNotify();
        return true;
    }

    public bool MoveEquipmentToInventory(LastPawnEquipmentSlot sourceSlot, int inventoryIndex)
    {
        if (inventoryIndex < 0 || inventoryIndex >= InventoryCapacity) return false;
        ItemStack source = sourceSlot == LastPawnEquipmentSlot.MainHand ? mainHandSlot : offHandSlot;
        ItemStack nextSource, nextTarget;
        if (!TryTransfer(source, slots[inventoryIndex], out nextSource, out nextTarget)) return false;
        SetEquipmentStack(sourceSlot, nextSource);
        slots[inventoryIndex] = nextTarget;
        SaveAndNotify();
        return true;
    }

    public bool MoveEquipmentToHotbar(LastPawnEquipmentSlot sourceSlot, int hotbarIndex)
    {
        if (hotbarIndex < 0 || hotbarIndex >= HotbarCapacity) return false;
        ItemStack source = sourceSlot == LastPawnEquipmentSlot.MainHand ? mainHandSlot : offHandSlot;
        ItemStack nextSource, nextTarget;
        if (!TryTransfer(source, hotbarSlots[hotbarIndex], out nextSource, out nextTarget)) return false;
        SetEquipmentStack(sourceSlot, nextSource);
        hotbarSlots[hotbarIndex] = nextTarget;
        SaveAndNotify();
        return true;
    }

    public bool MoveEquipmentSlot(LastPawnEquipmentSlot sourceSlot, LastPawnEquipmentSlot targetSlot)
    {
        if (sourceSlot == targetSlot) return false;
        ItemStack source = sourceSlot == LastPawnEquipmentSlot.MainHand ? mainHandSlot : offHandSlot;
        ItemStack target = targetSlot == LastPawnEquipmentSlot.MainHand ? mainHandSlot : offHandSlot;
        ItemStack nextSource, nextTarget;
        if (!TryTransfer(source, target, out nextSource, out nextTarget)) return false;
        SetEquipmentStack(sourceSlot, nextSource);
        SetEquipmentStack(targetSlot, nextTarget);
        SaveAndNotify();
        return true;
    }

    private void SetEquipmentStack(LastPawnEquipmentSlot slot, ItemStack value)
    {
        if (slot == LastPawnEquipmentSlot.MainHand) mainHandSlot = value;
        else offHandSlot = value;
    }

    // Compatibility wrappers retained for callers from earlier project revisions.
    public void AssignHotbar(int index, string itemId)
    {
        if (index < 0 || index >= HotbarCapacity) return;
        if (string.IsNullOrEmpty(itemId))
        {
            hotbarSlots[index] = null;
            SaveAndNotify();
            return;
        }
        for (int i = 0; i < slots.Count; i++)
            if (slots[i] != null && slots[i].itemId == itemId) { MoveInventoryToHotbar(i, index); return; }
    }

    public void SwapHotbar(int a, int b) { MoveHotbarSlot(a, b); }
    public void AssignHotbarFromInventory(int hotbarIndex, int inventoryIndex) { MoveInventoryToHotbar(inventoryIndex, hotbarIndex); }

    private static bool TryTransfer(ItemStack source, ItemStack target, out ItemStack nextSource, out ItemStack nextTarget)
    {
        nextSource = source;
        nextTarget = target;
        if (source == null || source.count <= 0) return false;

        ItemStack sourceCopy = new ItemStack { itemId = source.itemId, count = source.count };
        ItemStack targetCopy = target == null ? null : new ItemStack { itemId = target.itemId, count = target.count };
        if (targetCopy == null)
        {
            nextSource = null;
            nextTarget = sourceCopy;
            return true;
        }

        if (targetCopy.itemId == sourceCopy.itemId)
        {
            LastPawnItemDefinition definition = LastPawnInventoryCatalog.Get(sourceCopy.itemId);
            if (definition == null) return false;
            int room = Mathf.Max(0, definition.maxStack - targetCopy.count);
            int moved = Mathf.Min(room, sourceCopy.count);
            if (moved <= 0) return false;
            targetCopy.count += moved;
            sourceCopy.count -= moved;
            nextSource = sourceCopy.count > 0 ? sourceCopy : null;
            nextTarget = targetCopy;
            return true;
        }

        nextSource = targetCopy;
        nextTarget = sourceCopy;
        return true;
    }

    public void Save()
    {
        SaveData data = new SaveData
        {
            slots = slots,
            hotbarStacks = hotbarSlots,
            mainHand = mainHandSlot,
            offHand = offHandSlot,
            equipmentSchema = 1,
            selectedHotbar = selectedHotbar
        };
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(data));
        PlayerPrefs.Save();
    }

    private void SaveAndNotify()
    {
        Save();
        Changed?.Invoke();
    }
}
