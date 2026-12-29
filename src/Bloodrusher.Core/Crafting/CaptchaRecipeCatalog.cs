namespace Bloodrusher.Core.Crafting;

/// <summary>
/// Curated starter recipe set for the Bloodrusher CAPTCHA, targeting Minecraft Java 1.21.4.
/// This is intentionally not the complete vanilla recipe registry.
/// </summary>
public static class CaptchaRecipeCatalog
{
    private static RecipeIngredient I(string id, int count = 1) => RecipeIngredient.Exact(id, count);
    private static RecipeIngredient Any(params string[] ids) => new(new HashSet<string>(ids, StringComparer.Ordinal));

    public static IReadOnlyList<RecipeDefinition> Create()
    {
        var recipes = new List<RecipeDefinition>();
        var woods = new[] { "oak", "spruce", "birch", "jungle", "acacia", "dark_oak", "mangrove", "cherry", "bamboo", "crimson", "warped", "pale_oak" };
        foreach (var wood in woods)
        {
            var plank = $"minecraft:{wood}_planks";
            var log = wood switch
            {
                "crimson" or "warped" => $"minecraft:{wood}_stem",
                "bamboo" => "minecraft:bamboo_block",
                _ => $"minecraft:{wood}_log"
            };
            recipes.Add(RecipeDefinition.Shapeless($"planks_from_{wood}", plank, wood == "bamboo" ? 2 : 4, I(log)));
        }

        var anyPlanks = Any(woods.Select(w => $"minecraft:{w}_planks").ToArray());
        recipes.Add(RecipeDefinition.Shaped("sticks", "minecraft:stick", 4, 1, 2, anyPlanks, anyPlanks));
        recipes.Add(RecipeDefinition.Shaped("crafting_table", "minecraft:crafting_table", 1, 2, 2, anyPlanks, anyPlanks, anyPlanks, anyPlanks));
        recipes.Add(RecipeDefinition.Shaped("chest", "minecraft:chest", 1, 3, 3,
            anyPlanks, anyPlanks, anyPlanks, anyPlanks, null, anyPlanks, anyPlanks, anyPlanks, anyPlanks));
        recipes.Add(RecipeDefinition.Shaped("furnace", "minecraft:furnace", 1, 3, 3,
            I("minecraft:cobblestone"), I("minecraft:cobblestone"), I("minecraft:cobblestone"),
            I("minecraft:cobblestone"), null, I("minecraft:cobblestone"),
            I("minecraft:cobblestone"), I("minecraft:cobblestone"), I("minecraft:cobblestone")));
        recipes.Add(RecipeDefinition.Shaped("torch", "minecraft:torch", 4, 1, 2, I("minecraft:coal"), I("minecraft:stick")));
        recipes.Add(RecipeDefinition.Shaped("bucket", "minecraft:bucket", 1, 3, 2,
            I("minecraft:iron_ingot"), null, I("minecraft:iron_ingot"),
            null, I("minecraft:iron_ingot"), null));
        recipes.Add(RecipeDefinition.Shaped("bread", "minecraft:bread", 1, 3, 1,
            I("minecraft:wheat"), I("minecraft:wheat"), I("minecraft:wheat")));
        recipes.Add(RecipeDefinition.Shaped("white_bed", "minecraft:white_bed", 1, 3, 2,
            I("minecraft:white_wool"), I("minecraft:white_wool"), I("minecraft:white_wool"),
            anyPlanks, anyPlanks, anyPlanks));
        recipes.Add(RecipeDefinition.Shaped("oak_boat", "minecraft:oak_boat", 1, 3, 2,
            I("minecraft:oak_planks"), null, I("minecraft:oak_planks"),
            I("minecraft:oak_planks"), I("minecraft:oak_planks"), I("minecraft:oak_planks")));

        AddToolRecipes(recipes, anyPlanks);
        AddArmorRecipes(recipes);
        return recipes;
    }

    private static void AddToolRecipes(List<RecipeDefinition> recipes, RecipeIngredient anyPlanks)
    {
        var materials = new[]
        {
            ("wooden", anyPlanks),
            ("stone", I("minecraft:cobblestone")),
            ("iron", I("minecraft:iron_ingot")),
            ("golden", I("minecraft:gold_ingot")),
            ("diamond", I("minecraft:diamond"))
        };
        foreach (var (prefix, material) in materials)
        {
            var stick = I("minecraft:stick");
            recipes.Add(RecipeDefinition.Shaped($"{prefix}_pickaxe", $"minecraft:{prefix}_pickaxe", 1, 3, 3,
                material, material, material, null, stick, null, null, stick, null));
            recipes.Add(RecipeDefinition.Shaped($"{prefix}_axe", $"minecraft:{prefix}_axe", 1, 3, 3,
                material, material, null, material, stick, null, null, stick, null));
            recipes.Add(RecipeDefinition.Shaped($"{prefix}_shovel", $"minecraft:{prefix}_shovel", 1, 1, 3,
                material, stick, stick));
            // Minecraft Java 1.21.4: two materials across the top,
            // then two sticks vertically in the right-hand column.
            recipes.Add(RecipeDefinition.Shaped($"{prefix}_hoe", $"minecraft:{prefix}_hoe", 1, 2, 3,
                material, material, null, stick, null, stick));
            recipes.Add(RecipeDefinition.Shaped($"{prefix}_sword", $"minecraft:{prefix}_sword", 1, 1, 3,
                material, material, stick));
        }
    }

    private static void AddArmorRecipes(List<RecipeDefinition> recipes)
    {
        var materials = new[] { "leather", "iron_ingot", "gold_ingot", "diamond" };
        var prefixes = new[] { "leather", "iron", "golden", "diamond" };
        for (var i = 0; i < materials.Length; i++)
        {
            var material = I($"minecraft:{materials[i]}");
            recipes.Add(RecipeDefinition.Shaped($"{prefixes[i]}_helmet", $"minecraft:{prefixes[i]}_helmet", 1, 3, 2,
                material, material, material, material, null, material));
            recipes.Add(RecipeDefinition.Shaped($"{prefixes[i]}_chestplate", $"minecraft:{prefixes[i]}_chestplate", 1, 3, 3,
                material, null, material, material, material, material, material, material, material));
            recipes.Add(RecipeDefinition.Shaped($"{prefixes[i]}_leggings", $"minecraft:{prefixes[i]}_leggings", 1, 3, 3,
                material, material, material, material, null, material, material, null, material));
            recipes.Add(RecipeDefinition.Shaped($"{prefixes[i]}_boots", $"minecraft:{prefixes[i]}_boots", 1, 3, 2,
                material, null, material, material, null, material));
        }
    }
}
