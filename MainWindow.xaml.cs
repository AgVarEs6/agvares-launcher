using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

namespace AGVARES.Launcher;

public partial class MainWindow : Window
{
    private string? _gameExecutablePath;

    private static readonly string SettingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AGVARES",
        "Launcher"
    );

    private static readonly string SettingsPath =
        Path.Combine(SettingsDirectory, "settings.json");

    public MainWindow()
    {
        InitializeComponent();
        LoadSavedGamePath();
        UpdateClientStatus();
    }

    private void BrowseGame_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите GTA San Andreas",
            Filter = "GTA San Andreas (gta_sa.exe)|gta_sa.exe",
            FileName = "gta_sa.exe",
            CheckFileExists = true
        };

        if (!string.IsNullOrWhiteSpace(_gameExecutablePath) &&
            File.Exists(_gameExecutablePath))
        {
            dialog.InitialDirectory = Path.GetDirectoryName(
                _gameExecutablePath
            );
        }

        if (dialog.ShowDialog(this) != true)
            return;

        if (!string.Equals(
            Path.GetFileName(dialog.FileName),
            "gta_sa.exe",
            StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(
                this,
                "Нужно выбрать файл gta_sa.exe.",
                "AGVARES",
                MessageBoxButton.OK,
                MessageBoxImage.Warning
            );
            return;
        }

        _gameExecutablePath = dialog.FileName;
        GamePathText.Text = _gameExecutablePath;

        SaveGamePath();
    }

    private async void InstallGame_Click(object sender, RoutedEventArgs e)
    {
        if (!InstallButton.IsEnabled)
            return;

        InstallButton.IsEnabled = false;
        var originalContent = InstallButton.Content;

        InstallButton.Content = "ЗАГРУЗКА...";
        InstallProgress.Value = 0;
        ClientStatusText.Text = "Подготовка загрузки клиента...";

        var progress = new Progress<int>(value =>
        {
            InstallProgress.Value = value;

            if (value < 80)
                ClientStatusText.Text = "Загрузка файлов клиента: " + value + "%";
            else if (value < 90)
                ClientStatusText.Text = "Проверка файлов...";
            else if (value < 100)
                ClientStatusText.Text = "Установка клиента...";
            else
                ClientStatusText.Text = "Завершение установки...";
        });

        try
        {
            var version = await ClientUpdater.InstallLatestAsync(progress);

            ClientStatusText.Text = "Клиент установлен: " + version;

            MessageBox.Show(
                this,
                "Клиент AGVARES успешно установлен.\nВерсия: " + version,
                "AGVARES Launcher",
                MessageBoxButton.OK,
                MessageBoxImage.Information
            );
        }
        catch (Exception ex)
        {
            ClientStatusText.Text = "Ошибка установки";

            MessageBox.Show(
                this,
                "Не удалось установить клиент AGVARES.\n\n" + ex.Message,
                "Ошибка",
                MessageBoxButton.OK,
                MessageBoxImage.Error
            );
        }
        finally
        {
            InstallButton.IsEnabled = true;
            InstallButton.Content = originalContent;
        }
    }

    private void LoadSavedGamePath()
    {
        try
        {
            if (!File.Exists(SettingsPath))
                return;

            var json = File.ReadAllText(SettingsPath);
            var settings = JsonSerializer.Deserialize<LauncherSettings>(json);

            if (settings == null ||
                string.IsNullOrWhiteSpace(settings.GameExecutablePath))
            {
                return;
            }

            _gameExecutablePath = settings.GameExecutablePath;

            GamePathText.Text = File.Exists(_gameExecutablePath)
                ? _gameExecutablePath
                : "Сохранённый путь к игре недоступен";
        }
        catch
        {
            GamePathText.Text = "Игра пока не выбрана";
        }
    }

    private void SaveGamePath()
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);

            var settings = new LauncherSettings
            {
                GameExecutablePath = _gameExecutablePath
            };

            var json = JsonSerializer.Serialize(
                settings,
                new JsonSerializerOptions { WriteIndented = true }
            );

            File.WriteAllText(SettingsPath, json);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                "Не удалось сохранить путь к игре.\n" + ex.Message,
                "AGVARES",
                MessageBoxButton.OK,
                MessageBoxImage.Warning
            );
        }
    }

    private void UpdateClientStatus()
    {
        var manifestPath = Path.Combine(
            ClientUpdater.ClientDirectory,
            "manifest.json"
        );

        if (!File.Exists(manifestPath))
        {
            ClientStatusText.Text = "Клиент ещё не установлен";
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(
                File.ReadAllText(manifestPath)
            );

            var version = document.RootElement.TryGetProperty(
                "version",
                out var versionElement
            )
                ? versionElement.GetString()
                : null;

            ClientStatusText.Text = string.IsNullOrWhiteSpace(version)
                ? "Клиент установлен"
                : "Клиент установлен: " + version;
        }
        catch
        {
            ClientStatusText.Text = "Клиент найден, требуется проверка";
        }
    }

    private sealed class LauncherSettings
    {
        public string? GameExecutablePath { get; set; }
    }
}
