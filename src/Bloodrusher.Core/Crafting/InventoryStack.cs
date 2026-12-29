namespace Bloodrusher.Core.Crafting;

/// <summary>A stack in the local CAPTCHA inventory. Item identifiers use Minecraft 1.21.4 namespaced IDs.</summary>
public sealed record InventoryStack
{
    public InventoryStack(string itemId, int count, int maxStackSize = 64)
    {
        if (string.IsNullOrWhiteSpace(itemId)) throw new ArgumentException("Item ID is required.", nameof(itemId));
        if (maxStackSize < 1) throw new ArgumentOutOfRangeException(nameof(maxStackSize));
        if (count < 1 || count > maxStackSize) throw new ArgumentOutOfRangeException(nameof(count));
        ItemId = itemId;
        Count = count;
        MaxStackSize = maxStackSize;
    }

    public string ItemId { get; }
    public int Count { get; }
    public int MaxStackSize { get; }

    public InventoryStack WithCount(int count) => new(ItemId, count, MaxStackSize);
}
