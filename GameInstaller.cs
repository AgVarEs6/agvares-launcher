using System;
using System.IO;

namespace AGVARES.Launcher
{
    public enum GameInstallState
    {
        NotInstalled,
        Installed,
        InvalidInstallation
    }

    public sealed class GameInstallResult
    {
        public GameInstallState State { get; init; }
        public string GameDirectory { get; init; } = "";
        public string Message { get; init; } = "";
    }

    public static class GameInstaller
    {
        public static string ClientDirectory =>
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AGVARES",
                "Client"
            );

        public static GameInstallResult CheckInstallation(string? gameDirectory)
        {
            if (string.IsNullOrWhiteSpace(gameDirectory))
            {
                return new GameInstallResult
                {
                    State = GameInstallState.NotInstalled,
                    Message = "Путь к GTA San Andreas не выбран."
                };
            }

            if (!Directory.Exists(gameDirectory))
            {
                return new GameInstallResult
                {
                    State = GameInstallState.InvalidInstallation,
                    Message = "Папка игры не найдена."
                };
            }

            string executable = Path.Combine(gameDirectory, "gta_sa.exe");

            if (!File.Exists(executable))
            {
                return new GameInstallResult
                {
                    State = GameInstallState.InvalidInstallation,
                    Message = "В выбранной папке отсутствует gta_sa.exe."
                };
            }

            return new GameInstallResult
            {
                State = GameInstallState.Installed,
                GameDirectory = gameDirectory,
                Message = "GTA San Andreas обнаружена."
            };
        }

        public static void PrepareClientDirectory()
        {
            Directory.CreateDirectory(ClientDirectory);
        }
    }
}