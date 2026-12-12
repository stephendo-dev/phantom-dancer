using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Phantom;

/// <summary>
/// A dialog that asks the user which Riot game they want to launch.
/// Shown on first run (or when the launch preference is set to "prompt").
/// </summary>
internal class GameSelectDialog : Window
{
    private readonly TaskCompletionSource<LaunchGame?> _result = new();
    private bool _remember;

    public GameSelectDialog()
    {
        Title = Branding.AppName;
        Width = 380;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;

        var buttons = new StackPanel { Spacing = 8 };

        buttons.Children.Add(MakeGameButton("League of Legends", LaunchGame.LoL));
        buttons.Children.Add(MakeGameButton("Teamfight Tactics", LaunchGame.TeamfightTactics));
        buttons.Children.Add(MakeGameButton("VALORANT", LaunchGame.VALORANT));
        buttons.Children.Add(MakeGameButton("Legends of Runeterra", LaunchGame.LoR));
        buttons.Children.Add(MakeGameButton("Riot Client only", LaunchGame.RiotClient));

        var rememberCheck = new CheckBox
        {
            Content = "Remember my choice",
            Margin = new Thickness(0, 8, 0, 0)
        };
        rememberCheck.IsCheckedChanged += (_, _) => _remember = rememberCheck.IsChecked ?? false;

        var layout = new StackPanel
        {
            Margin = new Thickness(24),
            Children =
            {
                new TextBlock
                {
                    Text = Branding.AppName,
                    FontSize = 18,
                    FontWeight = FontWeight.Bold,
                    Margin = new Thickness(0, 0, 0, 4)
                },
                new TextBlock
                {
                    Text = "Which game would you like to launch?",
                    FontSize = 13,
                    Foreground = Brushes.Gray,
                    Margin = new Thickness(0, 0, 0, 16)
                },
                buttons,
                rememberCheck
            }
        };

        Content = layout;
        Closed += (_, _) => _result.TrySetResult(null);
    }

    private Button MakeGameButton(string label, LaunchGame game)
    {
        var button = new Button
        {
            Content = label,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Padding = new Thickness(12, 10),
            FontSize = 14
        };
        button.Click += (_, _) =>
        {
            if (_remember)
                Persistence.SetDefaultLaunchGame(game);
            _result.TrySetResult(game);
            Close();
        };
        return button;
    }

    /// <summary>
    /// Shows the dialog and returns the chosen game, or null if the user closed it.
    /// </summary>
    public async Task<LaunchGame?> ShowDialogAsync()
    {
        Show();
        Activate();
        return await _result.Task;
    }
}
