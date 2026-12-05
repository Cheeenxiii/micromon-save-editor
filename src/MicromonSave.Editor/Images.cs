using Avalonia.Media.Imaging;
using MicromonSave.Core.GameFiles;

namespace MicromonSave.Editor;

/// <summary>Bitmaps from the game files, decoded once.</summary>
public sealed class Images(GameAssets? assets)
{
    readonly Dictionary<string, Bitmap?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public Bitmap? Get(string name, bool trim = false)
    {
        if (assets is null || string.IsNullOrEmpty(name))
            return null;
        var key = trim ? name + "|trim" : name;
        if (_cache.TryGetValue(key, out var b))
            return b;
        var png = assets.ReadImage(name, trim);
        try
        {
            b = png is null ? null : new Bitmap(new MemoryStream(png));
        }
        catch (Exception)
        {
            b = null;
        }
        _cache[key] = b;
        return b;
    }
}
