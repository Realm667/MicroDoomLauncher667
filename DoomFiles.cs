using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using static QZDL4.Localization;

namespace QZDL4;

internal static class DoomFiles
{
    private const int MaxIwadInfoLength = 64 * 1024;
    private static readonly Regex IwadInfoToken = new(
        """//[^\r\n]*|/\*.*?\*/|"(?:\\.|[^"\\])*"|[^\s{}=",;/]+|[^\s]""",
        RegexOptions.Singleline | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static string ModFilter =>
        $"{T("DoomResources")}|*.wad;*.iwad;*.pk3;*.ipk3;*.zip;*.7z;*.pk7;*.ipk7;*.p7z;*.pkz;*.pke;*.deh;*.bex;*.cfg|{T("AllFiles")}|*.*";
    public static string IwadFilter => $"IWADs|*.wad;*.iwad;*.ipk3;*.ipk7;*.pk3;*.pk7|{T("AllFiles")}|*.*";

    public static readonly string[] AssociatedExtensions =
        [".zdl", ".wad", ".iwad", ".bex", ".deh", ".zip", ".7z", ".pk3", ".ipk3", ".pk7", ".ipk7", ".p7z", ".pkz", ".pke", ".cfg"];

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
        return (port ? PortNames.GetValueOrDefault(stem) : IwadCatalog.NameFor(stem)) ?? stem;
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
                return IsIwadArchive(zip);
            }
            if (signature.SequenceEqual("PWAD"u8))
                return IwadCatalog.NameFor(Path.GetFileNameWithoutExtension(path)) is not null ||
                    ReadWad(stream, CancellationToken.None, identifyIwad: true).IsIwad;

            // Keep support for explicitly marked 7z IWADs without treating renamed ZIPs as 7z.
            if (!Path.GetExtension(path).Equals(".ipk7", StringComparison.OrdinalIgnoreCase) ||
                !signature.SequenceEqual(new byte[] { 0x37, 0x7a, 0xbc, 0xaf }))
                return false;
            stream.Position = 4;
            return stream.ReadByte() == 0x27 && stream.ReadByte() == 0x1c;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    private static bool IsIwadArchive(ZipArchive archive)
    {
        var info = archive.Entries.LastOrDefault(entry =>
            entry.FullName.Equals("IWADINFO", StringComparison.OrdinalIgnoreCase) ||
            entry.FullName.Equals("IWADINFO.txt", StringComparison.OrdinalIgnoreCase));
        if (info is null)
            return IwadCatalog.Identify(IwadCatalog.ArchiveLumps(archive)) is not null;

        using var data = info.Open();
        return IsStandaloneIwadInfo(data, info.Length);
    }

    private static bool IsStandaloneIwadInfo(Stream stream, long length)
    {
        if (length is < 1 or > MaxIwadInfoLength)
            return false;
        var buffer = new byte[(int)length];
        stream.ReadExactly(buffer);
        var tokens = IwadInfoToken.Matches(Encoding.UTF8.GetString(buffer).Trim('\uFEFF', '\0'))
            .Select(match => match.Value)
            .Where(token => !token.StartsWith("//", StringComparison.Ordinal) &&
                !token.StartsWith("/*", StringComparison.Ordinal))
            .ToArray();

        // An engine catalog lists several definitions or global Names/Order blocks.
        if (tokens.Length < 6 || !tokens[0].Equals("IWAD", StringComparison.OrdinalIgnoreCase) ||
            tokens[1] != "{" || tokens[^1] != "}")
            return false;

        var hasName = false;
        for (var index = 2; index < tokens.Length - 1; index++)
        {
            var token = tokens[index];
            if (token is "{" or "}")
                return false;
            if (token.Equals("Name", StringComparison.OrdinalIgnoreCase) && index + 2 < tokens.Length - 1 &&
                tokens[index + 1] == "=" && tokens[index + 2] is not ("{" or "}" or "=" or "," or ";" or "/" or "\"") &&
                !string.IsNullOrWhiteSpace(tokens[index + 2].Trim('"')))
                hasName = true;
        }
        return hasName;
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

    private static (List<string> Maps, bool IsIwad) ReadWad(Stream stream, CancellationToken cancellation, bool identifyIwad = false)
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
        var lumps = identifyIwad ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) : null;
        var previous = "";
        (int Position, int Size)? info = null;
        Span<byte> lump = stackalloc byte[16];
        for (var index = 0; index < count; index++)
        {
            if (index % 128 == 0)
                cancellation.ThrowIfCancellationRequested();
            stream.ReadExactly(lump);
            var name = Encoding.ASCII.GetString(lump[8..]).TrimEnd('\0').ToUpperInvariant();
            if (previous.Length > 0 && (name is "THINGS" or "TEXTMAP") && previous is not ("ENDMAP" or "THINGS" or "TEXTMAP"))
                maps.Add(previous);
            lumps?.Add(name);
            if (identifyIwad && name == "IWADINFO")
                info = (BinaryPrimitives.ReadInt32LittleEndian(lump), BinaryPrimitives.ReadInt32LittleEndian(lump[4..]));
            previous = name;
        }
        if (info is { } definition)
        {
            if (definition.Position < 12 || definition.Position + (long)definition.Size > stream.Length)
                return (maps, false);
            stream.Position = definition.Position;
            return (maps, IsStandaloneIwadInfo(stream, definition.Size));
        }
        return (maps, lumps is not null && IwadCatalog.Identify(lumps) is not null);
    }
}

internal sealed record MapResult(IReadOnlyList<string> Maps, bool? NumberedIwad);
