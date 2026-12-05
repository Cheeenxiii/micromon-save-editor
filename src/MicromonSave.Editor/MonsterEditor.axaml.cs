using Avalonia.Controls;
using Avalonia.Layout;
using MicromonSave.Core.Data;
using MicromonSave.Core.Save;

namespace MicromonSave.Editor;

/// <summary>
/// The left-hand editor, laid out like PKHeX's Pokémon editor. It works on a copy of a Micromon; the main window
/// writes the copy into a slot with Set.
/// </summary>
public partial class MonsterEditor : UserControl
{
    const string None = "(none)";

    Session? _session;
    bool _loading;
    readonly Dictionary<string, (TextBlock Base, NumericUpDown Value, TextBlock Max)> _stats = new();
    readonly ComboBox[] _skillBoxes;

    public MonsterEditor()
    {
        InitializeComponent();
        _skillBoxes = [Skill1, Skill2, Skill3, Skill4];
        BuildStatsGrid();

        SpeciesBox.SelectionChanged += (_, _) => Edit(m =>
        {
            if (SpeciesBox.SelectedItem is NameItem n)
                m.Species = n.Name;
        }, refreshSpecies: true);
        NicknameBox.TextChanged += (_, _) => Edit(m => m.Nickname = NicknameBox.Text ?? "");
        LevelBox.ValueChanged += (_, _) => Edit(m => m.Level = (int)(LevelBox.Value ?? 1), refreshSkills: true);
        GrowthBox.ValueChanged += (_, _) => Edit(m => m.Growth = (int)(GrowthBox.Value ?? 1));
        ExpBox.ValueChanged += (_, _) => Edit(m => m.Exp = (double)(ExpBox.Value ?? 0));
        NextExpBox.ValueChanged += (_, _) => Edit(m => m.NextExp = (double)(NextExpBox.Value ?? 0));
        EggBox.IsCheckedChanged += (_, _) => Edit(m => m.Node["EGG"] = new Claunia.PropertyList.NSString(EggBox.IsChecked == true ? "YES" : "NO"));
        HatchBox.ValueChanged += (_, _) => Edit(m => m.HatchCounter = (int)(HatchBox.Value ?? 0));
        BattlesBox.ValueChanged += (_, _) => Edit(m => m.Battles = (int)(BattlesBox.Value ?? 0));
        LostBox.ValueChanged += (_, _) => Edit(m => m.Lost = (int)(LostBox.Value ?? 0));
        foreach (var box in _skillBoxes)
            box.SelectionChanged += (_, _) => Edit(WriteSkills);
        PassiveBox.SelectionChanged += (_, _) => Edit(m =>
            m.PassiveSkill = PassiveBox.SelectedItem is NameItem { Name: not None } n ? n.Name : "");
        LearnableOnly.IsCheckedChanged += (_, _) =>
        {
            if (!_loading)
                FillSkillLists();
        };
        LegalMaxButton.Click += (_, _) => Edit(m =>
        {
            if (Species is { } s)
                Legality.SetLegalMax(m, s);
        }, reload: true);
        HealButton.Click += (_, _) => Edit(m => m.Heal(), reload: true);
        IsEnabled = false;
    }

    /// <summary>The Micromon being edited (a copy), or null.</summary>
    public Monster? Current { get; private set; }

    public event Action? Changed;

    SpeciesInfo? Species => Current is null || _session?.Db is null ? null : _session.Db.Species.GetValueOrDefault(Current.Species);

    public void Init(Session session)
    {
        _session = session;
        _loading = true;
        SpeciesBox.ItemsSource = session.Db is null
            ? null
            : session.Db.SpeciesOrder.Select(n => new NameItem(n, session.Icon(n))).ToList();
        _loading = false;
        if (Current is not null)
            Load(Current, SlotLabel.Text ?? "");
    }

    public void Load(Monster copy, string slotLabel)
    {
        Current = copy;
        SlotLabel.Text = slotLabel;
        IsEnabled = !copy.IsEmptySlot;
        Reload();
    }

    public void Clear()
    {
        Current = null;
        IsEnabled = false;
        SlotLabel.Text = "";
        SpriteImage.Source = null;
        LegalIcon.Text = LegalSummary.Text = IssueList.Text = "";
    }

    void Reload()
    {
        var m = Current;
        if (m is null)
            return;
        _loading = true;
        try
        {
            SelectSpecies(m.Species);
            NicknameBox.Text = m.Nickname;
            LevelBox.Value = m.Level;
            GrowthBox.Value = m.Growth;
            ExpBox.Value = (decimal)m.Exp;
            NextExpBox.Value = (decimal)m.NextExp;
            EggBox.IsChecked = m.IsEgg;
            HatchBox.Value = m.HatchCounter;
            BattlesBox.Value = m.Battles;
            LostBox.Value = m.Lost;
            EffectsText.Text = m.Effects.Count == 0 ? None : string.Join(", ", m.Effects);
            LootText.Text = m.Loot.Count == 0 ? None : string.Join(", ", m.Loot);
            foreach (var key in Monster.StatKeys)
                _stats[key].Value.Value = (decimal)m.GetStat(key);
            RefreshSpecies();
            FillSkillLists();
        }
        finally
        {
            _loading = false;
        }
        RefreshLegality();
    }

    void SelectSpecies(string name)
    {
        if (SpeciesBox.ItemsSource is not List<NameItem> items)
            return;
        var item = items.FirstOrDefault(i => i.Name == name);
        if (item is null && name.Length > 0)
        {
            item = new NameItem(name, null);
            items.Insert(0, item);
            SpeciesBox.ItemsSource = null;
            SpeciesBox.ItemsSource = items;
        }
        SpeciesBox.SelectedItem = item;
    }

    void Edit(Action<Monster> change, bool refreshSpecies = false, bool refreshSkills = false, bool reload = false)
    {
        if (_loading || Current is null)
            return;
        change(Current);
        if (reload)
        {
            Reload();
        }
        else
        {
            _loading = true;
            try
            {
                if (refreshSpecies)
                    RefreshSpecies();
                if (refreshSpecies || refreshSkills)
                    FillSkillLists();
            }
            finally
            {
                _loading = false;
            }
            RefreshLegality();
        }
        Changed?.Invoke();
    }

    void RefreshSpecies()
    {
        var s = Species;
        ElementText.Text = s?.Element ?? "";
        CategoryText.Text = s is null ? "" : $"{s.Category}  ({s.Stars} stars)";
        var evo = s?.Evolution.Split(',') ?? [];
        EvolutionText.Text = evo.Length == 2 ? $"into {evo[0]} at level {evo[1]}" : "no";
        SpriteImage.Source = _session?.Sprite(Current?.Species ?? "") ?? _session?.Icon(Current?.Species ?? "");
        foreach (var key in Monster.StatKeys)
            _stats[key].Base.Text = s is null ? "" : BaseStatText(s, key);
    }

    static string BaseStatText(SpeciesInfo s, string key) => key switch
    {
        "HP" or "MAXHP" => MicromonSave.Core.Plist.PlistExtensions.Int(s.BaseStats, "MAXHP").ToString(),
        "EP" or "MAXEP" => MicromonSave.Core.Plist.PlistExtensions.Int(s.BaseStats, "STAMINA").ToString(),
        _ => MicromonSave.Core.Plist.PlistExtensions.Int(s.BaseStats, key).ToString(),
    };

    void BuildStatsGrid()
    {
        StatsGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        string[] headers = ["Stat", "Base", "Value", "Max"];
        for (int c = 0; c < headers.Length; c++)
            Place(new TextBlock { Text = headers[c], FontWeight = Avalonia.Media.FontWeight.SemiBold }, 0, c);
        int row = 1;
        foreach (var key in Monster.StatKeys)
        {
            StatsGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var name = new TextBlock { Text = key, VerticalAlignment = VerticalAlignment.Center };
            var b = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = Avalonia.Media.Brushes.Gray };
            var v = new NumericUpDown { Minimum = 0, Maximum = 999999, FormatString = "0", Increment = 1, Width = 125, HorizontalAlignment = HorizontalAlignment.Left };
            var max = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            var k = key;
            v.ValueChanged += (_, _) => Edit(m => m.SetStat(k, (double)(v.Value ?? 0)));
            Place(name, row, 0);
            Place(b, row, 1);
            Place(v, row, 2);
            Place(max, row, 3);
            _stats[key] = (b, v, max);
            row++;
        }
    }

    void Place(Control c, int row, int col)
    {
        Grid.SetRow(c, row);
        Grid.SetColumn(c, col);
        StatsGrid.Children.Add(c);
    }

    void FillSkillLists()
    {
        var db = _session?.Db;
        var m = Current;
        if (db is null || m is null)
            return;
        bool wasLoading = _loading;
        _loading = true;
        try
        {
            var s = Species;
            bool only = LearnableOnly.IsChecked == true && s is not null;
            var names = only ? Legality.LearnableSkills(db, s!.Name, m.Level).OrderBy(k => k).ToList() : db.Skills.Keys.OrderBy(k => k).ToList();
            var current = m.Skills;
            for (int i = 0; i < _skillBoxes.Length; i++)
            {
                var have = i < current.Count ? current[i] : None;
                var list = new List<NameItem> { new(None, null) };
                list.AddRange(names.Select(n => new NameItem(n, _session!.Images.Get(db.Skills.GetValueOrDefault(n)?.Icon ?? ""))));
                if (have != None && !names.Contains(have))
                    list.Add(new NameItem(have, null));
                _skillBoxes[i].ItemsSource = list;
                _skillBoxes[i].SelectedItem = list.First(x => x.Name == have);
            }
            var passives = only ? Legality.LearnablePassives(db, s!.Name, m.Level).OrderBy(k => k).ToList() : db.PassiveSkills.Keys.OrderBy(k => k).ToList();
            var plist = new List<NameItem> { new(None, null) };
            plist.AddRange(passives.Select(n => new NameItem(n, _session!.Images.Get(db.PassiveSkills.GetValueOrDefault(n)?.Icon ?? ""))));
            var p = m.PassiveSkill.Length == 0 ? None : m.PassiveSkill;
            if (p != None && !passives.Contains(p))
                plist.Add(new NameItem(p, null));
            PassiveBox.ItemsSource = plist;
            PassiveBox.SelectedItem = plist.First(x => x.Name == p);
            RefreshSkillInfo();
        }
        finally
        {
            _loading = wasLoading;
        }
    }

    void WriteSkills(Monster m)
    {
        m.Skills = _skillBoxes.Select(b => (b.SelectedItem as NameItem)?.Name ?? None).Where(n => n != None).ToList();
        RefreshSkillInfo();
    }

    void RefreshSkillInfo()
    {
        var db = _session?.Db;
        if (db is null || Current is null)
            return;
        var lines = Current.Skills.Select(n => db.Skills.TryGetValue(n, out var k)
            ? $"{n}: {k.Element}, {k.Category}, {k.EP} EP. {k.Description}"
            : $"{n}: unknown skill.").ToList();
        if (Current.PassiveSkill.Length > 0)
            lines.Add(db.PassiveSkills.TryGetValue(Current.PassiveSkill, out var p)
                ? $"{p.Name} (passive): {p.Description}"
                : $"{Current.PassiveSkill}: unknown passive skill.");
        SkillInfo.Text = string.Join("\n", lines);
    }

    void RefreshLegality()
    {
        var m = Current;
        var db = _session?.Db;
        if (m is null)
            return;
        var s = Species;
        if (s is not null)
        {
            var expected = Legality.ExpectedStats(s, Math.Clamp(m.Level, 1, Legality.MaxLevel), Math.Clamp(m.Growth, 0, Legality.MaxGrowth));
            foreach (var key in Monster.StatKeys)
                _stats[key].Max.Text = ((int)expected[key]).ToString();
        }
        if (db is null)
        {
            LegalIcon.Text = "";
            LegalSummary.Text = "Open the game files to check this Micromon.";
            IssueList.Text = "";
            return;
        }
        var issues = Legality.Check(m, db);
        var fields = issues.Select(i => i.Field).ToHashSet();
        foreach (var key in Monster.StatKeys)
            _stats[key].Value.Classes.Set("bad", fields.Contains(key));
        LevelBox.Classes.Set("bad", fields.Contains("LEVEL"));
        GrowthBox.Classes.Set("bad", fields.Contains("GROWTH"));
        ExpBox.Classes.Set("bad", fields.Contains("EXP"));
        NextExpBox.Classes.Set("bad", fields.Contains("NEXTEXP"));
        foreach (var b in _skillBoxes)
            b.Classes.Set("bad", fields.Contains("Skills"));
        PassiveBox.Classes.Set("bad", fields.Contains("PassiveSkill"));
        SpeciesBox.Classes.Set("bad", fields.Contains("Species"));

        if (issues.Count == 0)
        {
            LegalIcon.Text = "✔";
            LegalIcon.Foreground = Avalonia.Media.Brushes.ForestGreen;
            LegalSummary.Text = "Legal: the game accepts it as it is.";
        }
        else if (issues.Any(i => i.Severity == Severity.Correction))
        {
            LegalIcon.Text = "✖";
            LegalIcon.Foreground = Avalonia.Media.Brushes.Firebrick;
            LegalSummary.Text = "The game would correct this Micromon in the party.";
        }
        else
        {
            LegalIcon.Text = "!";
            LegalIcon.Foreground = Avalonia.Media.Brushes.DarkOrange;
            LegalSummary.Text = "Accepted by the game, but not possible in normal play.";
        }
        IssueList.Text = string.Join("\n", issues.Select(i => i.Message));
    }
}
