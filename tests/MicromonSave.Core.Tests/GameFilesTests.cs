using System.Buffers.Binary;
using System.IO.Compression;
using MicromonSave.Core.Data;
using MicromonSave.Core.GameFiles;
using MicromonSave.Core.Save;

namespace MicromonSave.Core.Tests;

/// <summary>
/// Runs against the user's own game files when MICROMON_IPA points to the IPA (or an extracted folder);
/// nothing from the game is in the repository, so the tests do nothing without it.
/// </summary>
public class GameFilesTests
{
    static GameAssets? Assets()
    {
        var path = Environment.GetEnvironmentVariable("MICROMON_IPA");
        return path is null || !(File.Exists(path) || Directory.Exists(path)) ? null : GameAssets.Open(path);
    }

    [Fact]
    public void ReadsTheGameTables()
    {
        using var assets = Assets();
        if (assets is null)
            return;
        var db = GameDatabase.Load(assets);
        Assert.True(db.Species.Count > 100);
        Assert.Contains("Kriti", db.Species.Keys);
        Assert.Equal(db.Species.Count, db.SpeciesOrder.Count);
        Assert.Contains("Scratch", db.Skills.Keys);
        Assert.NotEmpty(db.PassiveSkills);
        Assert.Contains("Potion", db.Items.Keys);
        Assert.Contains("Boy", db.Avatars);
        Assert.Contains("minisite_research", db.Maps);
        Assert.True(db.CoreTemplate.ContainsKey("Stats"));
    }

    [Fact]
    public void ConvertsAppleImagesToStandardPngs()
    {
        using var assets = Assets();
        if (assets is null)
            return;
        var png = assets.ReadImage("Kriti_ATB.png");
        Assert.NotNull(png);
        Assert.False(CgbiPng.IsCgbi(png));
        Assert.Equal("IHDR"u8.ToArray(), png.AsSpan(12, 4).ToArray());
        int w = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
        int h = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
        Assert.True(w > 0 && h > 0);
        // The pixel data must inflate to one filter byte plus w*4 bytes per row.
        int idatLen = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33));
        using var z = new ZLibStream(new MemoryStream(png, 41, idatLen), CompressionMode.Decompress);
        using var ms = new MemoryStream();
        z.CopyTo(ms);
        Assert.Equal((w * 4 + 1) * h, ms.Length);
        Assert.NotNull(assets.ReadImage(new SpeciesInfoName("Kriti").RawSprite));
    }

    [Fact]
    public void NewMicromonPassTheGuardian()
    {
        using var assets = Assets();
        if (assets is null)
            return;
        var db = GameDatabase.Load(assets);
        foreach (var name in db.SpeciesOrder)
            foreach (var level in new[] { 1, 5, 50, 99 })
            {
                var m = Legality.Create(db, name, level, 10);
                Assert.DoesNotContain(Legality.Check(m, db), i => i.Severity == Severity.Correction);
            }
    }

    [Fact]
    public void PartiesInRealSavesPassTheGuardian()
    {
        using var assets = Assets();
        var dir = Environment.GetEnvironmentVariable("MICROMON_TEST_SAVES");
        if (assets is null || dir is null || !Directory.Exists(dir))
            return;
        var db = GameDatabase.Load(assets);
        foreach (var path in Directory.GetFiles(dir, "*.DATA"))
            foreach (var m in SaveFile.Load(path).Party)
                Assert.DoesNotContain(Legality.Check(m, db), i => i.Severity == Severity.Correction);
    }

    [Fact]
    public void LegalMaxIsAcceptedAndRaisesStats()
    {
        using var assets = Assets();
        if (assets is null)
            return;
        var db = GameDatabase.Load(assets);
        var m = Legality.Create(db, "Kriti", 5, 3);
        m.Level = 120;
        m.Growth = 15;
        m.SetStat("ATK", 9999);
        Assert.Contains(Legality.Check(m, db), i => i.Severity == Severity.Correction);
        Legality.SetLegalMax(m, db.Species["Kriti"]);
        Assert.Equal(99, m.Level);
        Assert.Equal(10, m.Growth);
        Assert.DoesNotContain(Legality.Check(m, db), i => i.Severity == Severity.Correction);
    }

    [Fact]
    public void SkillsFromEarlierFormsAndTheStartAreAccepted()
    {
        using var assets = Assets();
        if (assets is null)
            return;
        var db = GameDatabase.Load(assets);
        // The starting Ashran knows Scratch (given in the starting party data) and keeps it as an Ashgon.
        Assert.Contains("Ashran", db.EvolutionLine("Ashgon"));
        var m = Legality.Create(db, "Ashgon", 5, 10);
        m.Skills = ["Scratch", "Bite"];
        Assert.DoesNotContain(Legality.Check(m, db), i => i.Field == "Skills");
        m.Skills = ["Splash"];
        Assert.Contains(Legality.Check(m, db), i => i.Field == "Skills");
    }

    record SpeciesInfoName(string Name)
    {
        public string RawSprite => $"RawSprite_Front_{Name}.png";
    }
}
