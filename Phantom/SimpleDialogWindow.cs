using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Phantom;

/// <summary>
/// A lightweight, dependency-free dialog window used for yes/no prompts and
/// error messages. Built entirely in code so it needs no XAML compilation and
/// looks native on macOS.
/// </summary>
internal class SimpleDialogWindow : Window
{
    private readonly TaskCompletionSource<bool> _result = new();

    public SimpleDialogWindow(string title, string message, bool showCancel)
    {
        Title = title;
        Width = 460;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;

        var messageBlock = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13,
            Margin = new Thickness(0, 0, 0, 20)
        };

        var buttonPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 10
        };

        var okButton = new Button
        {
            Content = showCancel ? "Yes" : "OK",
            MinWidth = 90,
            IsDefault = true
        };
        okButton.Click += (_, _) =>
        {
            _result.TrySetResult(true);
            Close();
        };

        if (showCancel)
        {
            var cancelButton = new Button
            {
                Content = "No",
                MinWidth = 90,
                IsCancel = true
            };
            cancelButton.Click += (_, _) =>
            {
                _result.TrySetResult(false);
                Close();
            };
            buttonPanel.Children.Add(cancelButton);
        }

        buttonPanel.Children.Add(okButton);

        var layout = new StackPanel
        {
            Margin = new Thickness(24),
            Children =
            {
                new TextBlock
                {
                    Text = title,
                    FontSize = 16,
                    FontWeight = FontWeight.Bold,
                    Margin = new Thickness(0, 0, 0, 12)
                },
                messageBlock,
                buttonPanel
            }
        };

        Content = layout;

        // Ensure that closing via the window chrome resolves the task.
        Closed += (_, _) => _result.TrySetResult(false);
    }

    /// <summary>
    /// Shows the dialog and awaits the user's response.
    /// Returns true for OK/Yes, false for No/close.
    /// </summary>
    public async Task<bool> ShowDialogAsync()
    {
        // A tray-only app has no main window, so we show this as a standalone
        // top-level window rather than a modal dialog with an owner.
        Show();
        Activate();
        return await _result.Task;
    }
}
