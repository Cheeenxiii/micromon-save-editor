using System.Globalization;
using Claunia.PropertyList;
using MicromonSave.Core.Plist;

namespace MicromonSave.Core.Save;

/// <summary>
/// The port's save: the DATA file, an XML plist with the original game's save dictionary (-[GameData saveGame]).
/// Everything is edited in place on the loaded tree; only the money fields are re-encoded on write.
/// </summary>
public sealed class SaveFile
{
    public const int MaxParty = 6;

    readonly Random _rng;

    SaveFile(NSDictionary root, string? path, Random rng)
    {
        Root = root;
        Path = path;
        _rng = rng;
        if (root.Dict("PLAYERDATA") is null)
            throw new InvalidDataException("Not a Micromon save: PLAYERDATA is missing.");
        if (!PlayerData.ContainsKey("GameVersion"))
            throw new InvalidDataException("Not a Micromon save: GameVersion is missing.");
    }

    public NSDictionary Root { get; }

    public string? Path { get; private set; }

    public NSDictionary PlayerData => Root.Dict("PLAYERDATA")!;

    public static SaveFile Load(string path, Random? rng = null) =>
        Parse(File.ReadAllBytes(path), path, rng);

    public static SaveFile Parse(byte[] data, string? path = null, Random? rng = null)
    {
        if (PropertyListParser.Parse(data) is not NSDictionary root)
            throw new InvalidDataException("Not a Micromon save: the file is not a dictionary plist.");
        return new SaveFile(root, path, rng ?? Random.Shared);
    }

    public byte[] ToBytes()
    {
        using var ms = new MemoryStream();
        PropertyListParser.SaveAsXml(Root, ms);
        var bytes = ms.ToArray();
        // The library writes a UTF-8 byte order mark; the game's own saves have none.
        return bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? bytes[3..] : bytes;
    }

    /// <summary>Writes the save through a temp file and a rename, keeping the previous file as DATA.bak.</summary>
    public void Save(string? path = null)
    {
        path ??= Path ?? throw new InvalidOperationException("No path to save to.");
        var bytes = ToBytes();
        var tmp = path + ".tmp";
        File.WriteAllBytes(tmp, bytes);
        if (File.Exists(path))
            File.Copy(path, path + ".bak", overwrite: true);
        File.Move(tmp, path, overwrite: true);
        Path = path;
    }

    // ---- Trainer ----

    public string TrainerName
    {
        get => PlayerData.Str("Name");
        set => PlayerData.SetStr("Name", value);
    }

    public int GameVersion => PlayerData.Int("GameVersion");

    public int TaintingLevel => PlayerData.Int("TaintingLevel");

    public int Corrections
    {
        get => PlayerData.Int("Corrections");
        set => PlayerData.SetNum("Corrections", value);
    }

    public string MapName
    {
        get => Root.Str("MAPNAME");
        set => Root.SetStr("MAPNAME", value);
    }

    public double PlayerX
    {
        get => Root.Num("PlayerX");
        set => Root.SetNum("PlayerX", value);
    }

    public double PlayerY
    {
        get => Root.Num("PlayerY");
        set => Root.SetNum("PlayerY", value);
    }

    /// <summary>Up, Down, Left or Right.</summary>
    public string Direction
    {
        get => Root.Str("PLAYERDIRECTION");
        set => Root.SetStr("PLAYERDIRECTION", value);
    }

    public string CurrentAvatar
    {
        get => PlayerData.Str("CurrentAvatar");
        set => PlayerData.SetStr("CurrentAvatar", value);
    }

    public string CurrentPet
    {
        get => PlayerData.Str("CurrentPet");
        set => PlayerData.SetStr("CurrentPet", value);
    }

    public NSArray Avatars => PlayerData.EnsureArray("Avatars");

    public NSArray Pets => PlayerData.EnsureArray("Pets");

    public NSArray Badges => PlayerData.EnsureArray("Badges");

    public NSArray SeenMicromon => PlayerData.EnsureArray("SeenMicromon");

    public NSArray CapturedMicromon => PlayerData.EnsureArray("CapturedMicromon");

    // ---- Money ----

    /// <summary>Gold as the game computes it on load: the sum of the decoded "gg" pieces.</summary>
    public int Gold
    {
        get => ReadMoney("gg");
        set => WriteMoney("Gold", "gg", value);
    }

    /// <summary>Diamonds (SpecialGold): the sum of the decoded "dd" pieces.</summary>
    public int Diamonds
    {
        get => ReadMoney("dd");
        set => WriteMoney("SpecialGold", "dd", value);
    }

    /// <summary>The Gold / SpecialGold field itself; the game rewrites it from the pieces on every save.</summary>
    public int StoredMoneyField(string key) =>
        (int)PlistExtensions.ParseLeadingNumber(Taint.Decode(PlayerData.Str(key), TaintingLevel));

    int ReadMoney(string piecesKey)
    {
        var pieces = PlayerData.Array(piecesKey);
        if (pieces is null || pieces.Count == 0)
            return 0;
        return Taint.SumPieces(pieces.Strings().Select(p => Taint.Decode(p, TaintingLevel)));
    }

    void WriteMoney(string fieldKey, string piecesKey, int value)
    {
        int level = TaintingLevel;
        PlayerData.SetStr(fieldKey, Taint.Encode(value.ToString(CultureInfo.InvariantCulture), level, _rng));
        var pieces = Taint.SplitPieces(value).Select(p => (NSObject)new NSString(Taint.Encode(p, level, _rng)));
        PlayerData[piecesKey] = new NSArray(pieces.ToArray());
    }

    // ---- Micromon ----

    public NSArray PartyNodes => PlayerData.EnsureArray("PlayerMobimon");

    public NSArray StorageNodes => PlayerData.EnsureArray("Storage");

    public IReadOnlyList<Monster> Party => PartyNodes.OfType<NSDictionary>().Select(n => new Monster(n)).ToList();

    public IReadOnlyList<Monster> Storage => StorageNodes.OfType<NSDictionary>().Select(n => new Monster(n)).ToList();

    // ---- Items ----

    public NSDictionary ItemsData => Root.Dict("ITEMSDATA") ?? throw new InvalidDataException("ITEMSDATA is missing.");

    public int GetItemAmount(string item) => ItemsData.Dict(item)?.Int("Amount") ?? 0;

    public void SetItemAmount(string item, int amount)
    {
        if (ItemsData.Dict(item) is { } d)
            d.SetNum("Amount", amount);
    }

    // ---- Flags and quests ----

    /// <summary>SWITCHES: event flags, "YES" or "NO".</summary>
    public NSDictionary Switches => Root.Dict("SWITCHES") ?? new NSDictionary();

    public bool GetSwitch(string key) => PlistExtensions.IsYes(Switches.Str(key));

    public void SetSwitch(string key, bool on) => Switches.SetStr(key, on ? "YES" : "NO");

    /// <summary>VARIABLES: event counters.</summary>
    public NSDictionary Variables => Root.Dict("VARIABLES") ?? new NSDictionary();

    public NSArray Quests => Root.Dict("QUESTDATA")?.Array("Quests") ?? new NSArray();

    /// <summary>Quest status: -1 not started, 0 in progress, 1 completed (QuestView, QuestDialog).</summary>
    public static int GetQuestStatus(NSDictionary quest) => quest.Int("Status");

    public static void SetQuestStatus(NSDictionary quest, int status) => quest.SetNum("Status", status);
}
