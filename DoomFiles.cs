using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using static QZDL4.Localization;

namespace QZDL4;

internal static class DoomFiles
{
    public static string ModFilter =>
        $"{T("DoomResources")}|*.wad;*.iwad;*.pk3;*.ipk3;*.zip;*.7z;*.pk7;*.ipk7;*.p7z;*.pkz;*.pke;*.deh;*.bex;*.cfg|{T("AllFiles")}|*.*";
    public static string IwadFilter => $"IWADs|*.wad;*.iwad;*.ipk3;*.ipk7;*.pk3;*.pk7|{T("AllFiles")}|*.*";

    public static readonly string[] AssociatedExtensions =
        [".zdl", ".wad", ".iwad", ".bex", ".deh", ".zip", ".7z", ".pk3", ".ipk3", ".pk7", ".ipk7", ".p7z", ".pkz", ".pke", ".cfg"];

    private static readonly Dictionary<string, string> IwadNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["doom"] = "DOOM", ["doom1"] = "DOOM Shareware", ["doomu"] = "The Ultimate DOOM", ["doom2"] = "DOOM II",
        ["doom2f"] = "DOOM II (France)", ["tnt"] = "TNT: Evilution", ["plutonia"] = "The Plutonia Experiment",
        ["heretic"] = "Heretic", ["heretic1"] = "Heretic Shareware", ["hexen"] = "Hexen", ["hexdd"] = "Deathkings",
        ["strife1"] = "Strife", ["strife0"] = "Strife Demo", ["freedoom1"] = "Freedoom: Phase 1",
        ["freedoom2"] = "Freedoom: Phase 2", ["freedm"] = "FreeDM", ["hacx"] = "Hacx",
        ["chex"] = "Chex Quest", ["chex3"] = "Chex Quest 3", ["rekkrsa"] = "REKKR", ["id1"] = "Legacy of Rust"
    };

    private static readonly Dictionary<string, string> PortNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["uzdoom"] = "UZDoom", ["gzdoom"] = "GZDoom", ["lzdoom"] = "LZDoom", ["zdoom"] = "ZDoom",
        ["qzdoom"] = "QZDoom", ["zandronum"] = "Zandronum", ["skulltag"] = "Skulltag", ["woof"] = "Woof!",
        ["dsda-doom"] = "DSDA-Doom", ["chocolate-doom"] = "Chocolate Doom", ["crispy-doom"] = "Crispy Doom",
        ["doomretro"] = "DOOM Retro", ["prboom-plus"] = "PrBoom+", ["eternity"] = "Eternity Engine",
        ["international-doom"] = "International Doom", ["odamex"] = "Odamex", ["rum-and-raisin-doom"] = "Rum and Raisin Doom"
    };

    public static string Name(string path, bool port)
    {
        var stem = Path.GetFileNameWithoutExtension(path);
        return (port ? PortNames : IwadNames).GetValueOrDefault(stem, stem);
    }

    public static IEnumerable<string> Discover(string directory, bool ports)
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true, RecurseSubdirectories = true, MaxRecursionDepth = 2,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
        };
        foreach (var path in Directory.EnumerateFiles(directory, "*", options))
        {
            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (ports ? extension == ".exe" && PortNames.ContainsKey(Path.GetFileNameWithoutExtension(path))
                : (extension is ".wad" or ".iwad" or ".ipk3" or ".ipk7" or ".pk3" or ".pk7") && IsIwad(path))
                yield return path;
        }
    }

    private static bool IsIwad(string path)
    {
        if (IwadNames.ContainsKey(Path.GetFileNameWithoutExtension(path)) ||
            Path.GetExtension(path).ToLowerInvariant() is ".ipk3" or ".ipk7" or ".iwad")
            return true;
        try
        {
            using var stream = File.OpenRead(path);
            Span<byte> signature = stackalloc byte[4];
            stream.ReadExactly(signature);
            if (signature.SequenceEqual("IWAD"u8))
                return true;
            stream.Position = 0;
            if (signature.StartsWith("PK"u8))
            {
                using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
                return zip.Entries.Any(entry => entry.FullName.Equals("IWADINFO", StringComparison.OrdinalIgnoreCase) ||
                    entry.FullName.Equals("IWADINFO.txt", StringComparison.OrdinalIgnoreCase));
            }
            return ReadWad(stream, CancellationToken.None).Info;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    public static MapResult Maps(string? iwad, IEnumerable<string> mods, CancellationToken cancellation)
    {
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool? numbered = null;
        if (!string.IsNullOrEmpty(iwad))
        {
            var baseMaps = ReadMaps(iwad, cancellation).ToList();
            known.UnionWith(baseMaps);
            if (baseMaps.Any(map => Regex.IsMatch(map, @"^MAP[0-9]{2}$", RegexOptions.IgnoreCase)))
                numbered = true;
            else if (baseMaps.Any(map => Regex.IsMatch(map, @"^E[0-9]M[0-9]$", RegexOptions.IgnoreCase)))
                numbered = false;
        }
        foreach (var mod in mods)
        {
            cancellation.ThrowIfCancellationRequested();
            known.UnionWith(ReadMaps(mod, cancellation));
        }
        return new(known.Order(StringComparer.OrdinalIgnoreCase).ToList(), numbered);
    }

    private static IEnumerable<string> ReadMaps(string path, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        try
        {
            if (Directory.Exists(path))
            {
                var mapsDirectory = Directory.EnumerateDirectories(path)
                    .FirstOrDefault(directory => Path.GetFileName(directory).Equals("maps", StringComparison.OrdinalIgnoreCase));
                if (mapsDirectory is null)
                    return [];
                return Directory.EnumerateFiles(mapsDirectory, "*.wad").Select(Path.GetFileNameWithoutExtension)
                    .Where(name => !string.IsNullOrEmpty(name)).Select(name => name!).ToList();
            }
            if (Path.GetExtension(path).ToLowerInvariant() is not (".wad" or ".iwad" or ".pk3" or ".ipk3" or ".zip" or ".pkz" or ".pke"))
                return [];

            using var stream = File.OpenRead(path);
            Span<byte> signature = stackalloc byte[4];
            stream.ReadExactly(signature);
            stream.Position = 0;
            if (signature.SequenceEqual("IWAD"u8) || signature.SequenceEqual("PWAD"u8))
                return ReadWad(stream, cancellation).Maps;
            if (!signature.StartsWith("PK"u8))
                return [];
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            var maps = new List<string>();
            foreach (var entry in zip.Entries)
            {
                cancellation.ThrowIfCancellationRequested();
                var relative = entry.FullName.Replace('\\', '/');
                if (relative.StartsWith("maps/", StringComparison.OrdinalIgnoreCase) &&
                    relative.AsSpan(5).IndexOf('/') == -1 && relative.EndsWith(".wad", StringComparison.OrdinalIgnoreCase))
                    maps.Add(Path.GetFileNameWithoutExtension(relative));
            }
            return maps;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            return [];
        }
    }

    private static (List<string> Maps, bool Info) ReadWad(Stream stream, CancellationToken cancellation)
    {
        using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        var magic = new string(reader.ReadChars(4));
        if (magic is not ("IWAD" or "PWAD"))
            return ([], false);
        var count = reader.ReadInt32();
        var offset = reader.ReadInt32();
        if (count < 0 || count > 1_000_000 || offset < 12 || offset + count * 16L > stream.Length)
            return ([], false);

        stream.Position = offset;
        var maps = new List<string>();
        var previous = "";
        var info = false;
        Span<byte> lump = stackalloc byte[16];
        for (var index = 0; index < count; index++)
        {
            if (index % 128 == 0)
                cancellation.ThrowIfCancellationRequested();
            stream.ReadExactly(lump);
            var name = Encoding.ASCII.GetString(lump[8..]).TrimEnd('\0').ToUpperInvariant();
            if (previous.Length > 0 && (name is "THINGS" or "TEXTMAP") && previous is not ("ENDMAP" or "THINGS" or "TEXTMAP"))
                maps.Add(previous);
            info |= name == "IWADINFO";
            previous = name;
        }
        return (maps, info);
    }
}

internal sealed record MapResult(IReadOnlyList<string> Maps, bool? NumberedIwad);
