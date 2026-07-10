using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Phantom.Views;

public partial class GamePromptWindow : Window
{
    public LaunchGame SelectedGame { get; set; } = LaunchGame.Auto;

    public GamePromptWindow()
    {
        InitializeComponent();
    }

    private void OnLoLLaunch(object sender, RoutedEventArgs e) => HandleLaunchChoice(LaunchGame.LoL);
    private void OnLoRLaunch(object sender, RoutedEventArgs e) => HandleLaunchChoice(LaunchGame.LoR);
    private void OnValorantLaunch(object sender, RoutedEventArgs e) => HandleLaunchChoice(LaunchGame.VALORANT);
    private void OnLionLaunch(object sender, RoutedEventArgs e) => HandleLaunchChoice(LaunchGame.Lion);
    private void OnRiotClientLaunch(object sender, RoutedEventArgs e) => HandleLaunchChoice(LaunchGame.RiotClient);

    private void HandleLaunchChoice(LaunchGame game)
    {
        var rememberCheckbox = this.FindControl<CheckBox>("RememberChoice");
        if (rememberCheckbox?.IsChecked == true)
            Persistence.SetDefaultLaunchGame(game);

        SelectedGame = game;
        Close(game);
    }
}
