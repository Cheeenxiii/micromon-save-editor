#if WINDOWS
using MediaDevices;
using MicromonSave.Core.Phone;

namespace MicromonSave.Editor.Phone;

/// <summary>
/// Phones in USB file-transfer (MTP) mode on Windows. They have no drive letter, so they are reached
/// through the Windows Portable Devices API.
/// </summary>
public static class WindowsMtp
{
    public static IReadOnlyList<IPhone> Find()
    {
        var devices = MediaDevice.GetDevices().ToList();
        if (devices.Count == 0)
            throw new PhoneException(
                "No phone in file-transfer mode was found. Connect the phone by USB and choose \"File transfer\" " +
                "in its USB notification. Or use File > Open from phone (adb).");
        var phones = new List<IPhone>();
        bool sawAndroidData = false;
        foreach (var device in devices)
        {
            try
            {
                device.Connect();
                foreach (var storage in device.GetDirectories(@"\"))
                {
                    var save = storage + @"\" + string.Join('\\', PhonePaths.SaveRelative);
                    if (device.FileExists(save))
                        phones.Add(new WindowsMtpPhone(device, storage, save));
                    else if (device.DirectoryExists(storage + @"\Android\data"))
                        sawAndroidData = true;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
            }
            finally
            {
                if (device.IsConnected)
                    device.Disconnect();
            }
        }
        if (phones.Count > 0)
            return phones;
        if (sawAndroidData)
            throw new PhoneException(PhonePaths.NoSave(@"Android\data\" + PhonePaths.Package + @"\files\DATA"));
        throw new PhoneException(PhonePaths.NotUnlocked);
    }
}

public sealed class WindowsMtpPhone(MediaDevice device, string storage, string save) : IPhone
{
    public string Label => $"{device.FriendlyName} ({storage.TrimStart('\\')})";

    public string Where => save.TrimStart('\\');

    public bool CanCloseGame => false;

    public void CloseGame() => throw new NotSupportedException();

    public void Pull(string local) => Run("read the save from", () =>
    {
        if (!device.FileExists(save))
            throw new PhoneException(PhonePaths.NoSave(Where));
        File.Delete(local);
        device.DownloadFile(save, local);
    });

    public void Push(string local) => Run("write the save to", () =>
    {
        // The API cannot overwrite a file: the old one is removed first.
        if (device.FileExists(save))
            device.DeleteFile(save);
        device.UploadFile(local, save);
    });

    void Run(string what, Action act)
    {
        try
        {
            device.Connect();
            act();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            throw new PhoneException($"Could not {what} the phone. {PhonePaths.NotUnlocked}\n\n{e.Message}");
        }
        finally
        {
            if (device.IsConnected)
                device.Disconnect();
        }
    }
}
#endif
