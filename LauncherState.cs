using System.IO;
using System.ComponentModel;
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
    internal string? DetectedVersion { get; private set; }

    [JsonIgnore]
    public string? Version => DetectedVersion ?? ManualVersion;

    public event PropertyChangedEventHandler? PropertyChanged;

    internal void SetDetectedVersion(string? version)
    {
        DetectedVersion = version;
        PropertyChanged?.Invoke(this, new(nameof(Version)));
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

public sealed record LauncherState
{
    public List<LibraryEntry> Ports { get; init; } = [];
    public List<LibraryEntry> Iwads { get; init; } = [];
    public LaunchProfile Profile { get; init; } = new();
    public string Language { get; init; } = "en";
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
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    internal static string Path => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QZDL4", "settings.json");

    public static LauncherState Load()
    {
        if (!File.Exists(Path))
            return new();
        var state = JsonSerializer.Deserialize<LauncherState>(File.ReadAllText(Path), JsonOptions);
        if (state?.Profile?.Session is null || state.Ports is null || state.Iwads is null ||
            state.Profile.Mods is null || state.PickerDirectories is null)
            throw new InvalidDataException(T("IncompleteSettings"));
        return state;
    }

    public static void Save(LauncherState state) => Write(Path, JsonSerializer.Serialize(state, JsonOptions));

    internal static void Write(string path, string content)
    {
        var directory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        var temporary = System.IO.Path.Combine(directory, $".qzdl4-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, content);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
