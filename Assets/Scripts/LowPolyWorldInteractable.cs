using System.Collections;
using UnityEngine;
using System;
using System.Collections.Generic;

/// <summary>
/// Lightweight reusable actions for the current dungeon: sliding doors,
/// hinged/lifting chest lids and simple health pickups. Attach alongside
/// FKeyInteractable; the latter remains the single input/prompt contract.
/// </summary>
[DisallowMultipleComponent]
public sealed class LowPolyWorldInteractable : MonoBehaviour
{
    public enum ActionKind
    {
        SlidingDoor,
        ChestLid,
        HealthPickup
    }

    [Header("Action")]
    public ActionKind actionKind = ActionKind.SlidingDoor;
    [Min(0.2f)] public float animationDuration = 0.42f;
    [Min(0.1f)] public float slidingDistance = 1.55f;
    [Min(0.05f)] public float chestLift = 0.24f;
    [Range(5f, 80f)] public float chestOpenAngle = 48f;
    [Min(1)] public int healAmount = 20;

    [Header("World Pickup Setup")]
    [Tooltip("Catalog item ID granted when this world pickup is interacted with.")]
    public string pickupItemId = "health_tonic";
    [Min(1)] public int pickupCount = 1;

    [Header("Chest Setup")]
    [Tooltip("Optional lid pivot. If empty, a child containing 'lid' in its name is searched for.")]
    public Transform chestLid;
    [Tooltip("The code forces this local rotation at Start so the lid begins closed.")]
    public Vector3 chestClosedLocalEuler = Vector3.zero;
    [Serializable] public sealed class ChestLootEntry { public string itemId = "health_tonic"; [Min(1)] public int count = 1; }
    [SerializeField] private List<ChestLootEntry> chestLoot = new List<ChestLootEntry>
    {
        new ChestLootEntry { itemId = "health_tonic", count = 1 },
        new ChestLootEntry { itemId = "crystal_shard", count = 2 }
    };
    public IReadOnlyList<ChestLootEntry> Loot => chestLoot;

    private FKeyInteractable keyInteractable;
    private Vector3 closedLocalPosition;
    private Quaternion closedLocalRotation;
    private Vector3 openLocalPosition;
    private Quaternion openLocalRotation;
    private bool opened;
    private bool consumed;
    private Coroutine movementRoutine;
    private Collider[] cachedColliders;

    public bool CanInteractNow
    {
        get
        {
            if (!isActiveAndEnabled || consumed)
                return false;

            if (actionKind == ActionKind.SlidingDoor)
                return true;
            if (actionKind == ActionKind.ChestLid)
            {
                return !opened && chestLoot != null && chestLoot.Exists(entry => entry != null && entry.count > 0);
            }

            LastPawnInventoryModel inventory = LastPawnInventoryModel.GetOrCreateForPlayer();
            return inventory != null && inventory.CanAddItem(pickupItemId, Mathf.Max(1, pickupCount));
        }
    }

    private void Awake()
    {
        cachedColliders = GetComponentsInChildren<Collider>(true);
        if (actionKind == ActionKind.ChestLid)
        {
            if (chestLid == null) chestLid = FindLidTransform(transform);
            if (chestLid == null) chestLid = transform;
            closedLocalPosition = chestLid.localPosition;
            closedLocalRotation = Quaternion.Euler(chestClosedLocalEuler);
            openLocalPosition = closedLocalPosition + Vector3.up * chestLift;
            openLocalRotation = closedLocalRotation * Quaternion.Euler(-chestOpenAngle, 0f, 0f);
        }
        else
        {
            closedLocalPosition = transform.localPosition;
            closedLocalRotation = transform.localRotation;
        }
        keyInteractable = GetComponent<FKeyInteractable>();
        if (keyInteractable == null)
            keyInteractable = gameObject.AddComponent<FKeyInteractable>();
        if (keyInteractable.onInteract == null)
            keyInteractable.onInteract = new UnityEngine.Events.UnityEvent();

        ConfigurePrompt();
        keyInteractable.onInteract.RemoveListener(HandleInteraction);
        keyInteractable.onInteract.AddListener(HandleInteraction);
    }

    private void Start()
    {
        // Force the authored-open lid into its deterministic closed pose at runtime.
        if (actionKind == ActionKind.ChestLid && chestLid != null)
        {
            chestLid.localPosition = closedLocalPosition;
            chestLid.localRotation = closedLocalRotation;
            opened = false;
        }
    }

    private void OnEnable()
    {
        if (keyInteractable == null)
            keyInteractable = GetComponent<FKeyInteractable>();
        if (keyInteractable != null)
        {
            if (keyInteractable.onInteract == null)
                keyInteractable.onInteract = new UnityEngine.Events.UnityEvent();
            keyInteractable.onInteract.RemoveListener(HandleInteraction);
            keyInteractable.onInteract.AddListener(HandleInteraction);
            ConfigurePrompt();
        }
    }

    private void Update()
    {
        if (keyInteractable == null)
            return;

        if (actionKind == ActionKind.SlidingDoor)
            keyInteractable.promptText = opened ? "CLOSE DOOR" : "OPEN DOOR";
    }

    private void ConfigurePrompt()
    {
        if (keyInteractable == null)
            return;

        switch (actionKind)
        {
            case ActionKind.SlidingDoor:
                keyInteractable.promptText = opened ? "CLOSE DOOR" : "OPEN DOOR";
                keyInteractable.interactionRadius = 2.8f;
                keyInteractable.minimumFacingDot = -0.15f;
                keyInteractable.oneUseOnly = false;
                break;
            case ActionKind.ChestLid:
                keyInteractable.promptText = "OPEN CHEST";
                keyInteractable.interactionRadius = 2.5f;
                keyInteractable.minimumFacingDot = -0.2f;
                keyInteractable.oneUseOnly = false;
                break;
            case ActionKind.HealthPickup:
                LastPawnItemDefinition pickupDefinition = LastPawnInventoryCatalog.Get(pickupItemId);
                string pickupTitle = pickupDefinition != null ? pickupDefinition.title : "Item";
                string quantity = pickupCount > 1 ? " ×" + pickupCount : string.Empty;
                keyInteractable.promptText = "Pick up " + pickupTitle + quantity;
                keyInteractable.interactionRadius = 1.9f;
                keyInteractable.minimumFacingDot = -0.35f;
                keyInteractable.oneUseOnly = false;
                break;
        }
    }

    private void HandleInteraction()
    {
        if (!CanInteractNow)
            return;

        switch (actionKind)
        {
            case ActionKind.SlidingDoor:
                opened = !opened;
                StartMovement(opened ? closedLocalPosition + Vector3.right * slidingDistance : closedLocalPosition,
                    closedLocalRotation, animationDuration);
                LastPawnAudioDirector.PlaySfx("DoorOpen", transform.position, 0.6f);
                break;

            case ActionKind.ChestLid:
                if (chestLoot == null || !chestLoot.Exists(entry => entry != null && entry.count > 0)) return;
                if (!opened)
                {
                    opened = true;
                    StartLidMovement(openLocalPosition, openLocalRotation, animationDuration);
                    LastPawnAudioDirector.PlaySfx("ChestOpen", transform.position, 0.68f);
                    SpawnChestLootIntoWorld();
                    chestLoot.Clear();
                    if (keyInteractable != null) keyInteractable.enabled = false;
                }
                break;

            case ActionKind.HealthPickup:
                LastPawnInventoryModel pickupInventory = LastPawnInventoryModel.GetOrCreateForPlayer();
                int countToAdd = Mathf.Max(1, pickupCount);
                if (pickupInventory == null || !pickupInventory.AddItem(pickupItemId, countToAdd))
                    return;

                consumed = true;
                if (keyInteractable != null)
                    keyInteractable.enabled = false;
                LastPawnItemDefinition pickedDefinition = LastPawnInventoryCatalog.Get(pickupItemId);
                PlayerInteractionPrompt.ShowPickupToast(pickedDefinition != null ? pickedDefinition.title : pickupItemId, countToAdd);
                LastPawnAudioDirector.PlaySfx("Pickup", transform.position, 0.62f);
                StartCoroutine(ConsumeRoutine());
                break;
        }
    }

    public void RemoveLoot(string itemId, int amount)
    {
        if (string.IsNullOrEmpty(itemId) || amount <= 0 || chestLoot == null) return;
        for (int i = 0; i < chestLoot.Count && amount > 0; i++)
        {
            ChestLootEntry entry = chestLoot[i];
            if (entry == null || entry.itemId != itemId) continue;
            int take = Mathf.Min(amount, entry.count);
            entry.count -= take;
            amount -= take;
        }
        chestLoot.RemoveAll(entry => entry == null || entry.count <= 0);
    }

    public void ConfigureWorldPickup(string itemId, int count)
    {
        actionKind = ActionKind.HealthPickup;
        pickupItemId = itemId;
        pickupCount = Mathf.Max(1, count);
        consumed = false;
        opened = false;
        if (keyInteractable == null) keyInteractable = GetComponent<FKeyInteractable>();
        if (keyInteractable != null)
        {
            keyInteractable.enabled = true;
            keyInteractable.RefreshColliderCache();
        }
        ConfigurePrompt();
    }

    private void SpawnChestLootIntoWorld()
    {
        if (chestLoot == null) return;
        int spawnIndex = 0;
        for (int i = 0; i < chestLoot.Count; i++)
        {
            ChestLootEntry entry = chestLoot[i];
            if (entry == null || entry.count <= 0 || LastPawnInventoryCatalog.Get(entry.itemId) == null)
                continue;
            Vector3 sideOffset = transform.right * ((spawnIndex % 3) - 1) * 0.26f;
            Vector3 forwardOffset = transform.forward * (0.55f + (spawnIndex / 3) * 0.28f);
            Vector3 spawnPosition = transform.position + sideOffset + forwardOffset + Vector3.up * 0.36f;
            CreateWorldLootPickup(entry.itemId, entry.count, spawnPosition, spawnIndex);
            spawnIndex++;
        }
    }

    private static void CreateWorldLootPickup(string itemId, int count, Vector3 position, int index)
    {
        GameObject root = new GameObject("World Loot - " + itemId);
        root.transform.position = position;
        SphereCollider sphere = root.AddComponent<SphereCollider>();
        sphere.radius = 0.33f;
        sphere.isTrigger = true;
        FKeyInteractable interactable = root.AddComponent<FKeyInteractable>();
        interactable.interactionRadius = 1.95f;
        interactable.minimumFacingDot = -0.4f;
        LowPolyWorldInteractable pickup = root.AddComponent<LowPolyWorldInteractable>();
        pickup.ConfigureWorldPickup(itemId, count);
        CreateLootVisual(root.transform, itemId);
        interactable.RefreshColliderCache();
    }

    private static void CreateLootVisual(Transform root, string itemId)
    {
        bool isCrystal = itemId == "crystal_shard" || itemId == "focus_orb";
        GameObject visual = GameObject.CreatePrimitive(isCrystal ? PrimitiveType.Cube : PrimitiveType.Cylinder);
        visual.name = isCrystal ? "Loot Gem" : "Loot Vial";
        visual.transform.SetParent(root, false);
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localScale = isCrystal ? new Vector3(0.30f, 0.34f, 0.26f) : new Vector3(0.20f, 0.25f, 0.20f);
        visual.transform.localRotation = Quaternion.Euler(0f, 18f, 14f);
        Collider visualCollider = visual.GetComponent<Collider>();
        if (visualCollider != null) Destroy(visualCollider);
        Renderer renderer = visual.GetComponent<Renderer>();
        if (renderer != null)
        {
            Color color = GetLootColor(itemId);
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            renderer.SetPropertyBlock(block);
        }
        if (!isCrystal)
        {
            GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cap.name = "Loot Stopper";
            cap.transform.SetParent(root, false);
            cap.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            cap.transform.localScale = new Vector3(0.11f, 0.07f, 0.11f);
            Collider capCollider = cap.GetComponent<Collider>();
            if (capCollider != null) Destroy(capCollider);
            Renderer capRenderer = cap.GetComponent<Renderer>();
            if (capRenderer != null)
            {
                MaterialPropertyBlock capBlock = new MaterialPropertyBlock();
                capRenderer.GetPropertyBlock(capBlock);
                capBlock.SetColor("_BaseColor", new Color(0.72f, 0.60f, 0.36f, 1f));
                capBlock.SetColor("_Color", new Color(0.72f, 0.60f, 0.36f, 1f));
                capRenderer.SetPropertyBlock(capBlock);
            }
        }
    }

    private static Color GetLootColor(string itemId)
    {
        switch (itemId)
        {
            case "health_tonic": return new Color(0.80f, 0.12f, 0.14f, 1f);
            case "stamina_flask": return new Color(0.12f, 0.74f, 0.68f, 1f);
            case "crystal_shard": return new Color(0.24f, 0.73f, 0.96f, 1f);
            case "focus_orb": return new Color(0.65f, 0.34f, 0.94f, 1f);
            case "iron_shield": return new Color(0.40f, 0.47f, 0.54f, 1f);
            default: return new Color(0.78f, 0.63f, 0.34f, 1f);
        }
    }

    private void StartLidMovement(Vector3 targetPosition, Quaternion targetRotation, float duration)
    {
        if (movementRoutine != null) StopCoroutine(movementRoutine);
        movementRoutine = StartCoroutine(MoveLidRoutine(targetPosition, targetRotation, duration));
    }

    private IEnumerator MoveLidRoutine(Vector3 targetPosition, Quaternion targetRotation, float duration)
    {
        if (chestLid == null) yield break;
        Vector3 startPosition = chestLid.localPosition;
        Quaternion startRotation = chestLid.localRotation;
        float elapsed = 0f;
        duration = Mathf.Max(0.05f, duration);
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = t * t * (3f - 2f * t);
            chestLid.localPosition = Vector3.LerpUnclamped(startPosition, targetPosition, eased);
            chestLid.localRotation = Quaternion.Slerp(startRotation, targetRotation, eased);
            yield return null;
        }
        chestLid.localPosition = targetPosition;
        chestLid.localRotation = targetRotation;
        movementRoutine = null;
    }

    private static Transform FindLidTransform(Transform root)
    {
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child.name.IndexOf("lid", StringComparison.OrdinalIgnoreCase) >= 0 || child.name.IndexOf("top", StringComparison.OrdinalIgnoreCase) >= 0)
                return child;
            Transform nested = FindLidTransform(child);
            if (nested != null) return nested;
        }
        return null;
    }

    private void StartMovement(Vector3 targetPosition, Quaternion targetRotation, float duration)
    {
        if (movementRoutine != null)
            StopCoroutine(movementRoutine);
        movementRoutine = StartCoroutine(MoveRoutine(targetPosition, targetRotation, duration));
    }

    private IEnumerator MoveRoutine(Vector3 targetPosition, Quaternion targetRotation, float duration)
    {
        Vector3 startPosition = transform.localPosition;
        Quaternion startRotation = transform.localRotation;
        float elapsed = 0f;
        duration = Mathf.Max(0.05f, duration);

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = t * t * (3f - 2f * t);
            transform.localPosition = Vector3.LerpUnclamped(startPosition, targetPosition, eased);
            transform.localRotation = Quaternion.Slerp(startRotation, targetRotation, eased);
            yield return null;
        }

        transform.localPosition = targetPosition;
        transform.localRotation = targetRotation;
        movementRoutine = null;
    }

    private IEnumerator ConsumeRoutine()
    {
        for (int i = 0; i < cachedColliders.Length; i++)
            if (cachedColliders[i] != null) cachedColliders[i].enabled = false;

        Vector3 startScale = transform.localScale;
        float elapsed = 0f;
        const float duration = 0.22f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            transform.localScale = Vector3.Lerp(startScale, Vector3.zero, t * t);
            yield return null;
        }
        Destroy(gameObject);
    }

    private static PlayerHealth FindPlayerHealth()
    {
        GameObject player = null;
        try { player = GameObject.FindGameObjectWithTag("Player"); }
        catch (UnityException) { }

        if (player != null)
        {
            PlayerHealth health = player.GetComponent<PlayerHealth>();
            if (health != null) return health;
        }
        return FindFirstObjectByType<PlayerHealth>();
    }
}
