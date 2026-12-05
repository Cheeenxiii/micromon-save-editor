namespace MicromonSave.Core.Phone;

/// <summary>A phone problem, with a message meant for the user.</summary>
public class PhoneException(string message) : Exception(message);

/// <summary>A phone with the Android port's save on it, reached over USB file transfer or adb.</summary>
public interface IPhone
{
    string Label { get; }

    /// <summary>Where the save is on the phone, for display.</summary>
    string Where { get; }

    /// <summary>Whether <see cref="CloseGame"/> can force-stop the game (only adb can).</summary>
    bool CanCloseGame { get; }

    void CloseGame();

    void Pull(string local);

    void Push(string local);
}

public static class PhonePaths
{
    public const string Package = "org.micromonport.game";

    /// <summary>The save, relative to the phone's shared storage.</summary>
    public static readonly string[] SaveRelative = ["Android", "data", Package, "files", "DATA"];

    public const string NotUnlocked =
        "The phone does not show its files. Unlock it and allow file transfer " +
        "(the USB notification, \"File transfer\"), then try again.";

    public static string NoSave(string where) =>
        $"The phone has no save at {where}.\n\n" +
        "Either the installed Micromon port is older than the version that keeps its save there " +
        "(update it), or the game has not saved yet (save once in the game).";
}
