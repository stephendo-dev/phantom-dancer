using System;

namespace Phantom;

internal static class GamePromptHelper
{
    internal static LaunchGame SelectedGame = LaunchGame.Auto;

    public static LaunchGame? PromptForGame()
    {
        // This will be called from Program.cs and will show a platform-specific dialog
        // For now, return the stored preference or auto-launch
        var defaultGame = Persistence.GetDefaultLaunchGame();
        if (defaultGame != LaunchGame.Prompt)
        {
            SelectedGame = defaultGame;
            return defaultGame;
        }

        // In a real Avalonia implementation, show the GamePromptWindow here
        // For now, default to auto-detection
        return null;
    }

    public static void SaveAndClose(LaunchGame game)
    {
        Persistence.SetDefaultLaunchGame(game);
        SelectedGame = game;
    }
}

