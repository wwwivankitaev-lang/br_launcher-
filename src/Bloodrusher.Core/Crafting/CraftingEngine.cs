namespace Bloodrusher.Core.Crafting;

/// <summary>Crafting-table recipe matcher and executor for the CAPTCHA's 3x3 grid.</summary>
public sealed class CraftingEngine
{
    private readonly IReadOnlyList<RecipeDefinition> recipes;

    public CraftingEngine(IEnumerable<RecipeDefinition> recipes)
    {
        this.recipes = recipes?.ToArray() ?? throw new ArgumentNullException(nameof(recipes));
    }

    public RecipeMatch? FindMatch(IReadOnlyList<InventoryStack?> grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        if (grid.Count != InventoryState.CraftingSlotCount)
            throw new ArgumentException("Crafting grid must contain exactly 9 slots.", nameof(grid));

        foreach (var recipe in recipes)
        {
            if (recipe.Kind == RecipeKind.Shaped && MatchesShaped(recipe, grid, out var shapedCounts))
                return new RecipeMatch(recipe, shapedCounts);
            if (recipe.Kind == RecipeKind.Shapeless && MatchesShapeless(recipe, grid, out var shapelessCounts))
                return new RecipeMatch(recipe, shapelessCounts);
        }
        return null;
    }

    public InventoryStack CraftOnce(InventoryState inventory, RecipeMatch match)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(match);

        var grid = inventory.CraftingSlots;
        for (var i = 0; i < grid.Count; i++)
        {
            var consume = match.ConsumedCounts[i];
            if (consume == 0 || grid[i] is null) continue;
            var current = grid[i]!;
            inventory.SetCraftingSlot(i, current.Count == consume ? null : current.WithCount(current.Count - consume));
        }
        return new InventoryStack(match.Recipe.ResultItemId, match.Recipe.ResultCount);
    }

    private static bool MatchesShaped(RecipeDefinition recipe, IReadOnlyList<InventoryStack?> grid, out int[] consumed)
    {
        consumed = new int[9];
        if (recipe.Width is < 1 or > 3 || recipe.Height is < 1 or > 3 || recipe.Pattern.Count != recipe.Width * recipe.Height)
            return false;

        for (var offsetY = 0; offsetY <= 3 - recipe.Height; offsetY++)
        for (var offsetX = 0; offsetX <= 3 - recipe.Width; offsetX++)
        for (var mirror = 0; mirror < 2; mirror++)
        {
            Array.Clear(consumed);
            var valid = true;
            for (var y = 0; y < 3 && valid; y++)
            for (var x = 0; x < 3; x++)
            {
                var gridIndex = y * 3 + x;
                var localX = x - offsetX;
                var localY = y - offsetY;
                RecipeIngredient? ingredient = null;
                if (localX >= 0 && localX < recipe.Width && localY >= 0 && localY < recipe.Height)
                {
                    if (mirror == 1) localX = recipe.Width - 1 - localX;
                    ingredient = recipe.Pattern[localY * recipe.Width + localX];
                }

                var stack = grid[gridIndex];
                if (ingredient is null)
                {
                    if (stack is not null) { valid = false; break; }
                    continue;
                }
                if (stack is null || !ingredient.AcceptedItemIds.Contains(stack.ItemId) || stack.Count < ingredient.Count)
                { valid = false; break; }
                consumed[gridIndex] = ingredient.Count;
            }
            if (valid) return true;
        }
        Array.Clear(consumed);
        return false;
    }

    private static bool MatchesShapeless(RecipeDefinition recipe, IReadOnlyList<InventoryStack?> grid, out int[] consumed)
    {
        consumed = new int[9];
        var required = recipe.Ingredients.ToList();
        var actual = grid.Select((stack, index) => (stack, index)).Where(x => x.stack is not null).ToList();
        if (actual.Count != required.Count) return false;

        foreach (var entry in actual)
        {
            var stack = entry.stack!;
            var ingredientIndex = required.FindIndex(i => i.AcceptedItemIds.Contains(stack.ItemId) && stack.Count >= i.Count);
            if (ingredientIndex < 0) { Array.Clear(consumed); return false; }
            consumed[entry.index] = required[ingredientIndex].Count;
            required.RemoveAt(ingredientIndex);
        }
        return required.Count == 0;
    }
}
