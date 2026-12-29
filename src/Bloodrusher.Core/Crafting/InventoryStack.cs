namespace Bloodrusher.Core.Crafting;

/// <summary>A stack in the local CAPTCHA inventory. Item identifiers use Minecraft 1.21.4 namespaced IDs.</summary>
public sealed record InventoryStack(string ItemId, int Count, int MaxStackSize = 64)
{
    public InventoryStack
    {
        if (string.IsNullOrWhiteSpace(ItemId)) throw new ArgumentException("Item ID is required.", nameof(ItemId));
        if (Count < 1 || Count > MaxStackSize) throw new ArgumentOutOfRangeException(nameof(Count));
        if (MaxStackSize < 1) throw new ArgumentOutOfRangeException(nameof(MaxStackSize));
    }

    public InventoryStack WithCount(int count) => new(ItemId, count, MaxStackSize);
}
