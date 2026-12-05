using System.Diagnostics;

namespace MicromonSave.Core.Phone;

/// <summary>An adb failure, with a message meant for the user.</summary>
public sealed class AdbException(string message) : PhoneException(message);

/// <summary>A phone reached over adb.</summary>
public sealed class AdbPhone(Adb adb, AdbDevice device) : IPhone
{
    public AdbDevice Device => device;
    public string Label => device.Label;
    public string Where => Adb.RemoteSavePath;
    public bool CanCloseGame => true;
    public void CloseGame() => adb.ForceStop(device.Serial);
    public void Pull(string local) => adb.Pull(device.Serial, local);
    public void Push(string local) => adb.Push(device.Serial, local);
}

/// <summary>One line of <c>adb devices -l</c>.</summary>
public sealed record AdbDevice(string Serial, string State, string? Model)
{
    public bool IsReady => State == "device";

    public string Label => Model is null ? Serial : $"{Model.Replace('_', ' ')} ({Serial})";
}

/// <summary>
/// Runs adb to copy the Android port's save to and from a phone. The port keeps it in the app's
/// external files folder, which adb can read and write without root.
/// </summary>
public sealed class Adb
{
    public const string Package = "org.micromonport.game";
    public const string RemoteSavePath = "/sdcard/Android/data/" + Package + "/files/DATA";

    /// <summary>Runs adb with the given arguments and returns its exit code and output.</summary>
    public delegate (int ExitCode, string StdOut, string StdErr) Runner(IReadOnlyList<string> args);

    readonly Runner _run;

    public string ExePath { get; }

    public Adb(string exePath, Runner? runner = null)
    {
        ExePath = exePath;
        _run = runner ?? (args => RunProcess(exePath, args));
    }

    static string ExeName => OperatingSystem.IsWindows() ? "adb.exe" : "adb";

    /// <summary>Places adb is looked for, in order: the configured path, PATH, then the usual SDK folders.</summary>
    public static IEnumerable<string> Candidates(string? configured, Func<string, string?>? env = null)
    {
        env ??= Environment.GetEnvironmentVariable;
        if (!string.IsNullOrWhiteSpace(configured))
            yield return Directory.Exists(configured) ? Path.Combine(configured, ExeName) : configured;
        foreach (var dir in (env("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            yield return Path.Combine(dir.Trim('"'), ExeName);
        foreach (var name in new[] { "ANDROID_HOME", "ANDROID_SDK_ROOT" })
            if (env(name) is { Length: > 0 } sdk)
                yield return Path.Combine(sdk, "platform-tools", ExeName);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Android", "Sdk", "platform-tools", ExeName);
        else if (OperatingSystem.IsMacOS())
            yield return Path.Combine(home, "Library", "Android", "sdk", "platform-tools", ExeName);
        else
            yield return Path.Combine(home, "Android", "Sdk", "platform-tools", ExeName);
    }

    /// <summary>Finds adb. A configured path that does not exist is an error rather than silently skipped.</summary>
    public static Adb Find(string? configured, Func<string, string?>? env = null)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var exe = Directory.Exists(configured) ? Path.Combine(configured, ExeName) : configured;
            if (!File.Exists(exe))
                throw new AdbException($"adb was not found at the configured path:\n{exe}");
            return new Adb(exe);
        }
        foreach (var c in Candidates(null, env))
            if (File.Exists(c))
                return new Adb(c);
        throw new AdbException(
            "adb was not found. Install the Android SDK platform-tools, then add them to PATH " +
            "or set the path to adb in the editor (File > Phone: set adb path).");
    }

    public IReadOnlyList<AdbDevice> Devices()
    {
        var (code, stdout, stderr) = Run(["devices", "-l"]);
        if (code != 0)
            throw new AdbException(Explain(stderr, stdout));
        return ParseDevices(stdout);
    }

    public static IReadOnlyList<AdbDevice> ParseDevices(string output)
    {
        var list = new List<AdbDevice>();
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("List of devices") || line.StartsWith('*'))
                continue;
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
                continue;
            var model = parts.Skip(2).FirstOrDefault(p => p.StartsWith("model:"))?["model:".Length..];
            list.Add(new AdbDevice(parts[0], parts[1], model));
        }
        return list;
    }

    /// <summary>The device to use when there is a single ready one; otherwise the user has to choose.</summary>
    public static AdbDevice? Single(IReadOnlyList<AdbDevice> devices)
    {
        if (devices.Count == 0)
            throw new AdbException("No phone found. Connect it by USB (or pair it for wireless debugging) and turn on USB debugging.");
        var ready = devices.Where(d => d.IsReady).ToList();
        if (ready.Count == 0)
            throw new AdbException(StateMessage(devices[0]));
        return ready.Count == 1 ? ready[0] : null;
    }

    public static string StateMessage(AdbDevice d) => d.State switch
    {
        "unauthorized" => $"{d.Label} has not allowed this computer yet. Unlock the phone and accept the \"Allow USB debugging?\" prompt.",
        "offline" => $"{d.Label} is offline. Reconnect the cable, or turn USB debugging off and on again.",
        _ => $"{d.Label} is not ready (state: {d.State}).",
    };

    public void Pull(string serial, string local, string remote = RemoteSavePath)
    {
        var (code, stdout, stderr) = Run(["-s", serial, "pull", remote, local]);
        if (code != 0)
            throw new AdbException(Explain(stderr, stdout, remote));
    }

    public void Push(string serial, string local, string remote = RemoteSavePath)
    {
        var (code, stdout, stderr) = Run(["-s", serial, "push", local, remote]);
        if (code != 0)
            throw new AdbException(Explain(stderr, stdout, remote));
    }

    /// <summary>Closes the game, so that it cannot overwrite the pushed save with the one it has in memory.</summary>
    public void ForceStop(string serial)
    {
        var (code, stdout, stderr) = Run(["-s", serial, "shell", "am", "force-stop", Package]);
        if (code != 0)
            throw new AdbException(Explain(stderr, stdout));
    }

    (int, string, string) Run(IReadOnlyList<string> args) => _run(args);

    /// <summary>Turns adb's error output into a message for the user.</summary>
    public static string Explain(string stderr, string stdout, string? remote = null)
    {
        var text = (stderr + "\n" + stdout).Trim();
        if (text.Contains("No such file or directory") || text.Contains("does not exist"))
            return $"The phone has no save at {remote ?? RemoteSavePath}.\n\n" +
                   "Either the installed Micromon port is older than the version that keeps its save there " +
                   "(update it), or the game has not saved yet (save once in the game).";
        if (text.Contains("unauthorized"))
            return "The phone has not allowed this computer yet. Unlock it and accept the \"Allow USB debugging?\" prompt.";
        if (text.Contains("no devices") || text.Contains("not found"))
            return "The phone is no longer connected. Reconnect it and try again.";
        if (text.Contains("offline"))
            return "The phone is offline. Reconnect the cable, or turn USB debugging off and on again.";
        if (text.Contains("Permission denied"))
            return $"The phone refused access to {remote ?? RemoteSavePath} (permission denied).";
        return text.Length > 0 ? $"adb failed:\n{text}" : "adb failed.";
    }

    static (int, string, string) RunProcess(string exe, IReadOnlyList<string> args)
    {
        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        Process p;
        try
        {
            p = Process.Start(psi) ?? throw new AdbException($"Could not start {exe}.");
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new AdbException($"Could not start {exe}:\n{e.Message}");
        }
        using (p)
        {
            var stdout = p.StandardOutput.ReadToEndAsync();
            var stderr = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(TimeSpan.FromSeconds(60)))
            {
                try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                throw new AdbException("adb did not answer within a minute. Check the phone's connection.");
            }
            return (p.ExitCode, stdout.Result, stderr.Result);
        }
    }
}
