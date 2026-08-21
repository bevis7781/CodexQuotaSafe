using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CodexQuotaSafe.App;

internal static class StartupShortcutService
{
    private const string ShortcutName = "CodexQuotaSafe.lnk";

    public static void Apply(bool enabled)
    {
        try
        {
            if (enabled)
            {
                EnsureShortcut();
            }
            else
            {
                RemoveShortcut();
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or COMException)
        {
        }
    }

    private static void EnsureShortcut()
    {
        var targetPath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName;
        if (string.IsNullOrWhiteSpace(targetPath) || !File.Exists(targetPath))
        {
            return;
        }

        var verifiedTargetPath = targetPath!;
        var shortcutPath = ShortcutPath();
        Directory.CreateDirectory(Path.GetDirectoryName(shortcutPath)!);
        var shellLink = (IShellLinkW)new ShellLink();
        shellLink.SetPath(verifiedTargetPath);
        shellLink.SetWorkingDirectory(Path.GetDirectoryName(verifiedTargetPath) ?? AppContext.BaseDirectory);
        shellLink.SetIconLocation(verifiedTargetPath, 0);
        ((IPersistFile)shellLink).Save(shortcutPath, true);
    }

    private static void RemoveShortcut()
    {
        var shortcutPath = ShortcutPath();
        if (File.Exists(shortcutPath))
        {
            File.Delete(shortcutPath);
        }
    }

    private static string ShortcutPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Startup),
        ShortcutName);

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath(IntPtr file, int maxPath, IntPtr findData, uint flags);
        void GetIDList(out IntPtr idList);
        void SetIDList(IntPtr idList);
        void GetDescription(IntPtr name, int maxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory(IntPtr directory, int maxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);
        void GetArguments(IntPtr arguments, int maxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCommand);
        void SetShowCmd(int showCommand);
        void GetIconLocation(IntPtr iconPath, int maxPath, out int iconIndex);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int iconIndex);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("0000010b-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid classId);
        void IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string fileName, uint mode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string fileName, bool remember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string fileName);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string fileName);
    }
}
