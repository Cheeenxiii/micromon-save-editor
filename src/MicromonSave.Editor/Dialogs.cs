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
            Width = 420,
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

    public static Task Info(Window owner, string title, string text) => Ask(owner, title, text, "OK");
}
