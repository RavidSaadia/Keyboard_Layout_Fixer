using System.Runtime.InteropServices;
using System.Text;

namespace KeyboardLayoutFixer.Services
{
    /// <summary>
    /// Keeps a Start menu shortcut to the app. Its shortcut key (Ctrl+Alt+letter) is watched by
    /// Windows itself, so it starts the app even when the app isn't running, e.g. after a crash.
    /// </summary>
    public static class LaunchShortcut
    {
        public const string DefaultKey = "K";

        /// <summary>Argument the shortcut passes, so the app opens Settings and you can see it started.</summary>
        public const string OpenSettingsArg = "--open-settings";

        private const ushort HotkeyCtrlAlt = (0x02 /* HOTKEYF_CONTROL */ | 0x04 /* HOTKEYF_ALT */) << 8;

        public static string ShortcutPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Keyboard Layout Fixer.lnk");

        /// <summary>True for a key the shortcut accepts: one letter A-Z or digit 0-9.</summary>
        public static bool IsValidKey(string? key) =>
            key is { Length: 1 } && ((key[0] >= 'A' && key[0] <= 'Z') || (key[0] >= '0' && key[0] <= '9'));

        /// <summary>
        /// Creates or updates the Start menu shortcut. It always points at the running exe, so a moved
        /// exe self-heals on the next launch. With the hotkey off the shortcut stays, without a key,
        /// so the app can still be found by searching the Start menu.
        /// Returns null on success, otherwise the error, for the debug log.
        /// </summary>
        public static string? Apply(bool hotkeyEnabled, string key)
        {
            if (!OperatingSystem.IsWindows()) return null;

            var exePath = Environment.ProcessPath;
            if (exePath == null) return "Unknown exe path";

            ushort hotkey = hotkeyEnabled && IsValidKey(key) ? (ushort)(HotkeyCtrlAlt | key[0]) : (ushort)0;

            try
            {
                // Rewrite only when something changed: Explorer can lose a shortcut key when the
                // file is overwritten, so a rewrite on every start would make the key unreliable.
                if (IsUpToDate(exePath, hotkey)) return null;

                var link = (IShellLinkW)new ShellLink();
                link.SetPath(exePath);
                link.SetArguments(OpenSettingsArg);
                link.SetWorkingDirectory(Path.GetDirectoryName(exePath) ?? "");
                link.SetDescription("Fix text typed in the wrong keyboard language");
                link.SetIconLocation(exePath, 0);
                link.SetHotkey(hotkey);

                Directory.CreateDirectory(Path.GetDirectoryName(ShortcutPath)!);
                ((IPersistFile)link).Save(ShortcutPath, true);
                Marshal.ReleaseComObject(link);

                // Tell Explorer, which owns shortcut keys, to pick up the new or changed shortcut
                SHChangeNotify(SHCNE_UPDATEITEM, SHCNF_PATHW | SHCNF_FLUSH, ShortcutPath, IntPtr.Zero);
                return null;
            }
            catch (Exception ex)
            {
                return ex.ToString();
            }
        }

        /// <summary>True when the shortcut exists with this target, argument and shortcut key.</summary>
        private static bool IsUpToDate(string exePath, ushort hotkey)
        {
            if (!File.Exists(ShortcutPath)) return false;

            var link = (IShellLinkW)new ShellLink();
            try
            {
                ((IPersistFile)link).Load(ShortcutPath, 0 /* STGM_READ */);
                var path = new StringBuilder(1024);
                var args = new StringBuilder(1024);
                link.GetPath(path, path.Capacity, IntPtr.Zero, 0x4 /* SLGP_RAWPATH */);
                link.GetArguments(args, args.Capacity);
                link.GetHotkey(out ushort current);
                return string.Equals(path.ToString(), exePath, StringComparison.OrdinalIgnoreCase)
                    && args.ToString() == OpenSettingsArg
                    && current == hotkey;
            }
            catch
            {
                return false; // unreadable: write a fresh one
            }
            finally
            {
                Marshal.ReleaseComObject(link);
            }
        }

        private const uint SHCNE_UPDATEITEM = 0x00002000;
        private const uint SHCNF_PATHW = 0x0005;
        private const uint SHCNF_FLUSH = 0x1000;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern void SHChangeNotify(uint wEventId, uint uFlags, string dwItem1, IntPtr dwItem2);

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink { }

        // Our own copy instead of ComTypes.IPersistFile: publish trimming drops unused members of
        // framework interfaces, which shifts the vtable so Save() silently calls the wrong method.
        // Members must stay in vtable order (IPersist.GetClassID first).
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010B-0000-0000-C000-000000000046")]
        private interface IPersistFile
        {
            void GetClassID(out Guid pClassID);
            [PreserveSig] int IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
            void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
            void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
            void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
        }

        // Members must stay in vtable order, including the getters this class doesn't use
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out ushort pwHotkey);
            void SetHotkey(ushort wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }
    }
}
