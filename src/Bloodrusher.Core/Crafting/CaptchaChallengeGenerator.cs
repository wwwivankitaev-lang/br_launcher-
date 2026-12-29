namespace Bloodrusher.Core.Crafting;

public sealed record CaptchaChallenge(string TargetItemId, IReadOnlyList<InventoryStack?> InitialInventory, int MaximumCraftSteps);

/// <summary>Creates solvable crafting tasks from the curated recipe graph.</summary>
public sealed class CaptchaChallengeGenerator
{
    private readonly IReadOnlyList<RecipeDefinition> recipes;
    private readonly Random random;

    public CaptchaChallengeGenerator(IEnumerable<RecipeDefinition>? recipes = null, Random? random = null)
    {
        this.recipes = (recipes ?? CaptchaRecipeCatalog.Create()).ToArray();
        this.random = random ?? Random.Shared;
    }

    public CaptchaChallenge Create(string targetItemId, int distractorSlots = 8)
    {
        if (string.IsNullOrWhiteSpace(targetItemId)) throw new ArgumentException("Target item is required.", nameof(targetItemId));
        if (distractorSlots is < 0 or > 27) throw new ArgumentOutOfRangeException(nameof(distractorSlots));

        var plan = new Dictionary<string, int>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var steps = Expand(targetItemId, 1, plan, visiting);
        var inventory = new InventoryStack?[InventoryState.PlayerSlotCount];
        var slot = 0;
        foreach (var pair in plan.OrderBy(_ => random.Next()))
        {
            if (slot >= inventory.Length) throw new InvalidOperationException("Generated challenge requires too many starting items.");
            inventory[slot++] = new InventoryStack(pair.Key, pair.Value);
        }

        var distractors = new[]
        {
            "minecraft:dirt", "minecraft:cobblestone", "minecraft:apple", "minecraft:stick",
            "minecraft:coal", "minecraft:iron_ingot", "minecraft:oak_planks", "minecraft:stone"
        };
        for (var i = 0; i < distractorSlots && slot < inventory.Length; i++)
        {
            var id = distractors[random.Next(distractors.Length)];
            if (plan.ContainsKey(id)) continue;
            inventory[slot++] = new InventoryStack(id, random.Next(1, 4));
        }

        Shuffle(inventory);
        return new CaptchaChallenge(targetItemId, inventory, steps);
    }

    private int Expand(string itemId, int count, Dictionary<string, int> starting, HashSet<string> visiting)
    {
        var recipe = recipes.FirstOrDefault(r => r.ResultItemId == itemId);
        if (recipe is null)
        {
            starting[itemId] = starting.GetValueOrDefault(itemId) + count;
            return 0;
        }
        if (!visiting.Add(itemId)) throw new InvalidOperationException($"Recipe cycle detected for {itemId}.");

        var crafts = (int)Math.Ceiling(count / (double)recipe.ResultCount);
        var steps = 1;
        var requirements = recipe.Kind == RecipeKind.Shapeless
            ? recipe.Ingredients
            : recipe.Pattern.Where(x => x is not null).Select(x => x!).ToArray();

        foreach (var ingredient in requirements)
        {
            // Pick one canonical ingredient from a tag/alternative set for this challenge.
            var selected = ingredient.AcceptedItemIds.OrderBy(x => x, StringComparer.Ordinal).First();
            steps += Expand(selected, ingredient.Count * crafts, starting, visiting);
        }
        visiting.Remove(itemId);
        return steps;
    }

    private void Shuffle<T>(T[] values)
    {
        for (var i = values.Length - 1; i > 0; i--)
        {
            var j = random.Next(i + 1);
            (values[i], values[j]) = (values[j], values[i]);
        }
    }
}
