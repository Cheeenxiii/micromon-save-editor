using MicromonSave.Core.Save;

namespace MicromonSave.Core.Tests;

/// <summary>
/// Runs on saves written by the port when MICROMON_TEST_SAVES points to a folder of DATA files. Saves are not
/// part of the repository (they hold data copied from the game), so the test does nothing without it.
/// </summary>
public class RealSaveTests
{
    static IEnumerable<string> Saves()
    {
        var dir = Environment.GetEnvironmentVariable("MICROMON_TEST_SAVES");
        return dir is null || !Directory.Exists(dir) ? [] : Directory.GetFiles(dir, "*.DATA");
    }

    [Fact]
    public void LoadSaveLoadKeepsEverything()
    {
        foreach (var path in Saves())
        {
            var save = SaveFile.Load(path);
            var again = SaveFile.Parse(save.ToBytes());
            Assert.True(save.Root.Equals(again.Root), path);
            Assert.Equal(save.Gold, again.Gold);
            Assert.Equal(save.Gold, save.StoredMoneyField("Gold"));
            Assert.Equal(save.Diamonds, save.StoredMoneyField("SpecialGold"));
        }
    }

    [Fact]
    public void MoneyEditsOnRealSaves()
    {
        foreach (var path in Saves())
        {
            var save = SaveFile.Load(path);
            save.Gold = 12345;
            save.Diamonds = 678;
            var again = SaveFile.Parse(save.ToBytes());
            Assert.Equal(12345, again.Gold);
            Assert.Equal(678, again.Diamonds);
        }
    }
}
