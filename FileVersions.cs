using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace QZDL4;

internal static class FileVersions
{
    private static readonly Regex DeclaredVersion = new(
        @"^[ \t]*(?:version[ \t]*[:=]?[ \t]*)?[""']?([vV]?\d[\w.+\-]{0,39})[""']?[ \t]*;?[ \t]*\r?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline);

    public static DetectedRelease? Read(string path, bool port)
    {
        try
        {
            if (!File.Exists(path))
                return null;
            if (!port)
                return ReadGame(path);
            var information = FileVersionInfo.GetVersionInfo(path);
            var numeric = new Version(information.FileMajorPart, information.FileMinorPart,
                information.FileBuildPart, information.FilePrivatePart).ToString();
            return Release(null, PortVersion(information.ProductVersion) ?? PortVersion(information.FileVersion) ?? PortVersion(numeric));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException or NotSupportedException or System.ComponentModel.Win32Exception or System.Security.SecurityException)
        {
            return null;
        }
    }

    private static string? PortVersion(string? value)
    {
        var text = value?.Trim();
        return string.IsNullOrEmpty(text) || text.Length > 80 || !text.Any(char.IsDigit) ||
            Regex.IsMatch(text, @"^0(?:[.,]\s*0)+$") ? null : text;
    }

    private static DetectedRelease? ReadGame(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> signature = stackalloc byte[4];
        stream.ReadExactly(signature);
        stream.Position = 0;
        var archive = signature.StartsWith("PK"u8);
        var baseWad = signature.SequenceEqual("IWAD"u8);
        if (!archive && !baseWad && !signature.SequenceEqual("PWAD"u8))
            return null;

        var known = IwadCatalog.MatchHash(SHA1.HashData(stream), stream.Length);
        if (known is not null)
            return known;

        stream.Position = 0;
        return archive ? ReadArchive(stream) : ReadWad(stream, baseWad);
    }

    private static DetectedRelease? ReadArchive(Stream stream)
    {
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var edition = IwadCatalog.Identify(IwadCatalog.ArchiveLumps(archive));
        var versionFile = archive.Entries.FirstOrDefault(entry => entry.FullName.Equals("version.txt", StringComparison.OrdinalIgnoreCase));
        if (versionFile is null || versionFile.Length is < 1 or > 4096)
            return Release(edition, null);
        using var versionStream = versionFile.Open();
        using var reader = new StreamReader(versionStream);
        return Release(edition, ParseVersion(reader.ReadToEnd()));
    }

    private static DetectedRelease? ReadWad(Stream stream, bool baseWad)
    {
        Span<byte> header = stackalloc byte[12];
        stream.ReadExactly(header);
        var count = BinaryPrimitives.ReadInt32LittleEndian(header[4..]);
        var directory = BinaryPrimitives.ReadInt32LittleEndian(header[8..]);
        if (count < 0 || count > 1_000_000 || directory < 12 || directory + count * 16L > stream.Length)
            return null;
        stream.Position = directory;
        var lumps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        (int Position, int Size)? versionLump = null;
        Span<byte> lump = stackalloc byte[16];
        for (var index = 0; index < count; index++)
        {
            stream.ReadExactly(lump);
            var name = Encoding.ASCII.GetString(lump[8..]).TrimEnd('\0');
            lumps.Add(name);
            if (versionLump is null && name.Equals("VERSION", StringComparison.OrdinalIgnoreCase))
                versionLump = (BinaryPrimitives.ReadInt32LittleEndian(lump), BinaryPrimitives.ReadInt32LittleEndian(lump[4..]));
        }

        var edition = IwadCatalog.Identify(lumps, baseWad);
        if (versionLump is not { Position: >= 12, Size: >= 1 and <= 4096 } info ||
            info.Position + (long)info.Size > stream.Length)
            return Release(edition, null);
        var data = new byte[info.Size];
        stream.Position = info.Position;
        stream.ReadExactly(data);
        return Release(edition, ParseVersion(Encoding.UTF8.GetString(data).Trim('\0', '\uFEFF')));
    }

    private static DetectedRelease? Release(string? edition, string? version) =>
        edition is null && version is null ? null : new(edition, version);

    private static string? ParseVersion(string text)
    {
        var match = DeclaredVersion.Match(text);
        return match.Success ? match.Groups[1].Value : null;
    }
}
