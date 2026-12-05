using Avalonia.Media.Imaging;
using MicromonSave.Core.Data;
using MicromonSave.Core.GameFiles;
using MicromonSave.Core.Phone;
using MicromonSave.Core.Save;

namespace MicromonSave.Editor;

/// <summary>What the windows share: the open save, the game data and its images.</summary>
public sealed class Session
{
    public Settings Settings { get; } = Settings.Load();
    public SaveFile? Save { get; set; }
    public GameAssets? Assets { get; private set; }
    public GameDatabase? Db { get; private set; }
    public Images Images { get; private set; } = new(null);

    /// <summary>Set when the open save was pulled from a phone: saving pushes it back there.</summary>
    public PhoneSave? Phone { get; set; }

    public void OpenGameFiles(string path)
    {
        var assets = GameAssets.Open(path);
        var db = GameDatabase.Load(assets);
        Assets?.Dispose();
        Assets = assets;
        Db = db;
        Images = new Images(assets);
        Settings.GameFilesPath = path;
        Settings.Save();
    }

    public Bitmap? Icon(string species) => Images.Get($"{species}_ATB.png");

    public Bitmap? Sprite(string species) => Images.Get($"RawSprite_Front_{species}.png", trim: true);
}

public sealed record NameItem(string Name, Bitmap? Icon)
{
    public override string ToString() => Name;
}

/// <summary>A save pulled from a phone: the device, and the local copy the editor works on.</summary>
public sealed record PhoneSave(AdbDevice Device, string LocalPath);
