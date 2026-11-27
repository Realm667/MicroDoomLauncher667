using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;
using static QZDL4.Localization;

namespace QZDL4;

internal static class Associations
{
    private const string Classes = @"Software\Classes";
    private const string ProgramId = "QZDL4.Launcher";

    public static bool IsEnabled(string extension)
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"{Classes}\{extension}\OpenWithProgids");
        return key?.GetValueNames().Contains(ProgramId, StringComparer.OrdinalIgnoreCase) == true;
    }

    public static void Apply(IReadOnlyCollection<string> enabled)
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException(T("ExecutableMissing", App.ExecutableName));
        if (!IsLauncherExecutable(executable))
            throw new InvalidOperationException(T("OpenExecutableForAssociations", App.ExecutableName));

        if (enabled.Count > 0)
        {
            using var program = Registry.CurrentUser.CreateSubKey($@"{Classes}\{ProgramId}");
            program.SetValue("", App.DisplayName);
            using var command = program.CreateSubKey(@"shell\open\command");
            command.SetValue("", OpenCommand(executable));
        }
        foreach (var extension in DoomFiles.AssociatedExtensions)
        {
            var path = $@"{Classes}\{extension}\OpenWithProgids";
            if (enabled.Contains(extension))
            {
                using var key = Registry.CurrentUser.CreateSubKey(path);
                key.SetValue(ProgramId, Array.Empty<byte>(), RegistryValueKind.None);
            }
            else
            {
                using var key = Registry.CurrentUser.OpenSubKey(path, writable: true);
                key?.DeleteValue(ProgramId, throwOnMissingValue: false);
            }
        }
        if (enabled.Count == 0)
            Registry.CurrentUser.DeleteSubKeyTree($@"{Classes}\{ProgramId}", throwOnMissingSubKey: false);
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    internal static void UpgradeExecutableName()
    {
        if (Environment.ProcessPath is not { } executable || !IsLauncherExecutable(executable))
            return;

        var legacyPath = Path.Combine(Path.GetDirectoryName(executable)!, App.DisplayName + ".exe");
        const string registryPath = $@"{Classes}\{ProgramId}\shell\open\command";
        try
        {
            using var command = Registry.CurrentUser.OpenSubKey(registryPath, writable: true);
            if (command?.GetValue("") is string registered &&
                string.Equals(registered, OpenCommand(legacyPath), StringComparison.OrdinalIgnoreCase))
            {
                command.SetValue("", OpenCommand(executable));
                SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            // The launcher can still start if this user cannot update an existing association.
        }
    }

    private static bool IsLauncherExecutable(string executable) =>
        Path.GetFileNameWithoutExtension(executable).Equals(App.ExecutableName, StringComparison.OrdinalIgnoreCase);

    private static string OpenCommand(string executable) => $"\"{executable}\" \"%1\"";

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
}
