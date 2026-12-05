using MicromonSave.Core.Plist;
using MicromonSave.Core.Save;

namespace MicromonSave.Core.Data;

public enum Severity
{
    /// <summary>The game's Guardian corrects this when the Micromon is in the party, and counts a correction.</summary>
    Correction,

    /// <summary>Not checked by the game, but no normal play gives it.</summary>
    Unusual,
}

public sealed record LegalityIssue(string Field, Severity Severity, string Message);

/// <summary>
/// The game's own consistency rules (Guardian analyzePartyStatsAndCorrectThem), plus a few checks of what normal
/// play can produce. Expected stats come from -[GameData generateDataForMicromon:withLevel:andGrowthRate:].
/// </summary>
public static class Legality
{
    public const int MaxLevel = 99;
    public const int MaxGrowth = 10;

    /// <summary>Stats a fresh Micromon has at this level and growth: the highest the Guardian accepts.</summary>
    public static Dictionary<string, double> ExpectedStats(SpeciesInfo s, int level, int growth)
    {
        double factor = growth / 5.0 + 1.0;
        float Scaled(string key)
        {
            int b = s.BaseStats.Int(key);
            return b + MathF.Floor((float)(level * factor * (b * 3.0 / 255.0)));
        }

        float maxhp = Scaled("MAXHP");
        float stamina = (float)s.BaseStats.Num("STAMINA");
        return new Dictionary<string, double>
        {
            ["MAXHP"] = maxhp,
            ["HP"] = maxhp,
            ["MAXEP"] = stamina,
            ["EP"] = stamina,
            ["ATK"] = Scaled("ATK"),
            ["DEF"] = Scaled("DEF"),
            ["AGI"] = (float)s.BaseStats.Num("AGI"),
            ["NEXTEXP"] = MathF.Floor((float)(level * 9.0)),
        };
    }

    public static List<LegalityIssue> Check(Monster m, GameDatabase db)
    {
        var issues = new List<LegalityIssue>();
        if (m.IsEmptySlot)
            return issues;
        if (!db.Species.TryGetValue(m.Species, out var s))
        {
            issues.Add(new("Species", Severity.Unusual, $"Unknown species \"{m.Species}\"."));
            return issues;
        }
        if (m.IsEgg)
            return issues;

        int level = m.Level, growth = m.Growth;
        if (level > MaxLevel)
            issues.Add(new("LEVEL", Severity.Correction, $"Level {level} is above {MaxLevel}."));
        if (level < 1)
            issues.Add(new("LEVEL", Severity.Unusual, "Level is below 1."));
        if (growth > MaxGrowth)
            issues.Add(new("GROWTH", Severity.Correction, $"Growth {growth} is above {MaxGrowth}."));
        if (growth < 1)
            issues.Add(new("GROWTH", Severity.Unusual, "Growth is below 1."));

        var expected = ExpectedStats(s, Math.Min(level, MaxLevel), Math.Min(growth, MaxGrowth));
        foreach (var key in Monster.StatKeys)
        {
            int have = (int)m.GetStat(key), want = (int)expected[key];
            if (have > want)
                issues.Add(new(key, Severity.Correction, $"{key} {have} is above the expected {want}."));
        }
        if ((int)m.GetStat("HP") > (int)m.GetStat("MAXHP"))
            issues.Add(new("HP", Severity.Unusual, "HP is above MAXHP."));
        if ((int)m.GetStat("EP") > (int)m.GetStat("MAXEP"))
            issues.Add(new("EP", Severity.Unusual, "EP is above MAXEP."));

        int next = (int)m.NextExp, wantNext = (int)expected["NEXTEXP"];
        if (next < wantNext - 10 || next > wantNext + 10)
            issues.Add(new("NEXTEXP", Severity.Correction, $"Next EXP {next} differs from the expected {wantNext}."));
        int nextForExp = next < wantNext - 10 || next > wantNext + 10 ? wantNext : next;
        if ((int)m.Exp > nextForExp + 10)
            issues.Add(new("EXP", Severity.Correction, $"EXP {(int)m.Exp} is above the next EXP {nextForExp}."));

        var skills = m.Skills;
        if (skills.Count > Monster.MaxSkills)
            issues.Add(new("Skills", Severity.Unusual, $"{skills.Count} skills; the game uses at most {Monster.MaxSkills}."));
        var learnable = LearnableSkills(db, s.Name, level);
        foreach (var sk in skills)
            if (!db.Skills.ContainsKey(sk))
                issues.Add(new("Skills", Severity.Unusual, $"Unknown skill \"{sk}\"."));
            else if (!learnable.Contains(sk))
                issues.Add(new("Skills", Severity.Unusual, $"{s.Name} does not learn {sk} by level {level}."));
        if (skills.Distinct().Count() != skills.Count)
            issues.Add(new("Skills", Severity.Unusual, "A skill is listed twice."));
        var passive = m.PassiveSkill;
        if (passive.Length > 0 && !LearnablePassives(db, s.Name, level).Contains(passive))
            issues.Add(new("PassiveSkill", Severity.Unusual, $"{s.Name} does not get {passive} by level {level}."));
        return issues;
    }

    /// <summary>
    /// Skills a Micromon of this species can know at this level: its own and its earlier forms' (evolving keeps
    /// the skills), plus those the game gives the starting party directly.
    /// </summary>
    public static HashSet<string> LearnableSkills(GameDatabase db, string species, int level)
    {
        var set = new HashSet<string>();
        foreach (var form in db.EvolutionLine(species))
        {
            if (db.Species.TryGetValue(form, out var info))
                set.UnionWith(info.SkillsUpToLevel(level));
            set.UnionWith(db.StartingSkills.GetValueOrDefault(form) ?? []);
        }
        return set;
    }

    public static HashSet<string> LearnablePassives(GameDatabase db, string species, int level)
    {
        var set = new HashSet<string>();
        foreach (var form in db.EvolutionLine(species))
            if (db.Species.TryGetValue(form, out var info))
                set.UnionWith(info.PassivesUpToLevel(level));
        return set;
    }

    /// <summary>Applies what the Guardian would correct, and sets stats to the highest accepted values.</summary>
    public static void SetLegalMax(Monster m, SpeciesInfo s)
    {
        m.Level = Math.Clamp(m.Level, 1, MaxLevel);
        m.Growth = Math.Clamp(m.Growth, 1, MaxGrowth);
        var expected = ExpectedStats(s, m.Level, m.Growth);
        foreach (var key in Monster.StatKeys)
            m.SetStat(key, expected[key]);
        m.NextExp = expected["NEXTEXP"];
        if (m.Exp > m.NextExp)
            m.Exp = Math.Max(0, m.NextExp - 5);
    }

    /// <summary>
    /// A new Micromon as the game makes one for a capture (CORE_DATA plus stats), with its latest four skills and
    /// its first passive.
    /// </summary>
    public static Monster Create(GameDatabase db, string species, int level, int growth)
    {
        var s = db.Species[species];
        var m = new Monster((Claunia.PropertyList.NSDictionary)PlistExtensions.DeepCopy(db.CoreTemplate));
        m.Species = species;
        m.Nickname = species;
        m.Level = level;
        m.Growth = growth;
        m.Exp = 0;
        SetLegalMax(m, s);
        m.Exp = 0;
        m.Skills = s.SkillsUpToLevel(level).Distinct().TakeLast(Monster.MaxSkills).ToList();
        m.PassiveSkill = s.PassivesUpToLevel(level).FirstOrDefault() ?? "";
        return m;
    }
}
