using System.IO.Compression;
using Claunia.PropertyList;

namespace MicromonSave.Core.GameFiles;

/// <summary>
/// Reads the game's files from the user's own copy: the IPA itself, or a folder of its files (an extracted
/// Mobimon.app, or the port's converted assets). Files are found by name wherever they sit, and the Retina
/// "-hd" variant is preferred for images, as the game did on a Retina iPhone.
/// </summary>
public sealed class GameAssets : IDisposable
{
    readonly ZipArchive? _zip;
    readonly Dictionary<string, string> _index = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, byte[]?> _imageCache = new(StringComparer.OrdinalIgnoreCase);

    GameAssets(string source, ZipArchive? zip)
    {
        Source = source;
        _zip = zip;
        if (zip is not null)
        {
            foreach (var e in zip.Entries)
                if (e.Name.Length > 0)
                    _index.TryAdd(e.Name, e.FullName);
        }
        else
        {
            foreach (var f in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
                _index.TryAdd(System.IO.Path.GetFileName(f), f);
        }
        if (!_index.ContainsKey("Mobimon_SYSTEM.plist"))
            throw new InvalidDataException("These are not Micromon's game files (Mobimon_SYSTEM.plist is missing).");
    }

    public string Source { get; }

    public static GameAssets Open(string path) =>
        Directory.Exists(path) ? new GameAssets(path, null) : new GameAssets(path, ZipFile.OpenRead(path));

    public bool Exists(string name) => _index.ContainsKey(name);

    public byte[]? Read(string name)
    {
        if (!_index.TryGetValue(name, out var where))
            return null;
        if (_zip is null)
            return File.ReadAllBytes(where);
        lock (_zip)
        {
            using var s = _zip.GetEntry(where)!.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
    }

    /// <summary>A plist as plain data, with *_SYSTEM archives decoded.</summary>
    public NSObject? ReadPlist(string name)
    {
        var bytes = Read(name);
        if (bytes is null)
            return null;
        var o = PropertyListParser.Parse(bytes);
        return KeyedArchive.IsArchive(o) ? KeyedArchive.DecodeGameData((NSDictionary)o) : o;
    }

    /// <summary>A standard PNG for an image name such as "Kriti_ATB.png", or null when the game has none.</summary>
    /// <param name="trim">Crop transparent borders.</param>
    public byte[]? ReadImage(string name, bool trim = false)
    {
        var cacheKey = trim ? name + "|trim" : name;
        lock (_imageCache)
            if (_imageCache.TryGetValue(cacheKey, out var cached))
                return cached;
        var stem = System.IO.Path.GetFileNameWithoutExtension(name);
        var ext = System.IO.Path.GetExtension(name);
        var bytes = Read(stem + "-hd" + ext) ?? Read(name);
        byte[]? png = null;
        if (bytes is not null)
        {
            try
            {
                png = CgbiPng.ToStandardPng(bytes, trim);
            }
            catch (InvalidDataException)
            {
            }
        }
        lock (_imageCache)
            _imageCache[cacheKey] = png;
        return png;
    }

    public void Dispose() => _zip?.Dispose();
}
