namespace Bloodrusher.Core.Crafting;

/// <summary>Mutable inventory state. Slot 0..35 are player inventory; crafting slots are managed separately.</summary>
public sealed class InventoryState
{
    public const int PlayerSlotCount = 36;
    public const int CraftingSlotCount = 9;

    private readonly InventoryStack?[] slots = new InventoryStack?[PlayerSlotCount];
    private readonly InventoryStack?[] crafting = new InventoryStack?[CraftingSlotCount];

    public IReadOnlyList<InventoryStack?> Slots => slots;
    public IReadOnlyList<InventoryStack?> CraftingSlots => crafting;
    public InventoryStack? Cursor { get; private set; }

    public bool CanInsert(InventoryStack stack)
    {
        var capacity = 0;
        foreach (var current in slots)
        {
            if (current is null) capacity += stack.MaxStackSize;
            else if (current.ItemId == stack.ItemId) capacity += current.MaxStackSize - current.Count;
            if (capacity >= stack.Count) return true;
        }
        return false;
    }

    public bool CanAddToCursor(InventoryStack stack)
    {
        if (Cursor is null) return true;
        return Cursor.ItemId == stack.ItemId && Cursor.Count + stack.Count <= Cursor.MaxStackSize;
    }

    public bool TryAddToCursor(InventoryStack stack)
    {
        if (!CanAddToCursor(stack)) return false;
        Cursor = Cursor is null ? stack : Cursor.WithCount(Cursor.Count + stack.Count);
        return true;
    }

    public void SetCursor(InventoryStack? stack) => Cursor = stack;

    public InventoryStack? GetSlot(int index) => slots[ValidatePlayerSlot(index)];
    public InventoryStack? GetCraftingSlot(int index) => crafting[ValidateCraftingSlot(index)];

    public void SetSlot(int index, InventoryStack? stack) => slots[ValidatePlayerSlot(index)] = stack;
    public void SetCraftingSlot(int index, InventoryStack? stack) => crafting[ValidateCraftingSlot(index)] = stack;

    public void LeftClickPlayerSlot(int index) => Click(ref slots[ValidatePlayerSlot(index)], rightClick: false);
    public void RightClickPlayerSlot(int index) => Click(ref slots[ValidatePlayerSlot(index)], rightClick: true);
    public void LeftClickCraftingSlot(int index) => Click(ref crafting[ValidateCraftingSlot(index)], rightClick: false);
    public void RightClickCraftingSlot(int index) => Click(ref crafting[ValidateCraftingSlot(index)], rightClick: true);

    public void ReturnCursorToInventory()
    {
        if (Cursor is null) return;
        var remaining = Insert(Cursor);
        Cursor = remaining;
    }

    public InventoryStack? Insert(InventoryStack stack)
    {
        var remaining = stack.Count;
        for (var i = 0; i < slots.Length && remaining > 0; i++)
        {
            var current = slots[i];
            if (current is null || current.ItemId != stack.ItemId || current.Count >= current.MaxStackSize) continue;
            var moved = Math.Min(remaining, current.MaxStackSize - current.Count);
            slots[i] = current.WithCount(current.Count + moved);
            remaining -= moved;
        }
        for (var i = 0; i < slots.Length && remaining > 0; i++)
        {
            if (slots[i] is not null) continue;
            var moved = Math.Min(remaining, stack.MaxStackSize);
            slots[i] = stack.WithCount(moved);
            remaining -= moved;
        }
        return remaining == 0 ? null : stack.WithCount(remaining);
    }

    public void ShiftClickPlayerSlot(int index)
    {
        index = ValidatePlayerSlot(index);
        var source = slots[index];
        if (source is null) return;
        var remaining = InsertIntoCrafting(source);
        slots[index] = remaining;
    }

    public void ShiftClickCraftingSlot(int index)
    {
        index = ValidateCraftingSlot(index);
        var source = crafting[index];
        if (source is null) return;
        var remaining = Insert(source);
        crafting[index] = remaining;
    }

    public void ClearCraftingGrid()
    {
        for (var i = 0; i < crafting.Length; i++)
        {
            if (crafting[i] is { } stack)
                crafting[i] = Insert(stack);
        }
    }

    public void DistributeCursorAcrossCraftingSlots(IReadOnlyCollection<int> targetSlots, bool onePerSlot)
    {
        if (Cursor is null || targetSlots.Count == 0) return;
        var targets = targetSlots.Distinct().Select(ValidateCraftingSlot).ToArray();
        if (onePerSlot)
        {
            foreach (var index in targets)
            {
                if (Cursor is null) break;
                var current = crafting[index];
                if (current is not null && current.ItemId != Cursor.ItemId) continue;
                if (current is not null && current.Count >= current.MaxStackSize) continue;
                crafting[index] = current is null ? Cursor.WithCount(1) : current.WithCount(current.Count + 1);
                Cursor = Cursor.Count == 1 ? null : Cursor.WithCount(Cursor.Count - 1);
            }
            return;
        }

        var eligible = targets.Where(i => crafting[i] is null || (crafting[i]!.ItemId == Cursor.ItemId && crafting[i]!.Count < crafting[i]!.MaxStackSize)).ToArray();
        if (eligible.Length == 0) return;
        var each = Cursor.Count / eligible.Length;
        var extra = Cursor.Count % eligible.Length;
        for (var i = 0; i < eligible.Length && Cursor is not null; i++)
        {
            var amount = each + (i < extra ? 1 : 0);
            if (amount <= 0) continue;
            var current = crafting[eligible[i]];
            var capacity = current is null ? Cursor.MaxStackSize : current.MaxStackSize - current.Count;
            amount = Math.Min(amount, capacity);
            if (amount <= 0) continue;
            crafting[eligible[i]] = current is null ? Cursor.WithCount(amount) : current.WithCount(current.Count + amount);
            Cursor = Cursor.Count == amount ? null : Cursor.WithCount(Cursor.Count - amount);
        }
    }

    public bool TryTakeCraftingResult(InventoryStack result, bool toCursor)
    {
        if (toCursor) return TryAddToCursor(result);
        if (!CanInsert(result)) return false;
        return Insert(result) is null;
    }

    private InventoryStack? InsertIntoCrafting(InventoryStack stack)
    {
        var remaining = stack.Count;
        for (var i = 0; i < crafting.Length && remaining > 0; i++)
        {
            var current = crafting[i];
            if (current is null || current.ItemId != stack.ItemId || current.Count >= current.MaxStackSize) continue;
            var moved = Math.Min(remaining, current.MaxStackSize - current.Count);
            crafting[i] = current.WithCount(current.Count + moved);
            remaining -= moved;
        }
        for (var i = 0; i < crafting.Length && remaining > 0; i++)
        {
            if (crafting[i] is not null) continue;
            var moved = Math.Min(remaining, stack.MaxStackSize);
            crafting[i] = stack.WithCount(moved);
            remaining -= moved;
        }
        return remaining == 0 ? null : stack.WithCount(remaining);
    }

    private void Click(ref InventoryStack? slot, bool rightClick)
    {
        if (Cursor is null)
        {
            if (slot is null) return;
            if (rightClick)
            {
                var take = (slot.Count + 1) / 2;
                Cursor = slot.WithCount(take);
                slot = take == slot.Count ? null : slot.WithCount(slot.Count - take);
            }
            else
            {
                Cursor = slot;
                slot = null;
            }
            return;
        }

        if (slot is null)
        {
            var place = rightClick ? 1 : Math.Min(Cursor.Count, Cursor.MaxStackSize);
            slot = Cursor.WithCount(place);
            Cursor = place == Cursor.Count ? null : Cursor.WithCount(Cursor.Count - place);
            return;
        }

        if (slot.ItemId == Cursor.ItemId && slot.Count < slot.MaxStackSize)
        {
            var place = rightClick ? 1 : Math.Min(Cursor.Count, slot.MaxStackSize - slot.Count);
            place = Math.Min(place, Cursor.Count);
            slot = slot.WithCount(slot.Count + place);
            Cursor = place == Cursor.Count ? null : Cursor.WithCount(Cursor.Count - place);
            return;
        }

        if (!rightClick)
        {
            (slot, Cursor) = (Cursor, slot);
        }
    }

    private static int ValidatePlayerSlot(int index) => index is >= 0 and < PlayerSlotCount ? index : throw new ArgumentOutOfRangeException(nameof(index));
    private static int ValidateCraftingSlot(int index) => index is >= 0 and < CraftingSlotCount ? index : throw new ArgumentOutOfRangeException(nameof(index));
}
