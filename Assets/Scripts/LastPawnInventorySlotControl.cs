using UnityEngine;
using UnityEngine.EventSystems;

public sealed class LastPawnInventorySlotControl : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler
{
    public enum SlotKind { Inventory, Hotbar, MainHand, OffHand }

    private LastPawnInventoryUI owner;
    private SlotKind kind;
    private int index;

    public void Configure(LastPawnInventoryUI ui, bool hotbar, int slotIndex)
    {
        owner = ui;
        kind = hotbar ? SlotKind.Hotbar : SlotKind.Inventory;
        index = slotIndex;
    }

    public void ConfigureEquipment(LastPawnInventoryUI ui, bool offHand)
    {
        owner = ui;
        kind = offHand ? SlotKind.OffHand : SlotKind.MainHand;
        index = -1;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (owner != null) owner.HandleSlotClick(new SlotClickArgs(kind, index, eventData.button));
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (owner != null) owner.BeginDrag(kind, index, eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (owner != null) owner.UpdateDrag(eventData);
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (owner != null) owner.EndDrag();
    }

    public void OnDrop(PointerEventData eventData)
    {
        if (owner != null) owner.DropOn(kind, index);
    }

    public struct SlotClickArgs
    {
        public SlotKind kind;
        public int index;
        public PointerEventData.InputButton button;

        public SlotClickArgs(SlotKind slotKind, int slotIndex, PointerEventData.InputButton inputButton)
        {
            kind = slotKind;
            index = slotIndex;
            button = inputButton;
        }
    }
}
