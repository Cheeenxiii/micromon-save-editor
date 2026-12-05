using MicromonSave.Core.Phone;

namespace MicromonSave.Core.Tests;

/// <summary>Linux desktop mounts; their folder names (such as "mtp:host=...") are not valid on Windows.</summary>
public sealed class MountedMtpTests : IDisposable
{
    readonly DirectoryInfo _run = Directory.CreateTempSubdirectory();

    public void Dispose() => _run.Delete(true);

    string Storage(string mount, string storage)
    {
        var dir = Path.Combine(_run.FullName, mount, storage);
        Directory.CreateDirectory(dir);
        return dir;
    }

    static string PutSave(string storage, string text = "save")
    {
        var save = Path.Combine([storage, .. PhonePaths.SaveRelative]);
        Directory.CreateDirectory(Path.GetDirectoryName(save)!);
        File.WriteAllText(save, text);
        return save;
    }

    [Fact]
    public void NothingMounted()
    {
        var e = Assert.Throws<PhoneException>(() => MountedMtp.Find(_run.FullName));
        Assert.Contains("file-transfer mode", e.Message);
    }

    [Fact]
    public void LockedPhoneShowsNoStorage()
    {
        if (OperatingSystem.IsWindows())
            return;
        Directory.CreateDirectory(Path.Combine(_run.FullName, "gvfs", "mtp:host=Google_Pixel_7_1A2B3C"));
        var e = Assert.Throws<PhoneException>(() => MountedMtp.Find(_run.FullName));
        Assert.Contains("Unlock it and allow file transfer", e.Message);
    }

    [Fact]
    public void GameNotUpdated()
    {
        if (OperatingSystem.IsWindows())
            return;
        var storage = Storage("gvfs/mtp:host=Google_Pixel_7_1A2B3C", "Internal shared storage");
        Directory.CreateDirectory(Path.Combine(storage, "Android", "data"));
        var e = Assert.Throws<PhoneException>(() => MountedMtp.Find(_run.FullName));
        Assert.Contains("has no save", e.Message);
    }

    [Fact]
    public void ReadsAndWritesTheSaveOnGvfsAndKio()
    {
        if (OperatingSystem.IsWindows())
            return;
        var gnome = Storage("gvfs/mtp:host=Google_Pixel_7_1A2B3C", "Internal shared storage");
        var kde = Storage("kio-fuse-AbCdEf/mtp/Pixel 8", "Interner gemeinsamer Speicher");
        var save = PutSave(gnome);
        PutSave(kde);

        var phones = MountedMtp.Find(_run.FullName);
        Assert.Equal(2, phones.Count);
        var phone = phones.Single(p => p.SavePath == save);
        Assert.Equal("Google Pixel 7 1A2B3C (Internal shared storage)", phone.Label);

        var local = Path.Combine(_run.FullName, "DATA");
        phone.Pull(local);
        Assert.Equal("save", File.ReadAllText(local));
        File.WriteAllText(local, "edited");
        phone.Push(local);
        Assert.Equal("edited", File.ReadAllText(save));
    }
}
