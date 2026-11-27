using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using static QZDL4.Localization;

namespace QZDL4;

internal sealed class LegacyConfig
{
    private readonly Dictionary<string, Dictionary<string, string>> sections =
        new(StringComparer.OrdinalIgnoreCase);

    public static LegacyConfig Read(string path)
    {
        var config = new LegacyConfig();
        using var reader = new StreamReader(path, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true);
        Dictionary<string, string>? current = null;
        while (reader.ReadLine() is { } raw)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] is ';' or '#')
                continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                var name = line[1..^1].Trim();
                if (!config.sections.TryGetValue(name, out current))
                    config.sections[name] = current = new(StringComparer.OrdinalIgnoreCase);
                continue;
            }
            var separator = line.IndexOf('=');
            if (separator > 0 && current is not null)
                current[line[..separator].Trim()] = line[(separator + 1)..].Trim();
        }

        if (!config.sections.Keys.Any(name => name.StartsWith("zdl.", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException(T("NoZdlConfig"));
        return config;
    }

    public LaunchProfile ReadProfile(string directory)
    {
        var save = Section("zdl.save");
        var players = Number(save, "players", 0);
        var mode = (GameMode)Math.Clamp(Number(save, "gametype", 0), 0, 3);
        var savedGame = Get(save, "savegame");
        var mods = new List<(int Index, ModEntry Entry)>();
        foreach (var pair in save)
        {
            var match = Regex.Match(pair.Key, @"^file([0-9]+)(d?)$", RegexOptions.IgnoreCase);
            if (match.Success && int.TryParse(match.Groups[1].Value, out var index) && pair.Value.Length > 0)
                mods.Add((index, new(ResolvePath(pair.Value, directory), match.Groups[2].Length == 0)));
        }

        return new()
        {
            PortName = Get(save, "port"),
            IwadName = Get(save, "iwad"),
            Map = Get(save, "warp"),
            Skill = Math.Clamp(Number(save, "skill", 0), 0, 5),
            Arguments = Get(save, "extra"),
            Mods = mods.OrderBy(item => item.Index).Select(item => item.Entry).ToList(),
            Session = new()
            {
                Mode = mode,
                Players = players > 0 ? players.ToString(CultureInfo.InvariantCulture) : "2",
                Join = mode != GameMode.Single && players == 0,
                Host = Get(save, "host"), Port = Get(save, "mp_port"),
                FragLimit = Get(save, "fraglimit"), TimeLimit = Get(save, "timelimit"),
                DmFlags = Get(save, "dmflags"), DmFlags2 = Get(save, "dmflags2"),
                SaveGame = savedGame == "(None)" ? "" : Environment.ExpandEnvironmentVariables(savedGame),
                NetMode = Math.Clamp(Number(save, "netmode", -1), -1, 1),
                ExtraTic = Get(save, "extratic") == "1",
                Dup = Number(save, "dup", 0) > 0 ? Get(save, "dup") : ""
            }
        };
    }

    public LauncherState ReadSettings(string directory)
    {
        var general = Section("zdl.general");
        var size = Coordinates(general, "windowsize");
        var position = Coordinates(general, "windowpos");
        return new()
        {
            Profile = ReadProfile(directory),
            Ports = ReadLibrary("zdl.ports", 'p', directory),
            Iwads = ReadLibrary("zdl.iwads", 'i', directory),
            AlwaysArguments = Get(general, "alwaysadd"),
            CloseOnLaunch = Get(general, "autoclose") == "1",
            ShowPaths = Get(general, "showpaths") == "1",
            RememberMods = Get(general, "rememberFilelist") != "0",
            TransparentLaunch = Get(general, "zdllaunch") == "1",
            Width = size?.X ?? 0, Height = size?.Y ?? 0, Left = position?.X, Top = position?.Y
        };
    }

    public static void WriteProfile(string path, LaunchProfile profile) => Write(path, profile, null);

    public static void WriteSettings(string path, LauncherState state) => Write(path, state.Profile, state);

    private static void Write(string path, LaunchProfile profile, LauncherState? state)
    {
        var content = new StringBuilder();
        void Value(string key, string? value)
        {
            if (!string.IsNullOrEmpty(value))
                content.Append(key).Append('=').AppendLine(value.Replace('\r', ' ').Replace('\n', ' '));
        }
        void Flag(string key, bool value) => Value(key, value ? "1" : "0");
        void WriteLibrary(string name, char prefix, List<LibraryEntry> entries)
        {
            content.AppendLine().Append('[').Append(name).AppendLine("]");
            for (var index = 0; index < entries.Count; index++)
            {
                Value($"{prefix}{index}n", entries[index].Name);
                Value($"{prefix}{index}f", entries[index].Path);
                Value($"{prefix}{index}v", entries[index].ManualVersion);
            }
        }

        var session = profile.Session;
        content.AppendLine("[zdl.save]");
        Value("port", profile.PortName);
        Value("iwad", profile.IwadName);
        Value("warp", profile.Map);
        if (profile.Skill > 0)
            Value("skill", profile.Skill.ToString(CultureInfo.InvariantCulture));
        Value("extra", profile.Arguments);
        for (var index = 0; index < profile.Mods.Count; index++)
        {
            var mod = profile.Mods[index];
            Value(mod.Enabled ? $"file{index}" : $"file{index}d", mod.Path);
        }

        Value("gametype", ((int)session.Mode).ToString(CultureInfo.InvariantCulture));
        Value("players", session.Join ? "0" : session.Players);
        Value("host", session.Host);
        Value("mp_port", session.Port);
        Value("fraglimit", session.FragLimit);
        Value("timelimit", session.TimeLimit);
        Value("dmflags", session.DmFlags);
        Value("dmflags2", session.DmFlags2);
        Value("savegame", session.SaveGame);
        Flag("extratic", session.ExtraTic);
        Value("netmode", session.NetMode.ToString(CultureInfo.InvariantCulture));
        Value("dup", session.Dup);
        Value("dlgmode", session.Mode == GameMode.Single ? "closed" : "open");

        if (state is not null)
        {
            content.AppendLine().AppendLine("[zdl.general]");
            Value("engine", "ZDL");
            Value("alwaysadd", state.AlwaysArguments);
            Flag("autoclose", state.CloseOnLaunch);
            Flag("showpaths", state.ShowPaths);
            Flag("rememberFilelist", state.RememberMods);
            Flag("zdllaunch", state.TransparentLaunch);
            if (state.Width > 0 && state.Height > 0)
                Value("windowsize", FormattableString.Invariant($"{state.Width:0},{state.Height:0}"));
            if (state.Left is { } left && state.Top is { } top)
                Value("windowpos", FormattableString.Invariant($"{left:0},{top:0}"));
            WriteLibrary("zdl.ports", 'p', state.Ports);
            WriteLibrary("zdl.iwads", 'i', state.Iwads);
        }
        StateStore.Write(path, content.ToString());
    }

    private List<LibraryEntry> ReadLibrary(string section, char prefix, string directory)
    {
        var values = Section(section);
        var entries = new List<(int Index, LibraryEntry Entry)>();
        foreach (var pair in values)
        {
            if (pair.Key.Length < 3 || char.ToLowerInvariant(pair.Key[0]) != prefix ||
                char.ToLowerInvariant(pair.Key[^1]) != 'f' || pair.Value.Length == 0 ||
                !int.TryParse(pair.Key.AsSpan(1, pair.Key.Length - 2), out var index))
                continue;
            var path = ResolvePath(pair.Value, directory);
            var name = Get(values, $"{prefix}{index}n");
            var version = Get(values, $"{prefix}{index}v");
            entries.Add((index, new(name.Length == 0 ? Path.GetFileNameWithoutExtension(path) : name, path, version)));
        }
        return entries.OrderBy(item => item.Index).Select(item => item.Entry).ToList();
    }

    private Dictionary<string, string> Section(string name) =>
        sections.TryGetValue(name, out var section) ? section : new(StringComparer.OrdinalIgnoreCase);

    private static string Get(Dictionary<string, string> source, string key) => source.GetValueOrDefault(key, "");

    private static int Number(Dictionary<string, string> source, string key, int fallback) =>
        int.TryParse(Get(source, key), CultureInfo.InvariantCulture, out var value) ? value : fallback;

    private static (int X, int Y)? Coordinates(Dictionary<string, string> source, string key)
    {
        var dimensions = Get(source, key).Split(',');
        return dimensions.Length == 2 &&
            int.TryParse(dimensions[0], CultureInfo.InvariantCulture, out var x) &&
            int.TryParse(dimensions[1], CultureInfo.InvariantCulture, out var y) ? (x, y) : null;
    }

    private static string ResolvePath(string path, string directory)
    {
        var expanded = Environment.ExpandEnvironmentVariables(path);
        return Path.GetFullPath(expanded, directory);
    }
}
