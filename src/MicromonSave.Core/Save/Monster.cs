using Claunia.PropertyList;
using MicromonSave.Core.Plist;

namespace MicromonSave.Core.Save;

/// <summary>
/// One Micromon entry of the save (an element of PLAYERDATA.PlayerMobimon or PLAYERDATA.Storage). It edits the
/// plist node in place, so keys the editor does not know are kept.
/// </summary>
public sealed class Monster(NSDictionary node)
{
    public static readonly string[] StatKeys = ["MAXHP", "HP", "MAXEP", "EP", "ATK", "DEF", "AGI"];

    public const int MaxSkills = 4;

    public NSDictionary Node { get; } = node;

    NSDictionary Stats
    {
        get
        {
            if (Node.Dict("Stats") is { } s)
                return s;
            s = new NSDictionary();
            Node["Stats"] = s;
            return s;
        }
    }

    public string Species
    {
        get => Node.Str("Name");
        set => Node.SetStr("Name", value);
    }

    public string Nickname
    {
        get => Node.Str("Nickname");
        set => Node.SetStr("Nickname", value);
    }

    /// <summary>A free Hatchery slot (EMPTY = YES).</summary>
    public bool IsEmptySlot => PlistExtensions.IsYes(Node.Str("EMPTY"));

    public bool IsEgg => PlistExtensions.IsYes(Node.Str("EGG"));

    public int HatchCounter
    {
        get => Node.Int("HatchCounter");
        set => Node.SetNum("HatchCounter", value);
    }

    public int Level
    {
        get => Stats.Int("LEVEL");
        set => Stats.SetNum("LEVEL", value);
    }

    public int Growth
    {
        get => Stats.Int("GROWTH");
        set => Stats.SetNum("GROWTH", value);
    }

    public double Exp
    {
        get => Stats.Num("EXP");
        set => Stats.SetNum("EXP", value);
    }

    public double NextExp
    {
        get => Stats.Num("NEXTEXP");
        set => Stats.SetNum("NEXTEXP", value);
    }

    public double GetStat(string key) => Stats.Num(key);

    public void SetStat(string key, double value) => Stats.SetNum(key, value);

    public List<string> Skills
    {
        get => Node.Array("Skills").Strings().ToList();
        set => Node["Skills"] = new NSArray(value.Select(s => (NSObject)new NSString(s)).ToArray());
    }

    public string PassiveSkill
    {
        get => Node.Str("PassiveSkill");
        set => Node.SetStr("PassiveSkill", value);
    }

    public int Battles
    {
        get => Node.Int("Battles");
        set => Node.SetNum("Battles", value);
    }

    public int Lost
    {
        get => Node.Int("Lost");
        set => Node.SetNum("Lost", value);
    }

    public List<string> Effects => Node.Array("Effects").Strings().ToList();

    public List<string> Loot => Node.Array("Loot").Strings().ToList();

    /// <summary>Restores HP and EP, as GameData healMicromon does.</summary>
    public void Heal()
    {
        SetStat("HP", Math.Truncate(GetStat("MAXHP")));
        SetStat("EP", Math.Truncate(GetStat("MAXEP")));
        Node["Effects"] = new NSArray();
    }

    public Monster Clone() => new((NSDictionary)PlistExtensions.DeepCopy(Node));

    public override string ToString() => IsEmptySlot ? "(empty)" : IsEgg ? $"Egg ({Species})" : $"{Nickname} ({Species})";
}
