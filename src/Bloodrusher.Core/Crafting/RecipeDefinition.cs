namespace Bloodrusher.Core.Crafting;

public enum RecipeKind { Shaped, Shapeless }

public sealed record RecipeIngredient(IReadOnlySet<string> AcceptedItemIds, int Count = 1)
{
    public static RecipeIngredient Exact(string itemId, int count = 1) =>
        new(new HashSet<string>(StringComparer.Ordinal) { itemId }, count);
}

public sealed record RecipeDefinition(
    string Id,
    RecipeKind Kind,
    string ResultItemId,
    int ResultCount,
    int Width,
    int Height,
    IReadOnlyList<RecipeIngredient?> Pattern,
    IReadOnlyList<RecipeIngredient> Ingredients)
{
    public static RecipeDefinition Shaped(string id, string result, int resultCount, int width, int height, params RecipeIngredient?[] pattern) =>
        new(id, RecipeKind.Shaped, result, resultCount, width, height, pattern, Array.Empty<RecipeIngredient>());

    public static RecipeDefinition Shapeless(string id, string result, int resultCount, params RecipeIngredient[] ingredients) =>
        new(id, RecipeKind.Shapeless, result, resultCount, 0, 0, Array.Empty<RecipeIngredient?>(), ingredients);
}

public sealed record RecipeMatch(RecipeDefinition Recipe, IReadOnlyList<int> ConsumedCounts);
