using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Claunia.PropertyList;
using MicromonSave.Core.Data;
using MicromonSave.Core.Phone;
using MicromonSave.Core.Save;

namespace MicromonSave.Editor;

public enum Area
{
    Party,
    Storage,
}

public sealed record SlotRef(Area Area, int Index)
{
    public override string ToString() => Area == Area.Party ? $"Party slot {Index + 1}" : $"Storage slot {Index + 1}";
}

/// <summary>
/// The main window, after PKHeX's: the Micromon editor on the left, the save's slots and tools on the right.
/// </summary>
public partial class MainWindow : Window
{
    const int BoxSize = 30;

    readonly Session _session = new();
    readonly List<Border> _boxSlots = [];
    readonly List<Border> _partySlots = [];
    SlotRef? _viewed;
    SlotRef? _dragFrom;
    Point _dragStart;
    bool _dirty;
    bool _closingConfirmed;

    static string AppVersion =>
        typeof(MainWindow).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "";

    public MainWindow()
    {
        InitializeComponent();
        for (int i = 0; i < BoxSize; i++)
            _boxSlots.Add(MakeSlot(BoxGrid, 64));
        for (int i = 0; i < SaveFile.MaxParty; i++)
            _partySlots.Add(MakeSlot(PartyGrid, 84));

        OpenItem.Click += async (_, _) => await OpenSaveDialog();
        OpenDefaultItem.Click += (_, _) =>
        {
            if (Settings.DefaultSavePath() is { } p)
                OpenSave(p);
        };
        OpenPhoneItem.Click += async (_, _) => await OpenFromPhone(useAdb: false);
        OpenAdbItem.Click += async (_, _) => await OpenFromPhone(useAdb: true);
        AdbPathItem.Click += async (_, _) => await SetAdbPath();
        SaveItem.Click += (_, _) => SaveTo(_session.Save?.Path);
        SaveAsItem.Click += async (_, _) => await SaveAsDialog();
        GameFilesItem.Click += async (_, _) => await OpenGameFilesDialog(folder: false);
        GameFolderItem.Click += async (_, _) => await OpenGameFilesDialog(folder: true);
        ExitItem.Click += (_, _) => Close();
        NewMonsterItem.Click += (_, _) => NewMonster();
        HealPartyItem.Click += (_, _) => ForParty(m => m.Heal());
        LegalPartyItem.Click += (_, _) => ForParty(m =>
        {
            if (_session.Db?.Species.GetValueOrDefault(m.Species) is { } s && !m.IsEgg)
                Legality.SetLegalMax(m, s);
        });
        TrainerItem.Click += (_, _) => OpenTool(w => new TrainerWindow(_session, w));
        BagItem.Click += (_, _) => OpenTool(w => new BagWindow(_session, w));
        FlagsItem.Click += (_, _) => OpenTool(w => new FlagsWindow(_session, w));
        QuestsItem.Click += (_, _) => OpenTool(w => new QuestsWindow(_session, w));
        DexItem.Click += (_, _) => OpenTool(w => new DexWindow(_session, w));
        AboutItem.Click += async (_, _) => await Dialogs.Info(this, "About",
            $"Micromon Save Editor {AppVersion}\n\nEdits saves of the Micromon port. Its layout follows PKHeX.\n" +
            "Names and sprites are read from your own copy of the game.\n\nGPL-3.0");

        foreach (var (label, item) in new[] { ("Trainer info", TrainerItem), ("Bag", BagItem), ("Event flags", FlagsItem), ("Quests", QuestsItem), ("Micromon-dex", DexItem) })
        {
            var b = new Button { Content = label, Width = 120, Margin = new Thickness(0, 0, 6, 6) };
            b.Click += (_, _) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            SavButtons.Children.Add(b);
        }

        PrevBox.Click += (_, _) => BoxSelector.SelectedIndex = Math.Max(0, BoxSelector.SelectedIndex - 1);
        NextBox.Click += (_, _) => BoxSelector.SelectedIndex = Math.Min(BoxSelector.ItemCount - 1, BoxSelector.SelectedIndex + 1);
        BoxSelector.SelectionChanged += (_, _) => RefreshBox();
        Editor.Changed += () => { };

        Opened += (_, _) => Startup();
        Closing += OnClosing;
        UpdateEnabled();
    }

    void Startup()
    {
        var args = Environment.GetCommandLineArgs().Skip(1).ToList();
        string? ipa = null;
        string? save = null;
        for (int i = 0; i < args.Count - 1; i++)
        {
            if (args[i] == "--game-files")
                ipa = args[i + 1];
            if (args[i] == "--save")
                save = args[i + 1];
        }
        ipa ??= _session.Settings.GameFilesPath;
        if (ipa is not null && (File.Exists(ipa) || Directory.Exists(ipa)))
            TryOpenGameFiles(ipa);
        save ??= Settings.DefaultSavePath();
        if (save is not null && File.Exists(save))
            OpenSave(save);
        RefreshRecent();
        UpdateStatus();
    }

    // ---- Files ----

    async Task OpenSaveDialog()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open a Micromon save (DATA)",
            AllowMultiple = false,
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            OpenSave(path);
    }

    async void OpenSave(string path)
    {
        if (await ConfirmDiscard())
            await LoadSave(path, null);
    }

    async Task LoadSave(string path, PhoneSave? phone)
    {
        try
        {
            _session.Save = SaveFile.Load(path);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or FormatException or PropertyListFormatException)
        {
            await Dialogs.Info(this, "Cannot open the save", $"{(phone is null ? path : phone.Device.Label)}\n\n{e.Message}");
            return;
        }
        _session.Phone = phone;
        if (phone is null)
        {
            _session.Settings.AddRecent(path);
            _session.Settings.Save();
        }
        _dirty = false;
        _viewed = null;
        Editor.Clear();
        RefreshRecent();
        RefreshAll();
        if (_session.Save.Party.Count > 0)
            View(new SlotRef(Area.Party, 0));
    }

    void SaveTo(string? path)
    {
        if (_session.Save is null || path is null)
            return;
        if (_session.Phone is { } phone && path == phone.LocalPath)
        {
            _ = SaveToPhone(phone);
            return;
        }
        try
        {
            _session.Save.Save(path);
            _session.Phone = null;
            _dirty = false;
            _session.Settings.AddRecent(path);
            _session.Settings.Save();
            RefreshRecent();
            UpdateStatus($"Saved to {path} (previous file kept as DATA.bak).");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _ = Dialogs.Info(this, "Cannot save", e.Message);
        }
    }

    // ---- Phone ----

    static string PhoneFolder => System.IO.Path.Combine(Settings.Folder, "phone");

    async Task<Adb?> FindAdb()
    {
        try
        {
            return Adb.Find(_session.Settings.AdbPath);
        }
        catch (AdbException e)
        {
            await Dialogs.Info(this, "adb not found", e.Message);
            return null;
        }
    }

    /// <summary>Phones in USB file-transfer mode that hold a save.</summary>
    static IReadOnlyList<IPhone> FindMtpPhones()
    {
#if WINDOWS
        return Phone.WindowsMtp.Find();
#else
        if (OperatingSystem.IsMacOS())
            throw new PhoneException(
                "macOS cannot read phones in file-transfer mode by itself. Copy the save with an MTP app " +
                "(such as OpenMTP) and open it with File > Open save, or use File > Open from phone (adb).");
        return MountedMtp.Find();
#endif
    }

    static IReadOnlyList<IPhone> FindAdbPhones(Adb adb)
    {
        var devices = adb.Devices();
        var single = Adb.Single(devices);
        return single is not null
            ? [new AdbPhone(adb, single)]
            : devices.Where(d => d.IsReady).Select(d => (IPhone)new AdbPhone(adb, d)).ToList();
    }

    async Task<IPhone?> PickPhone(IReadOnlyList<IPhone> phones)
    {
        if (phones.Count == 1)
            return phones[0];
        var label = await Dialogs.Choose(this, "Choose the phone", "Several phones are connected. Which one has the game?",
            phones.Select(d => d.Label).ToList());
        return phones.FirstOrDefault(d => d.Label == label);
    }

    async Task OpenFromPhone(bool useAdb)
    {
        if (!await ConfirmDiscard())
            return;
        Adb? adb = null;
        if (useAdb && (adb = await FindAdb()) is null)
            return;
        try
        {
            UpdateStatus("Looking for the phone...");
            var phones = await Task.Run(() => adb is null ? FindMtpPhones() : FindAdbPhones(adb));
            if (await PickPhone(phones) is not { } phone)
            {
                UpdateStatus();
                return;
            }
            UpdateStatus($"Reading the save from {phone.Label}...");
            Directory.CreateDirectory(PhoneFolder);
            var local = System.IO.Path.Combine(PhoneFolder, "DATA");
            File.Delete(local);
            await Task.Run(() => phone.Pull(local));

            // The phone's original, kept in case the edited save ever needs to be undone.
            var backups = System.IO.Path.Combine(Settings.Folder, "phone-backups");
            Directory.CreateDirectory(backups);
            var backup = System.IO.Path.Combine(backups, $"DATA-{DateTime.Now:yyyyMMdd-HHmmss}.bak");
            File.Copy(local, backup, overwrite: true);

            await LoadSave(local, new PhoneSave(phone, local));
            UpdateStatus($"Opened the save from {phone.Label}. The phone's original is kept in {backup}.");
        }
        catch (Exception e) when (e is PhoneException or IOException or UnauthorizedAccessException)
        {
            UpdateStatus();
            await Dialogs.Info(this, "Cannot read the save from the phone", e.Message);
        }
    }

    async Task SaveToPhone(PhoneSave saved)
    {
        if (_session.Save is null)
            return;
        var phone = saved.Device;
        const string stopAndSave = "Close the game and save";
        const string save = "Save (the game is closed)";
        var text = $"Write the save to {phone.Label}?\n\n" +
                   "The game must be fully closed, not just in the background: a running game writes the save it has in memory " +
                   "over this one.";
        string? answer;
        if (phone.CanCloseGame)
            answer = await Dialogs.Ask(this, "Save to the phone",
                text + "\n\n\"Close the game and save\" force-stops the game first (adb shell am force-stop " +
                PhonePaths.Package + "). Anything not saved in the game is lost.",
                stopAndSave, save, "Cancel");
        else
            answer = await Dialogs.Ask(this, "Save to the phone",
                text + " Close it from the phone's recent apps before saving.", save, "Cancel");
        if (answer != stopAndSave && answer != save)
            return;
        try
        {
            _session.Save.Save(saved.LocalPath);
            UpdateStatus($"Writing the save to {phone.Label}...");
            var check = saved.LocalPath + ".check";
            await Task.Run(() =>
            {
                if (answer == stopAndSave)
                    phone.CloseGame();
                phone.Push(saved.LocalPath);
                File.Delete(check);
                phone.Pull(check);
            });
            var same = File.ReadAllBytes(check).AsSpan().SequenceEqual(File.ReadAllBytes(saved.LocalPath));
            File.Delete(check);
            if (!same)
                throw new PhoneException("The save read back from the phone differs from the one written. Try again with the game closed.");
            _dirty = false;
            UpdateStatus($"Saved to {phone.Label} ({phone.Where}).");
        }
        catch (Exception e) when (e is PhoneException or IOException or UnauthorizedAccessException)
        {
            UpdateStatus();
            await Dialogs.Info(this, "Cannot write the save to the phone", e.Message);
        }
    }

    async Task SetAdbPath()
    {
        string current;
        try
        {
            current = Adb.Find(_session.Settings.AdbPath).ExePath + (_session.Settings.AdbPath is null ? " (found automatically)" : "");
        }
        catch (AdbException e)
        {
            current = e.Message;
        }
        var answer = await Dialogs.Ask(this, "adb path", $"adb is used to open and save the Android port's save.\n\nCurrent: {current}",
            "Choose adb...", "Find automatically", "Cancel");
        if (answer == "Find automatically")
            _session.Settings.AdbPath = null;
        else if (answer == "Choose adb...")
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "The adb program", AllowMultiple = false });
            if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path)
                return;
            _session.Settings.AdbPath = path;
        }
        else
            return;
        _session.Settings.Save();
    }

    async Task SaveAsDialog()
    {
        if (_session.Save is null)
            return;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save the Micromon save as",
            SuggestedFileName = "DATA",
        });
        if (file?.TryGetLocalPath() is { } path)
            SaveTo(path);
    }

    async Task OpenGameFilesDialog(bool folder)
    {
        string? path = null;
        if (folder)
        {
            var dirs = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Folder with the game's files" });
            path = dirs.Count > 0 ? dirs[0].TryGetLocalPath() : null;
        }
        else
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Your Micromon IPA",
                FileTypeFilter = [new FilePickerFileType("iOS app") { Patterns = ["*.ipa"] }, FilePickerFileTypes.All],
            });
            path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        }
        if (path is not null)
            TryOpenGameFiles(path);
    }

    void TryOpenGameFiles(string path)
    {
        try
        {
            _session.OpenGameFiles(path);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or PropertyListFormatException)
        {
            _ = Dialogs.Info(this, "Cannot read the game files", $"{path}\n\n{e.Message}");
            return;
        }
        Editor.Init(_session);
        RefreshAll();
    }

    void RefreshRecent()
    {
        var items = _session.Settings.RecentSaves.Where(File.Exists).Select(p =>
        {
            var mi = new MenuItem { Header = p };
            mi.Click += (_, _) => OpenSave(p);
            return mi;
        }).ToList();
        RecentMenu.ItemsSource = items;
        RecentMenu.IsEnabled = items.Count > 0;
        OpenDefaultItem.IsEnabled = Settings.DefaultSavePath() is not null;
    }

    async Task<bool> ConfirmDiscard()
    {
        if (!_dirty)
            return true;
        var answer = await Dialogs.Ask(this, "Unsaved changes", "The save has changes that are not written yet. Discard them?", "Discard", "Cancel");
        return answer == "Discard";
    }

    async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!_dirty || _closingConfirmed)
            return;
        e.Cancel = true;
        if (await ConfirmDiscard())
        {
            _closingConfirmed = true;
            Close();
        }
    }

    void OpenTool(Func<MainWindow, Window> make)
    {
        if (_session.Save is null)
            return;
        var w = make(this);
        w.Closed += (_, _) => RefreshAll();
        w.ShowDialog(this);
    }

    public void MarkDirty()
    {
        _dirty = true;
        UpdateStatus();
    }

    // ---- Slots ----

    Border MakeSlot(Panel parent, double size)
    {
        var image = new Image { Stretch = Avalonia.Media.Stretch.Uniform, Margin = new Thickness(3) };
        var badge = new TextBlock
        {
            FontSize = 10,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 3, 1),
        };
        var border = new Border { Classes = { "slot" }, Width = size, Height = size, Child = new Grid { Children = { image, badge } } };
        var menu = new ContextMenu();
        foreach (var (label, act) in new (string, Action<SlotRef>)[] { ("View", View), ("Set", SetSlot), ("Delete", DeleteSlot) })
        {
            var mi = new MenuItem { Header = label };
            mi.Click += (_, _) =>
            {
                if (border.Tag is SlotRef r)
                    act(r);
            };
            menu.Items.Add(mi);
        }
        border.ContextMenu = menu;
        border.PointerPressed += (_, e) =>
        {
            if (border.Tag is SlotRef r && e.GetCurrentPoint(border).Properties.IsLeftButtonPressed)
            {
                _dragFrom = r;
                _dragStart = e.GetPosition(this);
            }
        };
        border.PointerReleased += (_, e) =>
        {
            var from = _dragFrom;
            _dragFrom = null;
            if (from is null || e.InitialPressMouseButton != MouseButton.Left)
                return;
            var target = SlotAt(e.GetPosition(this));
            bool moved = (e.GetPosition(this) - _dragStart) is var d && Math.Abs(d.X) + Math.Abs(d.Y) > 6;
            if (moved && target is not null && target != from)
                MoveSlot(from, target);
            else if (!moved)
                View(from);
        };
        parent.Children.Add(border);
        return border;
    }

    SlotRef? SlotAt(Point p)
    {
        for (var v = this.InputHitTest(p) as Visual; v is not null; v = v.GetVisualParent())
            if (v is Border { Tag: SlotRef r })
                return r;
        return null;
    }

    NSArray? Nodes(Area a) => a == Area.Party ? _session.Save?.PartyNodes : _session.Save?.StorageNodes;

    Monster? MonsterAt(SlotRef r)
    {
        var nodes = Nodes(r.Area);
        return nodes is not null && r.Index < nodes.Count && nodes[r.Index] is NSDictionary d ? new Monster(d) : null;
    }

    void View(SlotRef r)
    {
        var m = MonsterAt(r);
        if (m is null || m.IsEmptySlot)
            return;
        _viewed = r;
        Editor.Load(m.Clone(), r.ToString());
        RefreshSlots();
    }

    void SetSlot(SlotRef r)
    {
        var m = Editor.Current;
        var nodes = Nodes(r.Area);
        if (m is null || nodes is null)
            return;
        var node = m.Clone().Node;
        if (r.Area == Area.Party)
        {
            if (r.Index < nodes.Count)
                nodes[r.Index] = node;
            else if (nodes.Count < SaveFile.MaxParty)
                nodes.Add(node);
            else
                return;
        }
        else
        {
            while (nodes.Count < r.Index)
                nodes.Add(EmptySlot());
            if (r.Index < nodes.Count)
                nodes[r.Index] = node;
            else
                nodes.Add(node);
        }
        _viewed = new SlotRef(r.Area, Math.Min(r.Index, nodes.Count - 1));
        Editor.Load(m, _viewed.ToString());
        MarkDirty();
        RefreshAll();
    }

    async void DeleteSlot(SlotRef r)
    {
        var nodes = Nodes(r.Area);
        if (nodes is null || r.Index >= nodes.Count)
            return;
        if (r.Area == Area.Party)
        {
            if (nodes.Count <= 1)
            {
                await Dialogs.Info(this, "Party", "The party must keep at least one Micromon.");
                return;
            }
            nodes.RemoveAt(r.Index);
        }
        else
        {
            // A free den slot, as the Hatchery writes it.
            nodes[r.Index] = EmptySlot();
        }
        if (_viewed == r)
            _viewed = null;
        MarkDirty();
        RefreshAll();
    }

    void MoveSlot(SlotRef from, SlotRef to)
    {
        var src = Nodes(from.Area);
        var dst = Nodes(to.Area);
        if (src is null || dst is null || from.Index >= src.Count)
            return;
        var moving = src[from.Index];
        if (moving is NSDictionary d && new Monster(d).IsEmptySlot)
            return;
        if (to.Index < dst.Count)
        {
            // Swap. A party slot cannot take a free den slot.
            var other = dst[to.Index];
            if (from.Area == Area.Party && other is NSDictionary od && new Monster(od).IsEmptySlot)
            {
                if (src.Count <= 1)
                    return;
                dst[to.Index] = moving;
                src.RemoveAt(from.Index);
            }
            else
            {
                dst[to.Index] = moving;
                src[from.Index] = other;
            }
        }
        else
        {
            if (to.Area == Area.Party && from.Area != Area.Party && dst.Count >= SaveFile.MaxParty)
                return;
            if (from.Area == Area.Party && src.Count <= 1)
                return;
            if (from.Area == Area.Party)
                src.RemoveAt(from.Index);
            else
                src[from.Index] = EmptySlot();
            if (to.Area == Area.Party)
                dst.Add(moving);
            else
            {
                while (dst.Count < to.Index)
                    dst.Add(EmptySlot());
                dst.Add(moving);
            }
        }
        _viewed = null;
        MarkDirty();
        RefreshAll();
    }

    static NSDictionary EmptySlot() => new() { ["EMPTY"] = new NSString("YES") };

    void NewMonster()
    {
        var db = _session.Db;
        if (db is null || db.SpeciesOrder.Count == 0)
        {
            _ = Dialogs.Info(this, "New Micromon", "Open the game files first: a new Micromon is built from the game's data.");
            return;
        }
        var species = Editor.Current?.Species is { } s && db.Species.ContainsKey(s) ? s : db.SpeciesOrder[0];
        _viewed = null;
        Editor.Load(Legality.Create(db, species, 5, 5), "New Micromon (not in a slot yet: right-click a slot, Set)");
        RefreshSlots();
    }

    void ForParty(Action<Monster> act)
    {
        if (_session.Save is null)
            return;
        foreach (var m in _session.Save.Party)
            act(m);
        MarkDirty();
        RefreshAll();
        if (_viewed is { } v)
            View(v);
    }

    // ---- Refresh ----

    void RefreshAll()
    {
        int pages = 1;
        if (_session.Save is { } save)
            pages = Math.Max(1, save.StorageNodes.Count / BoxSize + 1);
        int keep = Math.Clamp(BoxSelector.SelectedIndex, 0, pages - 1);
        BoxSelector.ItemsSource = Enumerable.Range(1, pages).Select(i => $"Den {i}").ToList();
        BoxSelector.SelectedIndex = keep;
        RefreshSlots();
        UpdateEnabled();
        UpdateStatus();
    }

    void RefreshBox() => RefreshSlots();

    void RefreshSlots()
    {
        int page = Math.Max(0, BoxSelector.SelectedIndex);
        for (int i = 0; i < _boxSlots.Count; i++)
            Fill(_boxSlots[i], new SlotRef(Area.Storage, page * BoxSize + i));
        for (int i = 0; i < _partySlots.Count; i++)
            Fill(_partySlots[i], new SlotRef(Area.Party, i));
        RefreshSummary();
    }

    void Fill(Border slot, SlotRef r)
    {
        slot.Tag = r;
        var grid = (Grid)slot.Child!;
        var image = (Image)grid.Children[0];
        var badge = (TextBlock)grid.Children[1];
        var m = MonsterAt(r);
        bool empty = m is null || m.IsEmptySlot;
        slot.Classes.Set("empty", empty);
        slot.Classes.Set("selected", r == _viewed);
        image.Source = empty ? null : _session.Icon(m!.Species);
        image.Opacity = m?.IsEgg == true ? 0.45 : 1;
        badge.Text = empty ? "" : m!.IsEgg ? "Egg" : $"Lv {m.Level}";
        ToolTip.SetTip(slot, empty ? null : m!.IsEgg ? $"Egg of {m.Species}" : $"{m!.Nickname} ({m.Species}), level {m.Level}");
        if (!empty && image.Source is null)
            badge.Text = $"{m!.Species}\nLv {m.Level}";
        bool bad = !empty && _session.Db is not null && Legality.Check(m!, _session.Db).Any(i => i.Severity == Severity.Correction);
        slot.Background = bad ? new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#FFE0E0")) : null;
    }

    void RefreshSummary()
    {
        var s = _session.Save;
        if (s is null)
        {
            SaveSummary.Text = "No save open.";
            return;
        }
        SaveSummary.Text =
            $"Trainer: {s.TrainerName}\nGold: {s.Gold:N0}    Diamonds: {s.Diamonds:N0}\n" +
            $"Map: {s.MapName} ({s.PlayerX:0}, {s.PlayerY:0}), facing {s.Direction}\n" +
            $"Party: {s.Party.Count}    Storage: {s.Storage.Count(m => !m.IsEmptySlot)}\n" +
            $"Seen: {s.SeenMicromon.Count}    Captured: {s.CapturedMicromon.Count}\n" +
            $"Corrections counted by the game: {s.Corrections}";
    }

    void UpdateEnabled()
    {
        bool open = _session.Save is not null;
        SaveItem.IsEnabled = SaveAsItem.IsEnabled = open;
        TrainerItem.IsEnabled = BagItem.IsEnabled = FlagsItem.IsEnabled = QuestsItem.IsEnabled = DexItem.IsEnabled = open;
        HealPartyItem.IsEnabled = LegalPartyItem.IsEnabled = open;
        foreach (var c in SavButtons.Children)
            c.IsEnabled = open;
    }

    void UpdateStatus(string? message = null)
    {
        var s = _session.Save;
        var where = _session.Phone is { } ph ? $"{ph.Device.Label}: {ph.Device.Where}" : s?.Path;
        Title = s is null ? "Micromon Save Editor" : $"Micromon Save Editor - {where}{(_dirty ? " *" : "")}";
        if (message is not null)
        {
            StatusText.Text = message;
            return;
        }
        var parts = new List<string>();
        parts.Add(s is null ? "No save open (File > Open save)." : $"{where}{(_dirty ? " (modified)" : "")}");
        parts.Add(_session.Assets is null ? "No game files: names and sprites need your IPA (File > Game files)." : $"Game files: {_session.Assets.Source}");
        StatusText.Text = string.Join("    |    ", parts);
    }
}
