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
    // Release fingerprints from Doom-Utils/iwad-patches and the official Freedoom 0.13.0 archive.
    private static readonly Dictionary<string, string> KnownIwads = new(StringComparer.OrdinalIgnoreCase)
    {
        ["df0040ccb29cc1622e74ceb3b7793a2304cca2c8"] = "1.1",
        ["b5f86a559642a2b3bdfb8a75e91c8da97f057fe6"] = "1.2",
        ["2e89b86859acd9fc1e552f587b710751efcffa8e"] = "1.666",
        ["2c8212631b37f21ad06d18b5638c733a75e179ff"] = "1.8",
        ["7742089b4468a736cadb659a7deca3320fe6dcbd"] = "1.9",
        ["9b07b02ab3c275a6a7570c3f73cc20d63a0e3833"] = "1.9",
        ["e5ec79505530e151ff0e6f517f3ce1fd65969c46"] = "BFG Edition",
        ["f770111ca9eb6d49aead51fcbd398719b462e64b"] = "Unity 1.0",
        ["08ab2507e1d525c4c06b6df4f6d5862568a6b009"] = "Unity 1.1",
        ["2a8a1ce0f29497a2781b2902c76115fd60d8bbf8"] = "Unity 1.3",
        ["997bae5e5a190c5bb3b1fb9e7e3e75b2da88cb27"] = "KEX 1.0",
        ["87651324502044f9a6eed403e48853aa16c93e49"] = "KEX 1.1",
        ["a4ce5128d57cb129fdd1441c12b58245be55c8ce"] = "1.666g",
        ["6d559b7ceece4f5ad457415049711992370d520a"] = "1.666",
        ["70192b8d5aba65c7e633a7c7bcfe7e3e90640c97"] = "1.7a",
        ["78009057420b792eacff482021db6fe13b370dcc"] = "1.7",
        ["79c283b18e61b9a989cfd3e0f19a42ea98fda551"] = "1.8",
        ["d510c877031bbd5f3d198581a2c8651e09b9861f"] = "1.8f",
        ["7ec7652fcfce8ddc6e801839291f0e28ef1d5ae7"] = "1.9",
        ["a59548125f59f6aa1a41c22f615557d3dd2e85a9"] = "BFG Edition",
        ["9b39107b5bcfd1f989bcfe46f68dbc1f49222922"] = "Unity 1.0",
        ["b723882122e90b61a1d92a11dcfcf9cbf95a407e"] = "Unity 1.1",
        ["9574851209c9dfbede56db0dee0660ecd51e6150"] = "Unity 1.3",
        ["c745f04a6abc2e6d2a2d52382f45500dd2a260be"] = "KEX 1.0",
        ["2921cf667359fd3a80aba3c0cf62ab39297e7e9e"] = "KEX 1.1",
        ["9fbc66aedef7fe3bae0986cdb9323d2b8db4c9d3"] = "1.9",
        ["4a65c8b960225505187c36040b41a40b152f8f3e"] = "id Anthology",
        ["503271390606ebded04a2cfaa1a4e249c0313a9d"] = "Unity 1.0",
        ["ca0f0495a6c2813b49620202774c56560d6d7621"] = "Unity 1.3",
        ["9820e2a3035f0cdd87f69a7d57c59a7a267c9409"] = "KEX 1.0",
        ["ab4e71e360a1e64e262d77a53e4bb202450d0f6e"] = "KEX 1.1",
        ["90361e2a538d2388506657252ae41aceeb1ba360"] = "1.9",
        ["f131cbe1946d7fddb3caec4aa258c83399c21e60"] = "id Anthology",
        ["54e27b5791fbc5677bf7e83c1de3a92ea3ef935b"] = "Unity 1.0",
        ["20fd23ee410c466b263a741bbd53bbef573ab47d"] = "Unity 1.3",
        ["816c7c6b0098f66c299c9253f62bd908456efb63"] = "KEX 1.0",
        ["fbcc140825b507ab88d844c6b1635c60c4b8bcd6"] = "KEX 1.1",
        ["97BB88094A51457A8DCAD98C58BE22A2D0FA9A37"] = "0.13.0",
        ["975F781E6D801C0A23E3CAA33F70493EFE68A880"] = "0.13.0"
    };
    private static readonly Regex DeclaredVersion = new(
        @"^[ \t]*(?:version[ \t]*[:=]?[ \t]*)?[""']?([vV]?\d[\w.+\-]{0,39})[""']?[ \t]*;?[ \t]*\r?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline);

    public static string? Read(string path, bool port)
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
            return PortVersion(information.ProductVersion) ?? PortVersion(information.FileVersion) ?? PortVersion(numeric);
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

    private static string? ReadGame(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> signature = stackalloc byte[4];
        stream.ReadExactly(signature);
        stream.Position = 0;
        if (signature.StartsWith("PK"u8))
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            var versionFile = archive.Entries.FirstOrDefault(entry => entry.FullName.Equals("version.txt", StringComparison.OrdinalIgnoreCase));
            if (versionFile is null || versionFile.Length is < 1 or > 4096)
                return null;
            using var versionStream = versionFile.Open();
            using var reader = new StreamReader(versionStream);
            return ParseVersion(reader.ReadToEnd());
        }
        if (!signature.SequenceEqual("IWAD"u8) && !signature.SequenceEqual("PWAD"u8))
            return null;

        Span<byte> header = stackalloc byte[12];
        stream.ReadExactly(header);
        var count = BinaryPrimitives.ReadInt32LittleEndian(header[4..]);
        var directory = BinaryPrimitives.ReadInt32LittleEndian(header[8..]);
        if (count < 0 || count > 1_000_000 || directory < 12 || directory + count * 16L > stream.Length)
            return null;
        stream.Position = directory;
        Span<byte> lump = stackalloc byte[16];
        for (var index = 0; index < count; index++)
        {
            stream.ReadExactly(lump);
            if (!lump[8..].SequenceEqual("VERSION\0"u8))
                continue;
            var position = BinaryPrimitives.ReadInt32LittleEndian(lump);
            var size = BinaryPrimitives.ReadInt32LittleEndian(lump[4..]);
            if (position < 12 || size is < 1 or > 4096 || position + (long)size > stream.Length)
                break;
            var data = new byte[size];
            stream.Position = position;
            stream.ReadExactly(data);
            if (ParseVersion(Encoding.UTF8.GetString(data).Trim('\0', '\uFEFF')) is { } version)
                return version;
            break;
        }

        stream.Position = 0;
        return KnownIwads.GetValueOrDefault(Convert.ToHexString(SHA1.HashData(stream)));
    }

    private static string? ParseVersion(string text)
    {
        var match = DeclaredVersion.Match(text);
        return match.Success ? match.Groups[1].Value : null;
    }
}
