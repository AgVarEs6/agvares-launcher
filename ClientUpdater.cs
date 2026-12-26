using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.IO.Compression;

namespace AGVARES.Launcher;

public static class ClientUpdater
{
    private const string LatestReleaseUrl =
        "https://api.github.com/repos/AgVarEs6/agvares-client/releases/latest";

    private static readonly HttpClient Http = CreateHttpClient();

    public static string ClientDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AGVARES",
            "Client"
        );

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient();
        client.Timeout = TimeSpan.FromMinutes(10);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("AGVARES-Launcher/1.0");
        client.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json")
        );
        return client;
    }

    public static async Task<string> InstallLatestAsync(
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var rootDirectory = Path.GetDirectoryName(ClientDirectory)!;
        Directory.CreateDirectory(rootDirectory);

        var temporaryDirectory = Path.Combine(
            rootDirectory,
            ".download-" + Guid.NewGuid().ToString("N")
        );

        Directory.CreateDirectory(temporaryDirectory);

        try
        {
            progress?.Report(5);

            using var releaseResponse = await Http.GetAsync(
                LatestReleaseUrl,
                cancellationToken
            );

            releaseResponse.EnsureSuccessStatusCode();

            var releaseJson = await releaseResponse.Content.ReadAsStringAsync(
                cancellationToken
            );

            using var document = JsonDocument.Parse(releaseJson);
            var release = document.RootElement;

            var version = release.TryGetProperty("tag_name", out var tagElement)
                ? tagElement.GetString() ?? "unknown"
                : "unknown";

            if (!release.TryGetProperty("assets", out var assetsElement))
                throw new InvalidOperationException(
                    "GitHub не вернул список файлов релиза."
                );

            var assets = assetsElement.EnumerateArray()
                .Select(asset => new
                {
                    Name = asset.GetProperty("name").GetString() ?? "",
                    Url = asset.GetProperty("browser_download_url").GetString() ?? ""
                })
                .ToList();

            var zipAsset = assets.FirstOrDefault(
                asset => asset.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            );

            var checksumAsset = assets.FirstOrDefault(
                asset => asset.Name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase)
            );

            if (zipAsset == null || checksumAsset == null)
                throw new InvalidOperationException(
                    "В последнем релизе не найдены ZIP-архив или файл SHA-256."
                );

            var zipPath = Path.Combine(temporaryDirectory, "client.zip");
            var checksumPath = Path.Combine(temporaryDirectory, "client.sha256");
            var extractedDirectory = Path.Combine(temporaryDirectory, "extracted");

            progress?.Report(10);

            await DownloadFileAsync(
                zipAsset.Url,
                zipPath,
                progress,
                10,
                75,
                cancellationToken
            );

            await DownloadFileAsync(
                checksumAsset.Url,
                checksumPath,
                null,
                0,
                0,
                cancellationToken
            );

            progress?.Report(80);

            var checksumText = await File.ReadAllTextAsync(
                checksumPath,
                cancellationToken
            );

            var checksumParts = checksumText.Split(
                new[] { ' ', '\t', '\r', '\n' },
                StringSplitOptions.RemoveEmptyEntries
            );

            if (checksumParts.Length == 0 || checksumParts[0].Length != 64)
                throw new InvalidOperationException(
                    "Файл контрольной суммы имеет неправильный формат."
                );

            var expectedHash = checksumParts[0];

            await using var zipStream = File.OpenRead(zipPath);
            var actualHash = Convert.ToHexString(
                await SHA256.HashDataAsync(zipStream, cancellationToken)
            );

            if (!string.Equals(
                expectedHash,
                actualHash,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Проверка SHA-256 не пройдена. Архив не будет установлен."
                );
            }

            progress?.Report(88);

            ExtractZipSafely(zipPath, extractedDirectory);

            var manifestPath = Path.Combine(extractedDirectory, "manifest.json");

            if (!File.Exists(manifestPath))
                throw new InvalidOperationException(
                    "В архиве отсутствует manifest.json. Установка отменена."
                );

            progress?.Report(94);

            ReplaceClientDirectory(extractedDirectory);

            progress?.Report(100);

            return version;
        }
        finally
        {
            TryDeleteDirectory(temporaryDirectory);
        }
    }

    private static async Task DownloadFileAsync(
        string url,
        string destination,
        IProgress<int>? progress,
        int progressStart,
        int progressEnd,
        CancellationToken cancellationToken)
    {
        using var response = await Http.GetAsync(
            url,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken
        );

        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength;

        await using var input = await response.Content.ReadAsStreamAsync(
            cancellationToken
        );

        await using var output = new FileStream(
            destination,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            81920,
            true
        );

        var buffer = new byte[81920];
        long downloaded = 0;

        while (true)
        {
            var bytesRead = await input.ReadAsync(
                buffer.AsMemory(0, buffer.Length),
                cancellationToken
            );

            if (bytesRead == 0)
                break;

            await output.WriteAsync(
                buffer.AsMemory(0, bytesRead),
                cancellationToken
            );

            downloaded += bytesRead;

            if (totalBytes.HasValue && totalBytes.Value > 0 && progress != null)
            {
                var ratio = (double)downloaded / totalBytes.Value;
                var value = progressStart +
                    (int)(ratio * (progressEnd - progressStart));

                progress.Report(Math.Clamp(value, progressStart, progressEnd));
            }
        }

        await output.FlushAsync(cancellationToken);
    }

    private static void ExtractZipSafely(string zipPath, string destination)
    {
        Directory.CreateDirectory(destination);

        var root = Path.GetFullPath(destination);
        var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar.ToString())
            ? root
            : root + Path.DirectorySeparatorChar;

        using var archive = ZipFile.OpenRead(zipPath);

        foreach (var entry in archive.Entries)
        {
            var targetPath = Path.GetFullPath(
                Path.Combine(root, entry.FullName)
            );

            if (!targetPath.StartsWith(
                rootPrefix,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Архив содержит недопустимый путь к файлу."
                );
            }

            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(targetPath);
                continue;
            }

            var parentDirectory = Path.GetDirectoryName(targetPath);

            if (parentDirectory != null)
                Directory.CreateDirectory(parentDirectory);

            entry.ExtractToFile(targetPath, true);
        }
    }

    private static void ReplaceClientDirectory(string extractedDirectory)
    {
        var backupDirectory = ClientDirectory +
            ".backup-" + Guid.NewGuid().ToString("N");

        var backupCreated = false;

        try
        {
            if (Directory.Exists(ClientDirectory))
            {
                Directory.Move(ClientDirectory, backupDirectory);
                backupCreated = true;
            }

            Directory.Move(extractedDirectory, ClientDirectory);

            if (backupCreated)
                TryDeleteDirectory(backupDirectory);
        }
        catch
        {
            TryDeleteDirectory(ClientDirectory);

            if (backupCreated &&
                Directory.Exists(backupDirectory) &&
                !Directory.Exists(ClientDirectory))
            {
                Directory.Move(backupDirectory, ClientDirectory);
            }

            throw;
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, true);
        }
        catch
        {
            // Временные файлы можно удалить при следующем запуске.
        }
    }
}
