using Claunia.PropertyList;
using MicromonSave.Core.GameFiles;
using MicromonSave.Core.Plist;

namespace MicromonSave.Core.Data;

public sealed record LevelEntry(int Level, IReadOnlyList<string> Names);

public sealed class SpeciesInfo
{
    public required string Name { get; init; }
    public required string Element { get; init; }
    public required string Category { get; init; }
    public required int Stars { get; init; }
    public required string Description { get; init; }

    /// <summary>"Name,level" of the evolution, or empty.</summary>
    public required string Evolution { get; init; }

    public required NSDictionary BaseStats { get; init; }
    public required IReadOnlyList<LevelEntry> SkillTree { get; init; }
    public required IReadOnlyList<LevelEntry> PassiveSkillTree { get; init; }

    public IEnumerable<string> SkillsUpToLevel(int level) =>
        SkillTree.Where(e => e.Level <= level).OrderBy(e => e.Level).SelectMany(e => e.Names);

    public IEnumerable<string> PassivesUpToLevel(int level) =>
        PassiveSkillTree.Where(e => e.Level <= level).OrderBy(e => e.Level).SelectMany(e => e.Names);

    public string RawSprite => $"RawSprite_Front_{Name}.png";

    public string Icon => $"{Name}_ATB.png";
}

public sealed record SkillInfo(string Name, string Description, string Element, string Category, int EP, int Attack, string Icon);

public sealed record ItemInfo(string Name, string Description, string Category, int Price, string Icon);

/// <summary>The game data the editor needs, read from the user's game files.</summary>
public sealed class GameDatabase
{
    public required IReadOnlyDictionary<string, SpeciesInfo> Species { get; init; }

    /// <summary>Species in the game's own order (Mobimon MICROMON_ORDER), then any left out of it.</summary>
    public required IReadOnlyList<string> SpeciesOrder { get; init; }

    /// <summary>The blank Micromon every new one starts from (Mobimon CORE_DATA).</summary>
    public required NSDictionary CoreTemplate { get; init; }

    public required IReadOnlyDictionary<string, SkillInfo> Skills { get; init; }
    public required IReadOnlyDictionary<string, SkillInfo> PassiveSkills { get; init; }
    public required IReadOnlyDictionary<string, ItemInfo> Items { get; init; }
    public required IReadOnlyList<string> Avatars { get; init; }
    public required IReadOnlyList<string> Pets { get; init; }
    public required IReadOnlyList<string> Maps { get; init; }

    /// <summary>For each species, the species that evolve into it (Mobimon "Evolution" read backwards).</summary>
    public required IReadOnlyDictionary<string, IReadOnlyList<string>> PreEvolutions { get; init; }

    /// <summary>Skills the game gives the starting party directly (PlayerData PlayerMobimon), by species.</summary>
    public required IReadOnlyDictionary<string, IReadOnlyList<string>> StartingSkills { get; init; }

    /// <summary>The species and every earlier form of it. Evolving keeps the skills, so all of them count.</summary>
    public IEnumerable<string> EvolutionLine(string species)
    {
        var seen = new HashSet<string>();
        var todo = new Stack<string>([species]);
        while (todo.Count > 0)
        {
            var s = todo.Pop();
            if (!seen.Add(s))
                continue;
            yield return s;
            foreach (var pre in PreEvolutions.GetValueOrDefault(s) ?? [])
                todo.Push(pre);
        }
    }

    public static GameDatabase Load(GameAssets assets)
    {
        var mobimon = assets.ReadPlist("Mobimon_SYSTEM.plist") as NSDictionary
                      ?? throw new InvalidDataException("Mobimon_SYSTEM.plist is unreadable.");
        var species = new Dictionary<string, SpeciesInfo>();
        foreach (var (name, v) in mobimon)
            if (v is NSDictionary d && d.Dict("BaseStats") is { } baseStats)
                species[name] = new SpeciesInfo
                {
                    Name = name,
                    Element = d.Str("Element"),
                    Category = d.Str("Category"),
                    Stars = d.Int("Stars"),
                    Description = d.Str("Description"),
                    Evolution = d.Str("Evolution"),
                    BaseStats = baseStats,
                    SkillTree = Tree(d.Dict("SkillTree")),
                    PassiveSkillTree = Tree(d.Dict("PassiveSkillTree")),
                };
        var order = mobimon.Array("MICROMON_ORDER").Strings().Where(species.ContainsKey).ToList();
        order.AddRange(species.Keys.Where(k => !order.Contains(k)).OrderBy(k => k, StringComparer.Ordinal));

        var skills = SkillTable(assets.ReadPlist("SkillsData_SYSTEM.plist"));
        var passives = SkillTable(assets.ReadPlist("PassiveSkillsData_SYSTEM.plist"));

        var items = new Dictionary<string, ItemInfo>();
        if (assets.ReadPlist("Items_SYSTEM.plist") is NSDictionary it)
            foreach (var (name, v) in it)
                if (v is NSDictionary d)
                    items[name] = new ItemInfo(name, d.Str("Description"), d.Str("Category"), d.Int("Price"), d.Str("Icon"));

        var pre = new Dictionary<string, List<string>>();
        foreach (var sp in species.Values)
        {
            var into = sp.Evolution.Split(',')[0].Trim();
            if (into.Length > 0)
            {
                if (!pre.TryGetValue(into, out var list))
                    pre[into] = list = [];
                list.Add(sp.Name);
            }
        }

        var starting = new Dictionary<string, List<string>>();
        if (assets.ReadPlist("PlayerData_SYSTEM.plist") is NSDictionary playerData)
            foreach (var m in playerData.Array("PlayerMobimon")?.OfType<NSDictionary>() ?? [])
            {
                var name = m.Str("Name");
                if (!starting.TryGetValue(name, out var list))
                    starting[name] = list = [];
                list.AddRange(m.Array("Skills").Strings());
            }

        var ap = assets.ReadPlist("AvatarsAndPets_SYSTEM.plist") as NSDictionary;
        var maps = assets.ReadPlist("MapPropertyData_SYSTEM.plist") as NSDictionary;

        return new GameDatabase
        {
            Species = species,
            SpeciesOrder = order,
            CoreTemplate = mobimon.Dict("CORE_DATA") ?? new NSDictionary(),
            Skills = skills,
            PassiveSkills = passives,
            Items = items,
            Avatars = ap?.Dict("Avatars")?.Keys.OrderBy(k => k).ToList() ?? [],
            Pets = ap?.Dict("Pets")?.Keys.OrderBy(k => k).ToList() ?? [],
            Maps = maps?.Keys.OrderBy(k => k).ToList() ?? [],
            PreEvolutions = pre.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value),
            StartingSkills = starting.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value),
        };
    }

    static List<LevelEntry> Tree(NSDictionary? d) =>
        d is null
            ? []
            : d.Select(kv => new LevelEntry(
                    (int)PlistExtensions.ParseLeadingNumber(kv.Key),
                    PlistExtensions.AsString(kv.Value).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
                .OrderBy(e => e.Level).ToList();

    static Dictionary<string, SkillInfo> SkillTable(NSObject? o)
    {
        var t = new Dictionary<string, SkillInfo>();
        if (o is NSDictionary d)
            foreach (var (name, v) in d)
                if (v is NSDictionary s)
                    t[name] = new SkillInfo(name, s.Str("Description"), s.Str("Element"), s.Str("Category"),
                        s.Int("EP"), s.Int("Attack"), s.Str("Icon"));
        return t;
    }
}
