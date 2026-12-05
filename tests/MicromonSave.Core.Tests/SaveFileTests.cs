using Claunia.PropertyList;
using MicromonSave.Core.Save;

namespace MicromonSave.Core.Tests;

public class SaveFileTests
{
    /// <summary>A minimal save with the keys the editor reads, built in code (no game data).</summary>
    static byte[] SyntheticSave(int taintingLevel)
    {
        var rng = new Random(5);
        var pd = new NSDictionary
        {
            ["GameVersion"] = new NSNumber(5),
            ["TaintingLevel"] = new NSNumber(taintingLevel),
            ["Name"] = new NSString("Tamer"),
            ["Gold"] = new NSString(Taint.Encode("40", taintingLevel, rng)),
            ["SpecialGold"] = new NSString(Taint.Encode("0", taintingLevel, rng)),
            ["gg"] = new NSArray(Taint.SplitPieces(40).Select(p => (NSObject)new NSString(Taint.Encode(p, taintingLevel, rng))).ToArray()),
            ["dd"] = new NSArray(Taint.SplitPieces(0).Select(p => (NSObject)new NSString(Taint.Encode(p, taintingLevel, rng))).ToArray()),
            ["PlayerMobimon"] = new NSArray(new NSDictionary
            {
                ["Name"] = new NSString("Kriti"),
                ["Nickname"] = new NSString("Kriti"),
                ["Skills"] = new NSArray(new NSString("Scratch")),
                ["Stats"] = new NSDictionary { ["LEVEL"] = new NSNumber(3), ["HP"] = new NSNumber(40.0), ["MAXHP"] = new NSNumber(45.0) },
            }),
            ["Storage"] = new NSArray(),
        };
        var root = new NSDictionary
        {
            ["PLAYERDATA"] = pd,
            ["ITEMSDATA"] = new NSDictionary { ["Potion"] = new NSDictionary { ["Amount"] = new NSNumber(2) } },
            ["SWITCHES"] = new NSDictionary { ["HaveBackpack"] = new NSString("NO") },
            ["MAPNAME"] = new NSString("minisite_research"),
            ["PlayerX"] = new NSNumber(763.0),
            ["PlayerY"] = new NSNumber(134.0),
        };
        using var ms = new MemoryStream();
        PropertyListParser.SaveAsXml(root, ms);
        return ms.ToArray();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void MoneyEditsSurviveARoundTrip(int level)
    {
        var save = SaveFile.Parse(SyntheticSave(level));
        Assert.Equal(40, save.Gold);
        save.Gold = 98765;
        save.Diamonds = 321;
        var again = SaveFile.Parse(save.ToBytes());
        Assert.Equal(98765, again.Gold);
        Assert.Equal(321, again.Diamonds);
        Assert.Equal(98765, again.StoredMoneyField("Gold"));
        Assert.Equal(321, again.StoredMoneyField("SpecialGold"));
    }

    [Fact]
    public void EditsKeepNumberTypes()
    {
        var save = SaveFile.Parse(SyntheticSave(2));
        var m = save.Party[0];
        m.Level = 10;
        m.SetStat("HP", 50);
        var stats = (NSDictionary)SaveFile.Parse(save.ToBytes()).Party[0].Node["Stats"];
        Assert.True(((NSNumber)stats["LEVEL"]).isInteger());
        Assert.True(((NSNumber)stats["HP"]).isReal());
    }

    [Fact]
    public void FlagsItemsAndTrainer()
    {
        var save = SaveFile.Parse(SyntheticSave(1));
        save.SetSwitch("HaveBackpack", true);
        save.SetItemAmount("Potion", 99);
        save.TrainerName = "Edward";
        var again = SaveFile.Parse(save.ToBytes());
        Assert.True(again.GetSwitch("HaveBackpack"));
        Assert.Equal(99, again.GetItemAmount("Potion"));
        Assert.Equal("Edward", again.TrainerName);
    }

    [Fact]
    public void WritesNoByteOrderMark()
    {
        var bytes = SaveFile.Parse(SyntheticSave(1)).ToBytes();
        Assert.Equal((byte)'<', bytes[0]);
    }

    [Fact]
    public void RejectsOtherPlists()
    {
        using var ms = new MemoryStream();
        PropertyListParser.SaveAsXml(new NSDictionary { ["A"] = new NSString("B") }, ms);
        Assert.Throws<InvalidDataException>(() => SaveFile.Parse(ms.ToArray()));
    }
}
