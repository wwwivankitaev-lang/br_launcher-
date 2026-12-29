namespace Bloodrusher.Core.Crafting;

/// <summary>Inventory and 3x3 crafting grid with Minecraft-like cursor operations.</summary>
public sealed class InventoryState
{
    public const int PlayerSlotCount = 36;
    public const int CraftingSlotCount = 9;
    private readonly InventoryStack?[] slots = new InventoryStack?[PlayerSlotCount];
    private readonly InventoryStack?[] crafting = new InventoryStack?[CraftingSlotCount];

    public IReadOnlyList<InventoryStack?> Slots => slots;
    public IReadOnlyList<InventoryStack?> CraftingSlots => crafting;
    public InventoryStack? Cursor { get; private set; }

    public InventoryStack? GetSlot(int index) => slots[PlayerIndex(index)];
    public InventoryStack? GetCraftingSlot(int index) => crafting[CraftIndex(index)];
    public void SetSlot(int index, InventoryStack? stack) => slots[PlayerIndex(index)] = stack;
    public void SetCraftingSlot(int index, InventoryStack? stack) => crafting[CraftIndex(index)] = stack;
    public void SetCursor(InventoryStack? stack) => Cursor = stack;

    public void LeftClickPlayerSlot(int index) => Click(ref slots[PlayerIndex(index)], false);
    public void RightClickPlayerSlot(int index) => Click(ref slots[PlayerIndex(index)], true);
    public void LeftClickCraftingSlot(int index) => Click(ref crafting[CraftIndex(index)], false);
    public void RightClickCraftingSlot(int index) => Click(ref crafting[CraftIndex(index)], true);

    public bool CanInsert(InventoryStack stack) => CountCapacity(slots, stack) >= stack.Count;
    public bool CanAddToCursor(InventoryStack stack) => Cursor is null ||
        (Cursor.ItemId == stack.ItemId && Cursor.Count + stack.Count <= Cursor.MaxStackSize);

    public bool TryAddToCursor(InventoryStack stack)
    {
        if (!CanAddToCursor(stack)) return false;
        Cursor = Cursor is null ? stack : Cursor.WithCount(Cursor.Count + stack.Count);
        return true;
    }

    public InventoryStack? Insert(InventoryStack stack) => InsertInto(slots, stack);
    public InventoryStack? InsertIntoCraftingGrid(InventoryStack stack) => InsertInto(crafting, stack);

    public void ShiftClickPlayerSlot(int index)
    {
        index = PlayerIndex(index);
        var source = slots[index];
        if (source is null) return;
        var remainder = InsertIntoCraftingGrid(source);
        slots[index] = remainder;
    }

    public void ShiftClickCraftingSlot(int index)
    {
        index = CraftIndex(index);
        var source = crafting[index];
        if (source is null) return;
        crafting[index] = Insert(source);
    }

    public void ShiftClickResult(InventoryStack result, Action craftOne)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(craftOne);
        while (CanInsert(result))
        {
            craftOne();
            if (Insert(result) is not null)
                throw new InvalidOperationException("Inventory capacity changed during shift crafting.");
        }
    }

    public int CollectMatchingItems(string itemId)
    {
        if (Cursor is null || Cursor.ItemId != itemId || Cursor.Count >= Cursor.MaxStackSize) return 0;
        var movedTotal = 0;
        CollectFrom(slots, itemId, ref movedTotal);
        CollectFrom(crafting, itemId, ref movedTotal);
        return movedTotal;
    }

    public void DistributeCursorAcrossCraftingSlots(IReadOnlyCollection<int> targetSlots, bool onePerSlot)
    {
        if (Cursor is null || targetSlots.Count == 0) return;
        var targets = targetSlots.Distinct().Select(CraftIndex).ToArray();
        if (onePerSlot)
        {
            foreach (var index in targets)
            {
                if (Cursor is null) break;
                var current = crafting[index];
                if (current is not null && (current.ItemId != Cursor.ItemId || current.Count >= current.MaxStackSize)) continue;
                crafting[index] = current is null ? Cursor.WithCount(1) : current.WithCount(current.Count + 1);
                Cursor = Cursor.Count == 1 ? null : Cursor.WithCount(Cursor.Count - 1);
            }
            return;
        }

        var eligible = targets.Where(i => crafting[i] is null ||
            (crafting[i]!.ItemId == Cursor.ItemId && crafting[i]!.Count < crafting[i]!.MaxStackSize)).ToArray();
        if (eligible.Length == 0) return;
        var totalCapacity = eligible.Sum(i => crafting[i] is null ? Cursor.MaxStackSize : crafting[i]!.MaxStackSize - crafting[i]!.Count);
        var total = Math.Min(Cursor.Count, totalCapacity);
        var baseAmount = total / eligible.Length;
        var extra = total % eligible.Length;
        for (var i = 0; i < eligible.Length; i++)
        {
            if (Cursor is null) break;
            var index = eligible[i];
            var current = crafting[index];
            var amount = Math.Min(baseAmount + (i < extra ? 1 : 0),
                current is null ? Cursor.MaxStackSize : current.MaxStackSize - current.Count);
            if (amount <= 0) continue;
            crafting[index] = current is null ? Cursor.WithCount(amount) : current.WithCount(current.Count + amount);
            Cursor = Cursor.Count == amount ? null : Cursor.WithCount(Cursor.Count - amount);
        }
    }

    public IReadOnlyList<InventoryStack> CloseCraftingGrid()
    {
        var dropped = new List<InventoryStack>();
        for (var i = 0; i < crafting.Length; i++)
        {
            if (crafting[i] is not { } stack) continue;
            var remainder = Insert(stack);
            if (remainder is not null) dropped.Add(remainder);
            crafting[i] = null;
        }
        if (Cursor is { } held)
        {
            var remainder = Insert(held);
            if (remainder is not null) dropped.Add(remainder);
            Cursor = null;
        }
        return dropped;
    }

    public IReadOnlyList<InventoryStack> DropCursor()
    {
        if (Cursor is not { } held) return Array.Empty<InventoryStack>();
        Cursor = null;
        return new[] { held };
    }

    public void ReturnCursorToInventory()
    {
        if (Cursor is null) return;
        Cursor = Insert(Cursor);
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
            else { Cursor = slot; slot = null; }
            return;
        }

        if (slot is null)
        {
            var amount = rightClick ? 1 : Cursor.Count;
            slot = Cursor.WithCount(amount);
            Cursor = amount == Cursor.Count ? null : Cursor.WithCount(Cursor.Count - amount);
            return;
        }

        if (slot.ItemId == Cursor.ItemId && slot.Count < slot.MaxStackSize)
        {
            var amount = Math.Min(rightClick ? 1 : Cursor.Count, slot.MaxStackSize - slot.Count);
            slot = slot.WithCount(slot.Count + amount);
            Cursor = amount == Cursor.Count ? null : Cursor.WithCount(Cursor.Count - amount);
            return;
        }

        if (!rightClick) (slot, Cursor) = (Cursor, slot);
    }

    private static void CollectFrom(InventoryStack?[] source, string itemId, ref int movedTotal)
    {
        for (var i = 0; i < source.Length && CursorCapacityAvailable(); i++)
        {
            var stack = source[i];
            if (stack is null || stack.ItemId != itemId) continue;
            var moved = Math.Min(stack.Count, Cursor!.MaxStackSize - Cursor.Count);
            Cursor = Cursor.WithCount(Cursor.Count + moved);
            source[i] = moved == stack.Count ? null : stack.WithCount(stack.Count - moved);
            movedTotal += moved;
        }

        bool CursorCapacityAvailable() => Cursor is not null && Cursor.Count < Cursor.MaxStackSize;
    }

    private static int CountCapacity(InventoryStack?[] target, InventoryStack stack)
    {
        var capacity = 0;
        foreach (var current in target)
        {
            if (current is null) capacity += stack.MaxStackSize;
            else if (current.ItemId == stack.ItemId) capacity += current.MaxStackSize - current.Count;
            if (capacity >= stack.Count) break;
        }
        return capacity;
    }

    private static InventoryStack? InsertInto(InventoryStack?[] target, InventoryStack stack)
    {
        var remaining = stack.Count;
        for (var i = 0; i < target.Length && remaining > 0; i++)
        {
            var current = target[i];
            if (current is null || current.ItemId != stack.ItemId || current.Count >= current.MaxStackSize) continue;
            var moved = Math.Min(remaining, current.MaxStackSize - current.Count);
            target[i] = current.WithCount(current.Count + moved);
            remaining -= moved;
        }
        for (var i = 0; i < target.Length && remaining > 0; i++)
        {
            if (target[i] is not null) continue;
            var moved = Math.Min(remaining, stack.MaxStackSize);
            target[i] = stack.WithCount(moved);
            remaining -= moved;
        }
        return remaining == 0 ? null : stack.WithCount(remaining);
    }

    private static int PlayerIndex(int index) => index is >= 0 and < PlayerSlotCount ? index : throw new ArgumentOutOfRangeException(nameof(index));
    private static int CraftIndex(int index) => index is >= 0 and < CraftingSlotCount ? index : throw new ArgumentOutOfRangeException(nameof(index));
}
