using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using static QZDL4.Localization;

namespace QZDL4;

internal sealed record LaunchCommand(string Executable, string WorkingDirectory, IReadOnlyList<string> Arguments)
{
    public static LaunchCommand Build(LibraryEntry port, LibraryEntry? iwad, LaunchProfile profile,
        string alwaysArguments, bool? numberedIwad)
    {
        var arguments = new List<string>();
        if (iwad is not null)
            arguments.AddRange(["-iwad", iwad.Path]);
        if (profile.Skill > 0)
            arguments.AddRange(["-skill", profile.Skill.ToString(CultureInfo.InvariantCulture)]);

        var map = profile.Map.Trim();
        if (map.Length > 0)
        {
            var numbered = Regex.Match(map, @"^MAP([0-9]{2})$", RegexOptions.IgnoreCase);
            var episode = Regex.Match(map, @"^E([0-9])M([1-9])$", RegexOptions.IgnoreCase);
            if (numberedIwad is true && numbered.Success)
                arguments.AddRange(["-warp", numbered.Groups[1].Value]);
            else if (numberedIwad is false && episode.Success)
                arguments.AddRange(["-warp", episode.Groups[1].Value, episode.Groups[2].Value]);
            else
                arguments.AddRange(["+map", map]);
        }

        var mods = profile.Mods.Where(mod => mod.Enabled).ToList();
        var resources = mods.Where(mod => FileSwitch(mod.Path) == "-file").Select(mod => mod.Path).ToList();
        if (resources.Count > 0)
        {
            arguments.Add("-file");
            arguments.AddRange(resources);
        }
        foreach (var mod in mods)
        {
            var option = FileSwitch(mod.Path);
            if (option != "-file")
                arguments.AddRange([option, mod.Path]);
        }

        AddSession(arguments, profile.Session);
        arguments.AddRange(ParseArguments(alwaysArguments));
        arguments.AddRange(ParseArguments(profile.Arguments));
        var executable = Path.GetFullPath(port.Path);
        return new(executable, Path.GetDirectoryName(executable)!, arguments);
    }

    private static string FileSwitch(string path) => Directory.Exists(path) ? "-file" :
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".deh" => "-deh",
            ".bex" => "-bex",
            ".cfg" => "+exec",
            _ => "-file"
        };

    private static void AddSession(List<string> args, SessionSettings session)
    {
        if (session.Mode == GameMode.Single)
            return;

        string Number(string label, string raw, int minimum, int maximum)
        {
            if (!int.TryParse(raw, CultureInfo.InvariantCulture, out var value) || value < minimum || value > maximum)
                throw new InvalidDataException(T("InvalidRange", label, minimum, maximum));
            return value.ToString(CultureInfo.InvariantCulture);
        }
        void OptionalNumber(string parameter, string label, string raw, int minimum, int maximum, bool cvar = false)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return;
            if (cvar)
                args.Add("+set");
            args.AddRange([parameter, Number(label, raw, minimum, maximum)]);
        }

        var port = string.IsNullOrWhiteSpace(session.Port) ? "" : Number("Netzwerkport", session.Port, 1, 65535);
        if (session.Join)
        {
            var address = session.Host.Trim();
            if (address.Length == 0 || address[0] is '-' or '+' || address.Any(char.IsWhiteSpace))
                throw new InvalidDataException(T("InvalidHost"));
            if (port.Length > 0)
            {
                if (address.StartsWith('[') || address.Count(character => character == ':') <= 1)
                    address = Regex.Replace(address, @":[0-9]+$", "");
                else
                    address = $"[{address}]";
                address += ":" + port;
            }
            args.AddRange(["-join", address]);
        }
        else
        {
            if (session.Mode == GameMode.Deathmatch)
                args.Add("-deathmatch");
            else if (session.Mode == GameMode.AltDeathmatch)
                args.Add("-altdeath");
            args.AddRange(["-host", Number(T("PlayerCount"), session.Players, 1, 255)]);
            if (port.Length > 0)
                args.AddRange(["-port", port]);
            OptionalNumber("fraglimit", T("FragLimit"), session.FragLimit, 0, int.MaxValue, cvar: true);
            OptionalNumber("timelimit", T("TimeLimit"), session.TimeLimit, 0, int.MaxValue, cvar: true);
            OptionalNumber("dmflags", "DMFlags", session.DmFlags, int.MinValue, int.MaxValue, cvar: true);
            OptionalNumber("dmflags2", "DMFlags2", session.DmFlags2, int.MinValue, int.MaxValue, cvar: true);
        }
        if (session.NetMode is 0 or 1)
            args.AddRange(["-netmode", session.NetMode.ToString(CultureInfo.InvariantCulture)]);
        if (session.ExtraTic)
            args.Add("-extratic");
        OptionalNumber("-dup", T("TicDup"), session.Dup, 1, 9);
        if (!string.IsNullOrWhiteSpace(session.SaveGame))
            args.AddRange(["-loadgame", session.SaveGame.Trim()]);
    }

    public void Start()
    {
        var process = new ProcessStartInfo(Executable) { WorkingDirectory = WorkingDirectory, UseShellExecute = false };
        foreach (var argument in Arguments)
            process.ArgumentList.Add(argument);
        using var started = Process.Start(process) ?? throw new InvalidOperationException(T("FailedStart"));
    }

    public string Display => string.Join(' ', Arguments.Prepend(Executable).Select(Quote));

    private static string Quote(string argument)
    {
        if (argument.Length > 0 && !argument.Any(character => char.IsWhiteSpace(character) || character == '"'))
            return argument;
        var escaped = Regex.Replace(argument, "(\\\\*)\"", match => new string('\\', match.Groups[1].Length * 2 + 1) + '"');
        escaped = Regex.Replace(escaped, @"\\+$", match => match.Value + match.Value);
        return '"' + escaped + '"';
    }

    private static List<string> ParseArguments(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return [];
        var pointer = CommandLineToArgvW("qzdl " + Environment.ExpandEnvironmentVariables(input), out var count);
        if (pointer == IntPtr.Zero)
            throw new InvalidDataException(T("InvalidArguments"));
        try
        {
            var result = new List<string>(count - 1);
            for (var i = 1; i < count; i++)
                result.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(pointer, i * IntPtr.Size))!);
            return result;
        }
        finally
        {
            LocalFree(pointer);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr CommandLineToArgvW(string commandLine, out int count);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern IntPtr LocalFree(IntPtr memory);
}
