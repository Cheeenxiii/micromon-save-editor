using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Claunia.PropertyList;
using MicromonSave.Core.Plist;
using MicromonSave.Core.Save;

namespace MicromonSave.Editor;

/// <summary>
/// A save tool, like PKHeX's SAV editors: the controls are filled from the save, and nothing is written back
/// until Save is pressed.
/// </summary>
public abstract class ToolWindow : Window
{
    protected readonly Session Session;
    protected readonly MainWindow Main;

    protected ToolWindow(Session session, MainWindow main, string title, double width, double height)
    {
        Session = session;
        Main = main;
        Title = title;
        Width = width;
        Height = height;
        MinWidth = 360;
        MinHeight = 240;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#F3F3F3"));
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape)
                Close();
        };
    }

    protected SaveFile Save => Session.Save!;

    /// <summary>Puts the tool's body above a Save / Cancel row.</summary>
    protected void SetBody(Control body)
    {
        var save = new Button { Content = "Save", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        var cancel = new Button { Content = "Cancel", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        save.Click += (_, _) =>
        {
            Apply();
            Main.MarkDirty();
            Close();
        };
        cancel.Click += (_, _) => Close();
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(8),
            Children = { save, cancel },
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        Content = new DockPanel { Children = { buttons, body } };
    }

    protected abstract void Apply();

    protected static NumericUpDown Number(double value, double max, double min = 0, double width = 130) => new()
    {
        Value = (decimal)value,
        Minimum = (decimal)min,
        Maximum = (decimal)max,
        FormatString = "0",
        Increment = 1,
        Width = width,
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    protected static Grid Form(params (string Label, Control Field)[] rows)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("120,*"), RowSpacing = 5, Margin = new Thickness(10) };
        for (int i = 0; i < rows.Length; i++)
        {
            g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { Text = rows[i].Label, Classes = { "label" } };
            Grid.SetRow(label, i);
            Grid.SetRow(rows[i].Field, i);
            Grid.SetColumn(rows[i].Field, 1);
            g.Children.Add(label);
            g.Children.Add(rows[i].Field);
        }
        return g;
    }

    protected static TextBox SearchBox(Action<string> onChange)
    {
        var box = new TextBox { PlaceholderText = "Search", Margin = new Thickness(8, 8, 8, 4) };
        box.TextChanged += (_, _) => onChange(box.Text ?? "");
        return box;
    }
}

public sealed class TrainerWindow : ToolWindow
{
    readonly TextBox _name = new() { MaxLength = 12, Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
    readonly NumericUpDown _gold, _diamonds, _x, _y, _corrections;
    readonly ComboBox _avatar = new() { Width = 200 };
    readonly ComboBox _pet = new() { Width = 200 };
    readonly ComboBox _map = new() { Width = 260 };
    readonly ComboBox _direction = new() { Width = 120, ItemsSource = new[] { "Up", "Down", "Left", "Right" } };
    readonly StackPanel _avatarsOwned = new() { Orientation = Orientation.Vertical };
    readonly StackPanel _petsOwned = new() { Orientation = Orientation.Vertical };

    public TrainerWindow(Session session, MainWindow main) : base(session, main, "Trainer info", 560, 560)
    {
        var s = Save;
        var db = session.Db;
        _name.Text = s.TrainerName;
        _gold = Number(s.Gold, Taint.MaxMoney);
        _diamonds = Number(s.Diamonds, Taint.MaxMoney);
        _x = Number(s.PlayerX, 100000, -100000);
        _y = Number(s.PlayerY, 100000, -100000);
        _corrections = Number(s.Corrections, 1000000);

        var avatars = Union(db?.Avatars, s.Avatars.Strings(), s.CurrentAvatar);
        _avatar.ItemsSource = avatars;
        _avatar.SelectedItem = s.CurrentAvatar;
        var pets = new List<string> { "" };
        pets.AddRange(Union(db?.Pets, s.Pets.Strings(), s.CurrentPet).Where(p => p.Length > 0));
        _pet.ItemsSource = pets;
        _pet.SelectedItem = s.CurrentPet;
        _map.ItemsSource = Union(db?.Maps, [], s.MapName);
        _map.SelectedItem = s.MapName;
        _direction.SelectedItem = s.Direction;

        var ownedA = s.Avatars.Strings().ToHashSet();
        foreach (var a in avatars)
            _avatarsOwned.Children.Add(new CheckBox { Content = a, IsChecked = ownedA.Contains(a) });
        var ownedP = s.Pets.Strings().ToHashSet();
        foreach (var p in pets.Where(p => p.Length > 0))
            _petsOwned.Children.Add(new CheckBox { Content = p, IsChecked = ownedP.Contains(p) });

        var main1 = Form(
            ("Name", _name),
            ("Gold", _gold),
            ("Diamonds", _diamonds),
            ("Avatar", _avatar),
            ("Pet", _pet),
            ("Map", _map),
            ("X", _x),
            ("Y", _y),
            ("Facing", _direction),
            ("Corrections", _corrections));
        var note = new TextBlock
        {
            Text = "Corrections counts how often the game fixed impossible values. The map position is in map pixels; " +
                   "a bad position can leave the player inside a wall.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brushes.DimGray,
            Margin = new Thickness(10, 0, 10, 10),
        };
        var tabs = new TabControl
        {
            Items =
            {
                new TabItem { Header = "Main", Content = new ScrollViewer { Content = new StackPanel { Children = { main1, note } } } },
                new TabItem { Header = "Avatars", Content = new ScrollViewer { Content = new Border { Padding = new Thickness(10), Child = _avatarsOwned } } },
                new TabItem { Header = "Pets", Content = new ScrollViewer { Content = new Border { Padding = new Thickness(10), Child = _petsOwned } } },
            },
        };
        SetBody(tabs);
    }

    static List<string> Union(IEnumerable<string>? a, IEnumerable<string> b, string current) =>
        (a ?? []).Concat(b).Append(current).Where(x => x is not null).Distinct().OrderBy(x => x).ToList();

    protected override void Apply()
    {
        var s = Save;
        s.TrainerName = _name.Text ?? "";
        s.Gold = (int)(_gold.Value ?? 0);
        s.Diamonds = (int)(_diamonds.Value ?? 0);
        if (_avatar.SelectedItem is string a)
            s.CurrentAvatar = a;
        if (_pet.SelectedItem is string p)
            s.CurrentPet = p;
        if (_map.SelectedItem is string m)
            s.MapName = m;
        s.PlayerX = (double)(_x.Value ?? 0);
        s.PlayerY = (double)(_y.Value ?? 0);
        if (_direction.SelectedItem is string d)
            s.Direction = d;
        s.Corrections = (int)(_corrections.Value ?? 0);
        WriteList(s.Avatars, _avatarsOwned);
        WriteList(s.Pets, _petsOwned);
    }

    static void WriteList(NSArray list, StackPanel boxes)
    {
        var keep = boxes.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (string)c.Content!).ToHashSet();
        var existing = list.Strings().ToList();
        list.Clear();
        foreach (var e in existing.Where(keep.Contains))
            list.Add(new NSString(e));
        foreach (var k in keep.Where(k => !existing.Contains(k)))
            list.Add(new NSString(k));
    }
}

public sealed class BagWindow : ToolWindow
{
    readonly List<(string Item, NumericUpDown Box)> _rows = [];

    public BagWindow(Session session, MainWindow main) : base(session, main, "Bag", 560, 600)
    {
        var items = Save.ItemsData;
        var groups = items.Where(kv => kv.Value is NSDictionary)
            .Select(kv => (Name: kv.Key, Node: (NSDictionary)kv.Value))
            .GroupBy(x => x.Node.Str("Category", "Other"))
            .OrderBy(g => g.Key);
        var tabs = new TabControl();
        foreach (var g in groups)
        {
            var list = new StackPanel { Spacing = 2, Margin = new Thickness(8) };
            var tabRows = new List<NumericUpDown>();
            foreach (var (name, node) in g.OrderBy(x => x.Name))
            {
                var box = Number(node.Int("Amount"), 999, 0, 120);
                _rows.Add((name, box));
                tabRows.Add(box);
                var icon = new Image { Width = 26, Height = 26, Source = session.Images.Get(node.Str("Icon")) };
                var label = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, Width = 200 };
                ToolTip.SetTip(label, node.Str("Description"));
                list.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { icon, label, box } });
            }
            var all = new Button { Content = "Give all (99)", Margin = new Thickness(8, 0, 0, 8) };
            all.Click += (_, _) =>
            {
                foreach (var b in tabRows)
                    b.Value = Math.Max(b.Value ?? 0, g.Key == "Key" ? 1 : 99);
            };
            if (g.Key == "Key")
                all.Content = "Give all (1)";
            var none = new Button { Content = "Remove all", Margin = new Thickness(0, 0, 0, 8) };
            none.Click += (_, _) =>
            {
                foreach (var b in tabRows)
                    b.Value = 0;
            };
            var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { all, none } };
            DockPanel.SetDock(top, Dock.Top);
            tabs.Items.Add(new TabItem
            {
                Header = g.Key,
                Content = new DockPanel { Children = { top, new ScrollViewer { Content = list } } },
            });
        }
        var note = new TextBlock
        {
            Text = "Key items drive the story: giving one early can skip or break an event.",
            Foreground = Brushes.DimGray,
            Margin = new Thickness(8, 4),
            TextWrapping = TextWrapping.Wrap,
        };
        DockPanel.SetDock(note, Dock.Bottom);
        SetBody(new DockPanel { Children = { note, tabs } });
    }

    protected override void Apply()
    {
        foreach (var (item, box) in _rows)
            if (Save.GetItemAmount(item) != (int)(box.Value ?? 0))
                Save.SetItemAmount(item, (int)(box.Value ?? 0));
    }
}

public sealed class FlagsWindow : ToolWindow
{
    readonly List<CheckBox> _switches = [];
    readonly List<(string Key, NumericUpDown Box)> _variables = [];

    public FlagsWindow(Session session, MainWindow main) : base(session, main, "Event flags", 560, 620)
    {
        var sw = new StackPanel { Margin = new Thickness(8, 0, 8, 8) };
        foreach (var key in Save.Switches.Keys.OrderBy(k => k))
        {
            var c = new CheckBox { Content = key, IsChecked = Save.GetSwitch(key) };
            _switches.Add(c);
            sw.Children.Add(c);
        }
        var swSearch = SearchBox(t =>
        {
            foreach (var c in _switches)
                c.IsVisible = t.Length == 0 || ((string)c.Content!).Contains(t, StringComparison.OrdinalIgnoreCase);
        });
        DockPanel.SetDock(swSearch, Dock.Top);

        var vars = new StackPanel { Margin = new Thickness(8), Spacing = 3 };
        foreach (var key in Save.Variables.Keys.OrderBy(k => k))
        {
            var box = Number(Save.Variables.Num(key), 1000000, -1000000, 140);
            _variables.Add((key, box));
            vars.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { new TextBlock { Text = key, Width = 200, VerticalAlignment = VerticalAlignment.Center }, box },
            });
        }
        var warn = new TextBlock
        {
            Text = "Switches are the story's event flags (YES/NO). Changing them can skip scenes or make the game inconsistent: keep a copy of the save.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brushes.DimGray,
            Margin = new Thickness(8, 4),
        };
        DockPanel.SetDock(warn, Dock.Bottom);
        var tabs = new TabControl
        {
            Items =
            {
                new TabItem { Header = $"Switches ({_switches.Count})", Content = new DockPanel { Children = { swSearch, new ScrollViewer { Content = sw } } } },
                new TabItem { Header = $"Variables ({_variables.Count})", Content = new ScrollViewer { Content = vars } },
            },
        };
        SetBody(new DockPanel { Children = { warn, tabs } });
    }

    protected override void Apply()
    {
        foreach (var c in _switches)
        {
            var key = (string)c.Content!;
            if (Save.GetSwitch(key) != (c.IsChecked == true))
                Save.SetSwitch(key, c.IsChecked == true);
        }
        foreach (var (key, box) in _variables)
            if (Save.Variables.Num(key) != (double)(box.Value ?? 0))
                Save.Variables.SetNum(key, (double)(box.Value ?? 0));
    }
}

public sealed class QuestsWindow : ToolWindow
{
    static readonly string[] States = ["Not started", "In progress", "Completed"];
    readonly List<(NSDictionary Quest, ComboBox Box)> _rows = [];

    public QuestsWindow(Session session, MainWindow main) : base(session, main, "Quests", 680, 620)
    {
        var list = new StackPanel { Margin = new Thickness(8), Spacing = 3 };
        int n = 0;
        foreach (var q in Save.Quests.OfType<NSDictionary>())
        {
            n++;
            int status = Math.Clamp(SaveFile.GetQuestStatus(q), -1, 1);
            var box = new ComboBox { ItemsSource = States, SelectedIndex = status + 1, Width = 120 };
            _rows.Add((q, box));
            var text = new TextBlock
            {
                Text = $"{n}. {q.Str("ShortDescription")}  ({q.Str("GiverName")})",
                VerticalAlignment = VerticalAlignment.Center,
                Width = 500,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            ToolTip.SetTip(text, q.Str("Description"));
            list.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { box, text } });
        }
        var note = new TextBlock
        {
            Text = "A quest's status only changes the quest log; the story itself follows the event flags.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brushes.DimGray,
            Margin = new Thickness(8, 4),
        };
        DockPanel.SetDock(note, Dock.Bottom);
        SetBody(new DockPanel { Children = { note, new ScrollViewer { Content = list } } });
    }

    protected override void Apply()
    {
        foreach (var (q, box) in _rows)
        {
            int status = box.SelectedIndex - 1;
            if (SaveFile.GetQuestStatus(q) != status)
                SaveFile.SetQuestStatus(q, status);
        }
    }
}

public sealed class DexWindow : ToolWindow
{
    readonly List<(string Species, CheckBox Seen, CheckBox Captured, Control Row)> _rows = [];

    public DexWindow(Session session, MainWindow main) : base(session, main, "Micromon-dex", 520, 640)
    {
        var seen = Save.SeenMicromon.Strings().ToHashSet();
        var caught = Save.CapturedMicromon.Strings().ToHashSet();
        var names = (session.Db?.SpeciesOrder ?? []).Concat(seen).Concat(caught).Distinct().ToList();
        var list = new StackPanel { Margin = new Thickness(8), Spacing = 2 };
        int n = 0;
        foreach (var name in names)
        {
            n++;
            var s = new CheckBox { Content = "Seen", IsChecked = seen.Contains(name) };
            var c = new CheckBox { Content = "Captured", IsChecked = caught.Contains(name) };
            c.IsCheckedChanged += (_, _) =>
            {
                if (c.IsChecked == true)
                    s.IsChecked = true;
            };
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = $"{n:000}", Width = 34, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.Gray },
                    new Image { Width = 28, Height = 28, Source = session.Icon(name) },
                    new TextBlock { Text = name, Width = 130, VerticalAlignment = VerticalAlignment.Center },
                    s,
                    c,
                },
            };
            _rows.Add((name, s, c, row));
            list.Children.Add(row);
        }
        var search = SearchBox(t =>
        {
            foreach (var r in _rows)
                r.Row.IsVisible = t.Length == 0 || r.Species.Contains(t, StringComparison.OrdinalIgnoreCase);
        });
        var seenAll = new Button { Content = "Seen all" };
        seenAll.Click += (_, _) => _rows.ForEach(r => r.Seen.IsChecked = true);
        var caughtAll = new Button { Content = "Captured all" };
        caughtAll.Click += (_, _) => _rows.ForEach(r => r.Captured.IsChecked = true);
        var clear = new Button { Content = "Clear" };
        clear.Click += (_, _) => _rows.ForEach(r => r.Seen.IsChecked = r.Captured.IsChecked = false);
        var top = new StackPanel
        {
            Children =
            {
                search,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(8, 0, 8, 4), Children = { seenAll, caughtAll, clear } },
            },
        };
        DockPanel.SetDock(top, Dock.Top);
        SetBody(new DockPanel { Children = { top, new ScrollViewer { Content = list } } });
    }

    protected override void Apply()
    {
        Write(Save.SeenMicromon, _rows.Where(r => r.Seen.IsChecked == true).Select(r => r.Species));
        Write(Save.CapturedMicromon, _rows.Where(r => r.Captured.IsChecked == true).Select(r => r.Species));
    }

    /// <summary>Keeps the save's own order (the order the player met them) and appends the new ones.</summary>
    static void Write(NSArray list, IEnumerable<string> wanted)
    {
        var keep = wanted.ToHashSet();
        var existing = list.Strings().ToList();
        list.Clear();
        foreach (var e in existing.Where(keep.Contains))
            list.Add(new NSString(e));
        foreach (var k in keep.Where(k => !existing.Contains(k)))
            list.Add(new NSString(k));
    }
}
