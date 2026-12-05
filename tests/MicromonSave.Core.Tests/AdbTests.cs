using MicromonSave.Core.Phone;

namespace MicromonSave.Core.Tests;

public class AdbTests
{
    const string TwoDevices =
        "List of devices attached\n" +
        "192.168.1.20:37000    device product:p model:Phone_One device:p transport_id:1\n" +
        "R5CT000000X           unauthorized usb:1-2 transport_id:2\n\n";

    [Fact]
    public void ParsesDevices()
    {
        var d = Adb.ParseDevices(TwoDevices);
        Assert.Equal(2, d.Count);
        Assert.Equal("192.168.1.20:37000", d[0].Serial);
        Assert.True(d[0].IsReady);
        Assert.Equal("Phone One (192.168.1.20:37000)", d[0].Label);
        Assert.Equal("unauthorized", d[1].State);
        Assert.Null(d[1].Model);
    }

    [Fact]
    public void SkipsServerStartLines()
    {
        var d = Adb.ParseDevices("* daemon not running; starting now at tcp:5037\n* daemon started successfully\nList of devices attached\n\n");
        Assert.Empty(d);
    }

    [Fact]
    public void PicksTheOnlyReadyDevice()
    {
        Assert.Equal("192.168.1.20:37000", Adb.Single(Adb.ParseDevices(TwoDevices))!.Serial);
    }

    [Fact]
    public void AsksWhenSeveralAreReady()
    {
        var d = Adb.ParseDevices("List of devices attached\nA device\nB device\n");
        Assert.Null(Adb.Single(d));
    }

    [Fact]
    public void ExplainsNoDeviceAndUnauthorized()
    {
        Assert.Contains("No phone found", Assert.Throws<AdbException>(() => Adb.Single([])).Message);
        var only = Adb.ParseDevices("List of devices attached\nR5CT000000X unauthorized\n");
        Assert.Contains("Allow USB debugging", Assert.Throws<AdbException>(() => Adb.Single(only)).Message);
    }

    [Fact]
    public void ExplainsAMissingSave()
    {
        var adb = new Adb("adb", _ => (1, "", "adb: error: failed to stat remote object '" + Adb.RemoteSavePath + "': No such file or directory"));
        var e = Assert.Throws<AdbException>(() => adb.Pull("X", "DATA"));
        Assert.Contains("has no save", e.Message);
    }

    [Fact]
    public void PassesTheSerialOnEveryCall()
    {
        var calls = new List<string>();
        var adb = new Adb("adb", args =>
        {
            calls.Add(string.Join(' ', args));
            return (0, "", "");
        });
        adb.Pull("S1", "local");
        adb.Push("S1", "local");
        adb.ForceStop("S1");
        Assert.Equal(
        [
            "-s S1 pull " + Adb.RemoteSavePath + " local",
            "-s S1 push local " + Adb.RemoteSavePath,
            "-s S1 shell am force-stop " + Adb.Package,
        ], calls);
    }

    [Fact]
    public void FindsAdbInTheSdkFolder()
    {
        var sdk = Directory.CreateTempSubdirectory();
        try
        {
            var tools = Directory.CreateDirectory(Path.Combine(sdk.FullName, "platform-tools"));
            var exe = Path.Combine(tools.FullName, OperatingSystem.IsWindows() ? "adb.exe" : "adb");
            File.WriteAllText(exe, "");
            var adb = Adb.Find(null, name => name switch
            {
                "PATH" => "",
                "ANDROID_HOME" => sdk.FullName,
                _ => null,
            });
            Assert.Equal(exe, adb.ExePath);
        }
        finally
        {
            sdk.Delete(true);
        }
    }

    [Fact]
    public void AMissingConfiguredPathIsAnError()
    {
        var e = Assert.Throws<AdbException>(() => Adb.Find(Path.Combine(Path.GetTempPath(), "no-such-folder", "adb")));
        Assert.Contains("configured path", e.Message);
    }

    [Fact]
    public void RunsARealProgram()
    {
        if (OperatingSystem.IsWindows())
            return;
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            // A stand-in for adb that answers "devices -l" and copies files for pull and push.
            var exe = Path.Combine(dir.FullName, "adb");
            File.WriteAllText(exe,
                "#!/bin/sh\n" +
                "if [ \"$1\" = devices ]; then printf 'List of devices attached\\nEMU1 device model:Test\\n'; exit 0; fi\n" +
                "[ \"$1\" = -s ] && shift 2\n" +
                "case \"$1\" in pull) cp \"" + dir.FullName + "/phone\" \"$3\" ;; push) cp \"$2\" \"" + dir.FullName + "/phone\" ;; esac\n");
            File.SetUnixFileMode(exe, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.WriteAllText(Path.Combine(dir.FullName, "phone"), "save");

            var adb = Adb.Find(exe);
            var device = Adb.Single(adb.Devices())!;
            Assert.Equal("EMU1", device.Serial);
            var local = Path.Combine(dir.FullName, "DATA");
            adb.Pull(device.Serial, local);
            Assert.Equal("save", File.ReadAllText(local));
            File.WriteAllText(local, "edited");
            adb.Push(device.Serial, local);
            Assert.Equal("edited", File.ReadAllText(Path.Combine(dir.FullName, "phone")));
        }
        finally
        {
            dir.Delete(true);
        }
    }
}
