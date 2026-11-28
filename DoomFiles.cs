using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using SharpCompress.Archives;
using SharpCompress.Common;
using static QZDL4.Localization;

namespace QZDL4;

internal static class DoomFiles
{
    private const int MaxIwadInfoLength = 64 * 1024;
    private static ReadOnlySpan<byte> SevenZipSignature => [0x37, 0x7a, 0xbc, 0xaf, 0x27, 0x1c];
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
            var customIwad = Path.GetExtension(path).ToLowerInvariant() is ".iwad" or ".ipk3" or ".ipk7";
            using var stream = File.OpenRead(path);
            Span<byte> signature = stackalloc byte[6];
            stream.ReadExactly(signature);
            stream.Position = 0;
            if (signature.StartsWith("IWAD"u8) || signature.StartsWith("PWAD"u8))
                return ReadWad(stream, CancellationToken.None, identifyIwad: true, customIwad).IsIwad;
            return (signature.StartsWith("PK"u8) || signature.SequenceEqual(SevenZipSignature)) &&
                IsIwadArchive(stream, customIwad);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
            NotSupportedException or ArgumentException or SharpCompressException)
        {
            return false;
        }
    }

    private static bool IsIwadArchive(Stream stream, bool customIwad)
    {
        using var archive = ArchiveFactory.OpenArchive(stream);
        var entries = archive.Entries.Where(entry => !entry.IsDirectory).ToArray();
        var info = entries.LastOrDefault(entry =>
            string.Equals(entry.Key, "IWADINFO", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(entry.Key, "IWADINFO.txt", StringComparison.OrdinalIgnoreCase));
        if (info is not null && info.Size is >= 1 and <= MaxIwadInfoLength)
        {
            using var data = info.OpenEntryStream();
            if (!IsStandaloneIwadInfo(data, info.Size))
                return false;
        }
        else if (info is not null || customIwad)
            return false;

        if (customIwad)
            return true;

        var paths = entries.Select(entry => entry.Key).OfType<string>().ToArray();
        var hasDoomMap = paths.Any(path => path.Equals("maps/MAP01.wad", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("maps/E1M1.wad", StringComparison.OrdinalIgnoreCase));
        return IwadCatalog.IsStandalone(IwadCatalog.ArchiveLumps(paths), hasDoomMap);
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
            if (index + 2 >= tokens.Length - 1 || tokens[index + 1] != "=")
                continue;
            var value = tokens[index + 2];
            if (value is "{" or "}" or "=" or "," or ";" or "/" or "\"")
                return false;
            if (token.Equals("Required", StringComparison.OrdinalIgnoreCase) && value.Trim('"').Length > 0)
                return false;
            if (token.Equals("Game", StringComparison.OrdinalIgnoreCase) &&
                value.Trim('"').ToUpperInvariant() is not ("DOOM" or "HERETIC" or "HEXEN" or "STRIFE" or "CHEX"))
                return false;
            if (token.Equals("Name", StringComparison.OrdinalIgnoreCase))
                hasName = !string.IsNullOrWhiteSpace(value.Trim('"'));
        }
        return hasName;
    }

    public static MapResult Maps(string? iwad, IEnumerable<string> mods, CancellationToken cancellation)
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        List<string> baseMaps = string.IsNullOrEmpty(iwad) ? [] : ReadMaps(iwad, cancellation).ToList();
        bool? numbered = null;
        if (baseMaps.Any(map => Regex.IsMatch(map, @"^MAP[0-9]{2}$", RegexOptions.IgnoreCase)))
            numbered = true;
        else if (baseMaps.Any(map => Regex.IsMatch(map, @"^E[0-9]M[0-9]$", RegexOptions.IgnoreCase)))
            numbered = false;

        var modMaps = new HashSet<string>(comparer);
        foreach (var mod in mods)
        {
            cancellation.ThrowIfCancellationRequested();
            modMaps.UnionWith(ReadMaps(mod, cancellation));
        }

        var maps = modMaps.Order(comparer)
            .Concat(baseMaps.Except(modMaps, comparer).Order(comparer))
            .Select(map => map.ToUpperInvariant())
            .ToList();
        return new(maps, numbered);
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
                if (relative.Length > "maps/.wad".Length && relative.StartsWith("maps/", StringComparison.OrdinalIgnoreCase) &&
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

    private static (List<string> Maps, bool IsIwad) ReadWad(Stream stream, CancellationToken cancellation,
        bool identifyIwad = false, bool customIwad = false)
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
            // The high bit of the first name byte marks compressed WAD lumps.
            lump[8] &= 0x7f;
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
            if (!IsStandaloneIwadInfo(stream, definition.Size))
                return (maps, false);
        }
        if (customIwad)
            return (maps, info is not null);
        return (maps, lumps is not null && IwadCatalog.IsStandalone(lumps, maps.Any(map => map is "MAP01" or "E1M1")));
    }
}

internal sealed record MapResult(IReadOnlyList<string> Maps, bool? NumberedIwad);
