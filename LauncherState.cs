using System.IO;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using static QZDL4.Localization;

namespace QZDL4;

public sealed class LibraryEntry(string name, string path, string? manualVersion = null) : INotifyPropertyChanged
{
    public string Name { get; } = name;
    public string Path { get; } = path;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ManualVersion { get; } = string.IsNullOrWhiteSpace(manualVersion) ? null : manualVersion.Trim();
    internal DetectedRelease? DetectedRelease { get; private set; }
    internal string? DetectedVersion => DetectedRelease?.BaseVersion is { } baseVersion
        ? T("IwadBaseVersion", baseVersion)
        : DetectedRelease?.Version;

    [JsonIgnore]
    public string? Version => DetectedVersion ?? ManualVersion;

    [JsonIgnore]
    public bool HasDetectedEdition => DetectedRelease?.Edition is not null;

    [JsonIgnore]
    public string? ReleaseLabel
    {
        get
        {
            var edition = DetectedRelease?.Edition switch
            {
                "Heretic" => "Heretic Registered",
                "Hexen" => "Hexen: Beyond Heretic",
                "Hexen: Deathkings" => "Hexen: Deathkings of the Dark Citadel",
                var catalogEdition => catalogEdition,
            };
            return edition is null ? Version : Version is { } version ? $"{edition} {version}" : edition;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    internal void SetDetectedRelease(DetectedRelease? release)
    {
        DetectedRelease = release;
        PropertyChanged?.Invoke(this, new(nameof(HasDetectedEdition)));
        RefreshVersionLabel();
    }

    internal void RefreshVersionLabel()
    {
        PropertyChanged?.Invoke(this, new(nameof(Version)));
        PropertyChanged?.Invoke(this, new(nameof(ReleaseLabel)));
    }
}

public sealed record ModEntry(string Path, bool Enabled = true)
{
    public string Name
    {
        get
        {
            var name = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(Path));
            return name.Length == 0 ? Path : name;
        }
    }
}

public enum GameMode { Single, Coop, Deathmatch, AltDeathmatch }

public sealed record SessionSettings
{
    public GameMode Mode { get; init; }
    public string Players { get; init; } = "2";
    public bool Join { get; init; }
    public string Host { get; init; } = "";
    public string Port { get; init; } = "";
    public string FragLimit { get; init; } = "";
    public string TimeLimit { get; init; } = "";
    public string DmFlags { get; init; } = "";
    public string DmFlags2 { get; init; } = "";
    public string SaveGame { get; init; } = "";
    public int NetMode { get; init; } = -1;
    public bool ExtraTic { get; init; }
    public string Dup { get; init; } = "";
}

public sealed record LaunchProfile
{
    public string PortName { get; init; } = "";
    public string IwadName { get; init; } = "";
    public string Map { get; init; } = "";
    public int Skill { get; init; }
    public string Arguments { get; init; } = "";
    public List<ModEntry> Mods { get; init; } = [];
    public SessionSettings Session { get; init; } = new();
}

public sealed record LaunchTab(string Name, LaunchProfile Profile);

public sealed record LauncherState
{
    public List<LibraryEntry> Ports { get; init; } = [];
    public List<LibraryEntry> Iwads { get; init; } = [];
    public LaunchProfile Profile { get; init; } = new();
    public List<LaunchTab>? Tabs { get; init; }
    public int ActiveTab { get; init; }
    public List<string> RecentMods { get; init; } = [];
    public string Language { get; init; } = "en";
    public string Theme { get; init; } = LauncherThemes.DefaultId;
    public string? SkippedUpdateVersion { get; init; }
    public string AlwaysArguments { get; init; } = "";
    public bool CloseOnLaunch { get; init; }
    public bool ShowPaths { get; init; }
    public bool RememberMods { get; init; } = true;
    public bool TransparentLaunch { get; init; }
    public double Width { get; init; }
    public double Height { get; init; }
    public double? Left { get; init; }
    public double? Top { get; init; }
    public Dictionary<string, string> PickerDirectories { get; init; } = new();
}

internal static class StateStore
{
    internal const int RecentModLimit = 10;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    internal static string Path => System.IO.Path.Combine(AppContext.BaseDirectory, "settings.json");

    public static LauncherState Load() => Load(Path, System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QZDL4", "settings.json"));

    internal static LauncherState Load(string path, string legacyPath)
    {
        if (File.Exists(path))
            return ReadSettings(path);
        if (!File.Exists(legacyPath))
            return new();

        var contents = File.ReadAllBytes(legacyPath);
        using var reader = new StreamReader(new MemoryStream(contents));
        var state = Parse(reader.ReadToEnd());
        try
        {
            WriteAtomically(path, contents, overwrite: false);
            return state;
        }
        catch (IOException) when (File.Exists(path))
        {
            // Another launcher instance initialized the portable settings first.
            return ReadSettings(path);
        }
    }

    private static LauncherState ReadSettings(string path)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete));
        return Parse(reader.ReadToEnd());
    }

    private static LauncherState Parse(string contents)
    {
        var state = JsonSerializer.Deserialize<LauncherState>(contents, JsonOptions);
        if (state?.Profile?.Session is null || state.Ports is null || state.Iwads is null ||
            state.Profile.Mods is null || state.PickerDirectories is null || state.RecentMods is null ||
            state.Tabs?.Any(tab => tab is null || string.IsNullOrWhiteSpace(tab.Name) ||
                tab.Profile?.Session is null || tab.Profile.Mods is null) == true)
            throw new InvalidDataException(T("IncompleteSettings"));
        return state;
    }

    public static void Save(LauncherState state, bool resetRecentMods = false) => WithWriteLock(() =>
    {
        if (!resetRecentMods && File.Exists(Path))
        {
            try { state = state with { RecentMods = ReadSettings(Path).RecentMods }; }
            catch (Exception error) when (error is JsonException or InvalidDataException)
            {
                // An explicit settings import can replace a damaged file.
            }
        }
        SaveCore(state);
    });

    internal static void RecordRecentMods(string[] launched)
    {
        if (launched.Length > 0)
            ChangeRecentMods(recent => launched.Concat(recent)
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .DistinctBy(System.IO.Path.TrimEndingDirectorySeparator, StringComparer.OrdinalIgnoreCase)
                .Take(RecentModLimit).ToList());
    }

    internal static void ClearRecentMods() => ChangeRecentMods(_ => []);

    private static void ChangeRecentMods(Func<List<string>, List<string>> change) => WithWriteLock(() =>
    {
        var state = Load();
        SaveCore(state with { RecentMods = change(state.RecentMods) });
    });

    private static void SaveCore(LauncherState state) => Write(Path, JsonSerializer.Serialize(state, JsonOptions));

    private static void WithWriteLock(Action write)
    {
        var identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.ToUpperInvariant())));
        using var mutex = new Mutex(false, $@"Local\MicroDoomLauncher667.Settings.{identity}");
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(3)))
                throw new IOException(T("SettingsBusy"));
        }
        catch (AbandonedMutexException) { }
        try { write(); }
        finally { mutex.ReleaseMutex(); }
    }

    internal static void Write(string path, string content) =>
        WriteAtomically(path, Encoding.UTF8.GetBytes(content), overwrite: true);

    private static void WriteAtomically(string path, ReadOnlySpan<byte> content, bool overwrite)
    {
        var directory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        var temporary = System.IO.Path.Combine(directory, $".qzdl4-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(temporary, content);
            File.Move(temporary, path, overwrite);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
