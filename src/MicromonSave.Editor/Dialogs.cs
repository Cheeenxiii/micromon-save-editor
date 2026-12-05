using Avalonia.Controls;
using Avalonia.Layout;

namespace MicromonSave.Editor;

/// <summary>Small modal message boxes.</summary>
public static class Dialogs
{
    public static async Task<string?> Ask(Window owner, string title, string text, params string[] buttons)
    {
        string? result = null;
        var win = new Window
        {
            Title = title,
            Width = buttons.Length > 2 ? 560 : 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#F3F3F3")),
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var b in buttons)
        {
            var button = new Button { Content = b, MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
            button.Click += (_, _) =>
            {
                result = b;
                win.Close();
            };
            row.Children.Add(button);
        }
        win.Content = new StackPanel
        {
            Margin = new Avalonia.Thickness(14),
            Spacing = 14,
            Children = { new TextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap }, row },
        };
        await win.ShowDialog(owner);
        return result;
    }

    /// <summary>Lets the user pick one of several items; null when cancelled.</summary>
    public static async Task<string?> Choose(Window owner, string title, string text, IReadOnlyList<string> items)
    {
        string? result = null;
        var win = new Window
        {
            Title = title,
            Width = 460,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#F3F3F3")),
        };
        var list = new ListBox { ItemsSource = items, SelectedIndex = 0, MaxHeight = 240 };
        var ok = new Button { Content = "OK", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        var cancel = new Button { Content = "Cancel", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Click += (_, _) =>
        {
            result = list.SelectedItem as string;
            win.Close();
        };
        list.DoubleTapped += (_, _) =>
        {
            result = list.SelectedItem as string;
            win.Close();
        };
        cancel.Click += (_, _) => win.Close();
        win.Content = new StackPanel
        {
            Margin = new Avalonia.Thickness(14),
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                list,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } },
            },
        };
        await win.ShowDialog(owner);
        return result;
    }

    public static Task Info(Window owner, string title, string text) => Ask(owner, title, text, "OK");
}
