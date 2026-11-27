using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;

namespace QZDL4;

internal static class LauncherUpdates
{
    private const string Repository = "Realm667/MicroDoomLauncher667";
    private const string PackageName = "MicroDoomLauncher667-win-x64.zip";
    private const string LauncherFileName = App.ExecutableName + ".exe";
    private const string ReleaseCopyFileName = App.DisplayName + ".exe";
    private const string TemporaryPrefix = ".microdoom-update-";
    private const int MaximumPackageSize = 32 * 1024 * 1024;
    internal static Version CurrentVersion { get; } = typeof(App).Assembly.GetName().Version!;
    private static readonly HttpClient Http = CreateClient();

    internal sealed record AvailableUpdate(Version Version, Uri Download, string Hash, long Size);

    private sealed record Release(
        [property: JsonPropertyName("tag_name")] string? Tag,
        bool Draft, bool Prerelease, Asset[]? Assets);

    private sealed record Asset(string? Name, string? State, string? Digest, long Size,
        [property: JsonPropertyName("browser_download_url")] string? Download);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(40), MaxResponseContentBufferSize = MaximumPackageSize };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"{App.ExecutableName}/{CurrentVersion}");
        return client;
    }

    internal static async Task<AvailableUpdate?> CheckAsync(string? skippedVersion, CancellationToken cancellationToken)
    {
        using var response = await Http.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest", cancellationToken);
        response.EnsureSuccessStatusCode();
        return ParseRelease(await response.Content.ReadAsStringAsync(cancellationToken), skippedVersion);
    }

    internal static AvailableUpdate? ParseRelease(string json, string? skippedVersion)
    {
        var release = JsonSerializer.Deserialize<Release>(json, JsonSerializerOptions.Web);
        if (release is not { Draft: false, Prerelease: false, Tag: { } tag, Assets: { } assets } ||
            !tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version) ||
            Normalize(version) <= Normalize(CurrentVersion) || tag[1..] == skippedVersion)
            return null;

        var expectedUrl = $"https://github.com/{Repository}/releases/download/{tag}/{PackageName}";
        var asset = Array.Find(assets, item => item is { Name: PackageName, State: "uploaded" } && item.Download == expectedUrl);
        if (asset is not { Size: > 0 and <= MaximumPackageSize, Digest: { } digest } ||
            !digest.StartsWith("sha256:", StringComparison.Ordinal) || !IsHash(digest[7..]))
            return null;
        return new(version, new(expectedUrl), digest[7..], asset.Size);
    }

    internal static async Task DownloadAndScheduleAsync(AvailableUpdate update, string language, Action saveSettings, CancellationToken cancellationToken)
    {
        var currentPath = Environment.ProcessPath;
        var installedFileName = Path.GetFileName(currentPath);
        if (currentPath is null || !IsLauncherFileName(installedFileName) ||
            !string.Equals(currentPath, Path.Combine(AppContext.BaseDirectory, installedFileName!), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(Localization.T("UpdateExpectedExe", LauncherFileName));

        var package = await Http.GetByteArrayAsync(update.Download, cancellationToken);
        if (package.LongLength != update.Size || !MatchesHash(package, update.Hash))
            throw new InvalidDataException(Localization.T("UpdateInvalidPackage"));

        var id = Guid.NewGuid();
        var staged = TemporaryPath(id, ".bin");
        var helper = TemporaryPath(id, ".exe");
        try
        {
            string executableHash;
            using (var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read))
            {
                var entries = archive.Entries.Where(item => item.FullName == LauncherFileName).ToArray();
                if (entries is not [{ Length: > 0 and <= MaximumPackageSize } entry])
                    throw new InvalidDataException(Localization.T("UpdateInvalidPackage"));
                using var executable = new MemoryStream((int)entry.Length);
                await using var source = entry.Open();
                await source.CopyToAsync(executable, cancellationToken);
                var bytes = executable.ToArray();
                if (bytes.LongLength != entry.Length)
                    throw new InvalidDataException(Localization.T("UpdateInvalidPackage"));
                await File.WriteAllBytesAsync(staged, bytes, cancellationToken);
                executableHash = Convert.ToHexString(SHA256.HashData(bytes));
            }
            if (ReadLauncherVersion(staged) != Normalize(update.Version))
                throw new InvalidDataException(Localization.T("UpdateInvalidPackage"));

            cancellationToken.ThrowIfCancellationRequested();
            saveSettings();
            File.Copy(currentPath, helper);
            using var process = Start(helper, "--apply-update", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                executableHash, language, installedFileName!);
        }
        catch
        {
            DeleteTemporary(staged);
            DeleteTemporary(helper);
            throw;
        }
    }

    internal static bool IsInstaller(string[] args, out Guid id)
    {
        id = default;
        var name = Path.GetFileNameWithoutExtension(Environment.ProcessPath);
        return args is ["--apply-update", _, _, _, var installedFileName] && IsLauncherFileName(installedFileName) && name is not null &&
            name.StartsWith(TemporaryPrefix, StringComparison.Ordinal) && Guid.TryParseExact(name[TemporaryPrefix.Length..], "N", out id);
    }

    internal static async Task InstallAsync(Guid id, string[] arguments)
    {
        Localization.Use(arguments[3]);
        var staged = TemporaryPath(id, ".bin");
        var backup = TemporaryPath(id, ".bak");
        var installedPath = Path.Combine(AppContext.BaseDirectory, arguments[4]);
        var installed = false;
        try
        {
            if (!int.TryParse(arguments[1], out var parentId) || parentId <= 0 || parentId == Environment.ProcessId ||
                !IsHash(arguments[2]) || !MatchesHash(await File.ReadAllBytesAsync(staged), arguments[2]) ||
                ReadLauncherVersion(staged) <= ReadLauncherVersion(installedPath))
                throw new InvalidDataException(Localization.T("UpdateInvalidPackage"));

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            using var parent = FindProcess(parentId);
            if (parent is not null)
                await parent.WaitForExitAsync(timeout.Token);

            File.Replace(staged, installedPath, backup);
            installed = true;
            using var restarted = Start(installedPath, "--update-finished", id.ToString("N"));
        }
        catch (Exception error) when (IsUpdateError(error) || error is OperationCanceledException)
        {
            if (installed)
            {
                try { File.Move(backup, installedPath, overwrite: true); }
                catch (Exception rollback) when (IsUpdateError(rollback))
                {
                    MessageBox.Show(Localization.T("UpdateError", rollback.Message), App.DisplayName, MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }
            MessageBox.Show(Localization.T("UpdateError", error.Message), App.DisplayName, MessageBoxButton.OK, MessageBoxImage.Error);
            try { using var restarted = Start(installedPath, "--update-finished", id.ToString("N"), "--skip-check-once"); }
            catch (Exception restart) when (IsUpdateError(restart))
            {
                MessageBox.Show(Localization.T("UpdateError", restart.Message), App.DisplayName, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        finally { DeleteTemporary(staged); }
    }

    internal static async Task CleanUpAsync(Guid id)
    {
        var helper = TemporaryPath(id, ".exe");
        for (var attempt = 0; attempt < 20; attempt++)
        {
            if (DeleteTemporary(helper))
            {
                DeleteTemporary(TemporaryPath(id, ".bak"));
                return;
            }
            await Task.Delay(250);
        }
    }

    internal static bool IsUpdateError(Exception error) => error is IOException or InvalidDataException or UnauthorizedAccessException or
        SecurityException or HttpRequestException or JsonException or InvalidOperationException or System.ComponentModel.Win32Exception;

    private static Version ReadLauncherVersion(string path)
    {
        var info = FileVersionInfo.GetVersionInfo(path);
        if (info.ProductName != App.DisplayName)
            throw new InvalidDataException(Localization.T("UpdateInvalidPackage"));
        return new(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
    }

    private static Version Normalize(Version version) => new(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
    private static bool IsLauncherFileName(string? name) =>
        string.Equals(name, LauncherFileName, StringComparison.OrdinalIgnoreCase) || string.Equals(name, ReleaseCopyFileName, StringComparison.OrdinalIgnoreCase);
    private static string TemporaryPath(Guid id, string extension) => Path.Combine(AppContext.BaseDirectory, TemporaryPrefix + id.ToString("N") + extension);
    private static bool IsHash(string hash) => hash.Length == 64 && hash.All(Uri.IsHexDigit);
    private static bool MatchesHash(byte[] bytes, string expected) => Convert.ToHexString(SHA256.HashData(bytes)).Equals(expected, StringComparison.OrdinalIgnoreCase);

    private static Process? FindProcess(int id)
    {
        try { return Process.GetProcessById(id); }
        catch (ArgumentException) { return null; }
    }

    private static Process Start(string executable, params string[] arguments)
    {
        var start = new ProcessStartInfo(executable) { WorkingDirectory = AppContext.BaseDirectory, UseShellExecute = false };
        foreach (var arg in arguments)
            start.ArgumentList.Add(arg);
        return Process.Start(start) ?? throw new InvalidOperationException(executable);
    }

    private static bool DeleteTemporary(string path)
    {
        try { File.Delete(path); return true; }
        catch (Exception error) when (IsUpdateError(error)) { return false; }
    }
}
