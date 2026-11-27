using System.Runtime.InteropServices;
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
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException(T("ExecutableMissing", App.DisplayName));
        if (!System.IO.Path.GetFileNameWithoutExtension(executable).Equals(App.DisplayName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(T("OpenExecutableForAssociations", App.DisplayName));

        if (enabled.Count > 0)
        {
            using var program = Registry.CurrentUser.CreateSubKey($@"{Classes}\{ProgramId}");
            program.SetValue("", App.DisplayName);
            using var command = program.CreateSubKey(@"shell\open\command");
            command.SetValue("", $"\"{executable}\" \"%1\"");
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

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
}
