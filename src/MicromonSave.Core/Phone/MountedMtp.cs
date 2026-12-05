namespace MicromonSave.Core.Phone;

/// <summary>
/// Phones in USB file-transfer (MTP) mode that the Linux desktop has mounted as a folder:
/// GNOME through gvfs, KDE through kio-fuse.
/// </summary>
public static class MountedMtp
{
    /// <summary>The mounted phones, each one a folder whose children are its storages.</summary>
    public static IEnumerable<string> MountRoots(string runUserDir)
    {
        var gvfs = Path.Combine(runUserDir, "gvfs");
        foreach (var d in SafeDirs(gvfs).Where(d => Path.GetFileName(d).StartsWith("mtp:")))
            yield return d;
        foreach (var kio in SafeDirs(runUserDir).Where(d => Path.GetFileName(d).StartsWith("kio-fuse")))
            foreach (var d in SafeDirs(Path.Combine(kio, "mtp")))
                yield return d;
    }

    public static string DefaultRunUserDir() =>
        Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } dir ? dir : $"/run/user/{getuid()}";

    [System.Runtime.InteropServices.DllImport("libc")]
    static extern uint getuid();

    /// <summary>Finds the phones with a save, or explains why there is none.</summary>
    public static IReadOnlyList<MountedMtpPhone> Find(string? runUserDir = null)
    {
        var roots = MountRoots(runUserDir ?? DefaultRunUserDir()).ToList();
        if (roots.Count == 0)
            throw new PhoneException(
                "No phone in file-transfer mode was found. Connect the phone by USB, choose \"File transfer\" " +
                "in its USB notification, and open it once in your file manager so that the system mounts it. " +
                "Or use File > Open from phone (adb).");
        var phones = new List<MountedMtpPhone>();
        bool sawAndroidData = false;
        foreach (var root in roots)
            foreach (var storage in SafeDirs(root))
            {
                var save = Path.Combine([storage, .. PhonePaths.SaveRelative]);
                if (File.Exists(save))
                    phones.Add(new MountedMtpPhone(root, storage));
                else if (Directory.Exists(Path.Combine(storage, "Android", "data")))
                    sawAndroidData = true;
            }
        if (phones.Count > 0)
            return phones;
        if (sawAndroidData)
            throw new PhoneException(PhonePaths.NoSave("Android/data/" + PhonePaths.Package + "/files/DATA"));
        throw new PhoneException(PhonePaths.NotUnlocked);
    }

    /// <summary>A readable name from a mount folder such as "mtp:host=Google_Pixel_7_1A2B3C".</summary>
    public static string DeviceName(string root)
    {
        var name = Uri.UnescapeDataString(Path.GetFileName(root));
        var eq = name.IndexOf('=');
        if (name.StartsWith("mtp:") && eq >= 0)
            name = name[(eq + 1)..];
        return name.Replace('_', ' ').Trim();
    }

    static IEnumerable<string> SafeDirs(string dir)
    {
        try
        {
            return Directory.GetDirectories(dir);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}

public sealed class MountedMtpPhone(string root, string storage) : IPhone
{
    public string SavePath { get; } = Path.Combine([storage, .. PhonePaths.SaveRelative]);

    public string Label => $"{MountedMtp.DeviceName(root)} ({Path.GetFileName(storage)})";

    public string Where => Path.Combine([Path.GetFileName(storage), .. PhonePaths.SaveRelative]);

    public bool CanCloseGame => false;

    public void CloseGame() => throw new NotSupportedException();

    public void Pull(string local)
    {
        try
        {
            File.Copy(SavePath, local, overwrite: true);
        }
        catch (FileNotFoundException)
        {
            throw new PhoneException(PhonePaths.NoSave(Where));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new PhoneException($"Could not read the save from the phone. {PhonePaths.NotUnlocked}\n\n{e.Message}");
        }
    }

    public void Push(string local)
    {
        try
        {
            try
            {
                File.Copy(local, SavePath, overwrite: true);
            }
            catch (IOException)
            {
                // MTP mounts often cannot overwrite a file in place; replacing it works.
                File.Delete(SavePath);
                File.Copy(local, SavePath);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new PhoneException($"Could not write the save to the phone. {PhonePaths.NotUnlocked}\n\n{e.Message}");
        }
    }
}
