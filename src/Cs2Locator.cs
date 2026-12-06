namespace Cibo
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.IO;
    using System.Reflection;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Threading;
    using System.Windows.Forms;
    using Microsoft.Win32;

    /// <summary>
    /// 7-tier Counter-Strike 2 root directory locator.
    /// </summary>
    public static class Cs2Locator
    {
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        private const int MaxShortcutScanDepth = 4;
        private const string Cs2RelativeFolder = "steamapps\\common\\Counter-Strike Global Offensive";

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(
            IntPtr hProcess,
            int dwFlags,
            StringBuilder lpExeName,
            ref int lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr hObject);

        /// <summary>
        /// Validates that path is a rooted directory containing game\bin\win64\cs2.exe.
        /// </summary>
        public static bool IsValidCs2Root(string path)
        {
            string normalized = NormalizePath(path);
            if (!IsAbsoluteWindowsPath(normalized) || !Path.IsPathRooted(normalized))
            {
                return false;
            }

            try
            {
                string exePath = Path.Combine(normalized, "game", "bin", "win64", "cs2.exe");
                return File.Exists(exePath);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Locates the CS2 root directory across 7 tiers.
        /// </summary>
        public static string FindCs2Root(string explicitPath, bool nonInteractive)
        {
            if (!string.IsNullOrWhiteSpace(explicitPath))
            {
                string normExplicit = NormalizePath(explicitPath);
                if (IsValidCs2Root(normExplicit))
                {
                    return normExplicit;
                }
                return null;
            }

            // Tier 1: Steam App 730 in Registry64 and Registry32
            string tier1 = FindFromUninstallRegistry();
            if (tier1 != null)
            {
                return tier1;
            }

            // Tier 2: HKCU\Software\Valve\Steam -> SteamPath + libraryfolders.vdf
            string tier2 = FindFromSteamRegistry();
            if (tier2 != null)
            {
                return tier2;
            }

            // Tier 3: Running cs2.exe / steam.exe processes via QueryFullProcessImageName
            string tier3 = FindFromRunningProcesses();
            if (tier3 != null)
            {
                return tier3;
            }

            // Tier 4: Desktop & Start Menu .lnk shortcuts via late-bound WScript.Shell COM
            string tier4 = FindFromShortcuts();
            if (tier4 != null)
            {
                return tier4;
            }

            // Tier 5 & 6: Fixed and Removable drives (skipping Network drives)
            string tier56 = FindFromDrives();
            if (tier56 != null)
            {
                return tier56;
            }

            // Tier 7: Interactive FolderBrowserDialog / Console.ReadLine fallback
            if (!nonInteractive)
            {
                return PromptUserForCs2Root();
            }

            return null;
        }

        private static string FindFromUninstallRegistry()
        {
            RegistryView[] views = new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 };
            const string uninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 730";

            for (int i = 0; i < views.Length; i++)
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, views[i]))
                    using (RegistryKey subKey = baseKey.OpenSubKey(uninstallKey, false))
                    {
                        if (subKey == null)
                        {
                            continue;
                        }

                        object raw = subKey.GetValue("InstallLocation");
                        string loc = raw as string;
                        if (string.IsNullOrWhiteSpace(loc))
                        {
                            continue;
                        }

                        string norm = NormalizePath(loc);
                        if (IsValidCs2Root(norm))
                        {
                            return norm;
                        }
                    }
                }
                catch
                {
                }
            }

            return null;
        }

        private static string FindFromSteamRegistry()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam", false))
                {
                    if (key != null)
                    {
                        string steamPath = key.GetValue("SteamPath") as string;
                        string found = CheckSteamRoot(steamPath);
                        if (found != null)
                        {
                            return found;
                        }
                    }
                }
            }
            catch
            {
            }

            RegistryView[] views = new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 };
            for (int i = 0; i < views.Length; i++)
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, views[i]))
                    using (RegistryKey subKey = baseKey.OpenSubKey(@"SOFTWARE\Valve\Steam", false))
                    {
                        if (subKey != null)
                        {
                            string installPath = subKey.GetValue("InstallPath") as string;
                            string found = CheckSteamRoot(installPath);
                            if (found != null)
                            {
                                return found;
                            }
                        }
                    }
                }
                catch
                {
                }
            }

            return null;
        }

        private static string FindFromRunningProcesses()
        {
            try
            {
                Process[] cs2Procs = Process.GetProcessesByName("cs2");
                try
                {
                    for (int i = 0; i < cs2Procs.Length; i++)
                    {
                        try
                        {
                            string exePath = GetProcessImagePath(cs2Procs[i].Id);
                            string cs2Root = DeriveCs2RootFromExe(exePath);
                            if (IsValidCs2Root(cs2Root))
                            {
                                return cs2Root;
                            }
                        }
                        catch
                        {
                        }
                    }
                }
                finally
                {
                    for (int j = 0; j < cs2Procs.Length; j++)
                    {
                        if (cs2Procs[j] != null)
                        {
                            cs2Procs[j].Dispose();
                        }
                    }
                }
            }
            catch
            {
            }

            try
            {
                Process[] steamProcs = Process.GetProcessesByName("steam");
                try
                {
                    for (int i = 0; i < steamProcs.Length; i++)
                    {
                        try
                        {
                            string exePath = GetProcessImagePath(steamProcs[i].Id);
                            if (!string.IsNullOrEmpty(exePath))
                            {
                                string steamRoot = Path.GetDirectoryName(exePath);
                                string found = CheckSteamRoot(steamRoot);
                                if (found != null)
                                {
                                    return found;
                                }
                            }
                        }
                        catch
                        {
                        }
                    }
                }
                finally
                {
                    for (int j = 0; j < steamProcs.Length; j++)
                    {
                        if (steamProcs[j] != null)
                        {
                            steamProcs[j].Dispose();
                        }
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        private static string GetProcessImagePath(int processId)
        {
            IntPtr handle = IntPtr.Zero;
            try
            {
                handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
                if (handle == IntPtr.Zero)
                {
                    return null;
                }

                StringBuilder sb = new StringBuilder(1024);
                int size = sb.Capacity;
                if (QueryFullProcessImageName(handle, 0, sb, ref size))
                {
                    return sb.ToString();
                }
            }
            catch
            {
            }
            finally
            {
                if (handle != IntPtr.Zero)
                {
                    CloseHandle(handle);
                }
            }

            return null;
        }

        private static string FindFromShortcuts()
        {
            Type shellType = null;
            object shell = null;

            try
            {
                shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null)
                {
                    return null;
                }

                shell = Activator.CreateInstance(shellType);
                if (shell == null)
                {
                    return null;
                }

                List<string> roots = new List<string>();
                AddIfNotEmpty(roots, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
                AddIfNotEmpty(roots, Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
                AddIfNotEmpty(roots, Environment.GetFolderPath(Environment.SpecialFolder.StartMenu));
                AddIfNotEmpty(roots, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu));

                for (int i = 0; i < roots.Count; i++)
                {
                    string found = ScanShortcutDirectory(roots[i], 0, shellType, shell);
                    if (found != null)
                    {
                        return found;
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (shell != null && Marshal.IsComObject(shell))
                {
                    Marshal.ReleaseComObject(shell);
                }
            }

            return null;
        }

        private static string ScanShortcutDirectory(string dirPath, int depth, Type shellType, object shell)
        {
            if (depth > MaxShortcutScanDepth || string.IsNullOrEmpty(dirPath) || !Directory.Exists(dirPath))
            {
                return null;
            }

            try
            {
                DirectoryInfo di = new DirectoryInfo(dirPath);
                if ((di.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    return null;
                }

                FileInfo[] files = di.GetFiles("*.lnk");
                for (int i = 0; i < files.Length; i++)
                {
                    object shortcut = null;
                    try
                    {
                        shortcut = shellType.InvokeMember(
                            "CreateShortcut",
                            BindingFlags.InvokeMethod,
                            null,
                            shell,
                            new object[] { files[i].FullName });

                        if (shortcut == null)
                        {
                            continue;
                        }

                        string targetPath = shortcut.GetType().InvokeMember(
                            "TargetPath",
                            BindingFlags.GetProperty,
                            null,
                            shortcut,
                            null) as string;

                        if (!string.IsNullOrEmpty(targetPath) &&
                            targetPath.EndsWith("cs2.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            string cs2Root = DeriveCs2RootFromExe(targetPath);
                            if (IsValidCs2Root(cs2Root))
                            {
                                return cs2Root;
                            }
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        if (shortcut != null && Marshal.IsComObject(shortcut))
                        {
                            Marshal.ReleaseComObject(shortcut);
                        }
                    }
                }

                DirectoryInfo[] subDirs = di.GetDirectories();
                for (int i = 0; i < subDirs.Length; i++)
                {
                    string found = ScanShortcutDirectory(subDirs[i].FullName, depth + 1, shellType, shell);
                    if (found != null)
                    {
                        return found;
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        private static string FindFromDrives()
        {
            DriveInfo[] drives;
            try
            {
                drives = DriveInfo.GetDrives();
            }
            catch
            {
                return null;
            }

            string[] subCandidates = new string[]
            {
                "SteamLibrary",
                "Steam",
                @"Program Files (x86)\Steam",
                @"Program Files\Steam",
                @"Games\SteamLibrary",
                @"Games\Steam"
            };

            for (int i = 0; i < drives.Length; i++)
            {
                DriveInfo drive = drives[i];
                try
                {
                    if (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable)
                    {
                        continue;
                    }

                    if (!drive.IsReady)
                    {
                        continue;
                    }

                    string root = drive.RootDirectory.FullName;
                    for (int j = 0; j < subCandidates.Length; j++)
                    {
                        string candidate = Path.Combine(root, subCandidates[j]);
                        string found = CheckSteamRoot(candidate);
                        if (found != null)
                        {
                            return found;
                        }
                    }
                }
                catch
                {
                }
            }

            return null;
        }

        private static string PromptUserForCs2Root()
        {
            if (Environment.UserInteractive)
            {
                while (true)
                {
                    string selected = ShowStaFolderDialog();
                    if (selected == null)
                    {
                        return null;
                    }

                    string norm = NormalizePath(selected);
                    if (IsValidCs2Root(norm))
                    {
                        return norm;
                    }

                    Console.WriteLine("[!] Invalid CS2 directory (missing game\\bin\\win64\\cs2.exe): " + norm);
                }
            }

            while (true)
            {
                Console.Write("Enter CS2 root directory (or blank to cancel): ");
                string line = Console.ReadLine();
                if (line == null)
                {
                    return null;
                }

                string trimmed = NormalizePath(line);
                if (string.IsNullOrEmpty(trimmed))
                {
                    return null;
                }

                if (IsValidCs2Root(trimmed))
                {
                    return trimmed;
                }

                Console.WriteLine("[!] Invalid CS2 directory (missing game\\bin\\win64\\cs2.exe): " + trimmed);
            }
        }

        private static string ShowStaFolderDialog()
        {
            string resultPath = null;
            Thread staThread = new Thread(delegate()
            {
                try
                {
                    using (Form owner = new Form())
                    using (FolderBrowserDialog dialog = new FolderBrowserDialog())
                    {
                        owner.TopMost = true;
                        owner.ShowInTaskbar = false;
                        owner.FormBorderStyle = FormBorderStyle.None;
                        owner.StartPosition = FormStartPosition.Manual;
                        owner.Location = new Point(-32000, -32000);
                        owner.Size = new Size(1, 1);

                        dialog.Description = "Select your Counter-Strike 2 root folder (contains game\\bin\\win64\\cs2.exe)";
                        dialog.ShowNewFolderButton = false;

                        if (dialog.ShowDialog(owner) == DialogResult.OK)
                        {
                            resultPath = dialog.SelectedPath;
                        }
                    }
                }
                catch
                {
                    resultPath = null;
                }
            });

            staThread.SetApartmentState(ApartmentState.STA);
            staThread.Start();
            staThread.Join();
            return resultPath;
        }

        private static string CheckSteamRoot(string steamRoot)
        {
            string normSteam = NormalizePath(steamRoot);
            if (string.IsNullOrEmpty(normSteam) || !Directory.Exists(normSteam))
            {
                return null;
            }

            string directCs2 = Path.Combine(normSteam, Cs2RelativeFolder);
            if (IsValidCs2Root(directCs2))
            {
                return directCs2;
            }

            string[] vdfNames = new string[] { "libraryfolders.vdf", "libraryfolder.vdf" };
            for (int i = 0; i < vdfNames.Length; i++)
            {
                string vdfPath = Path.Combine(normSteam, "steamapps", vdfNames[i]);
                if (!File.Exists(vdfPath))
                {
                    continue;
                }

                try
                {
                    string content = File.ReadAllText(vdfPath, Encoding.UTF8);
                    List<string> libs = VdfParser.ExtractLibraryPaths(content);
                    for (int j = 0; j < libs.Count; j++)
                    {
                        string libCs2 = Path.Combine(libs[j], Cs2RelativeFolder);
                        if (IsValidCs2Root(libCs2))
                        {
                            return libCs2;
                        }
                    }
                }
                catch
                {
                }
            }

            return null;
        }

        private static string DeriveCs2RootFromExe(string exePath)
        {
            if (string.IsNullOrWhiteSpace(exePath))
            {
                return null;
            }

            try
            {
                string win64Dir = Path.GetDirectoryName(exePath);
                if (string.IsNullOrEmpty(win64Dir))
                {
                    return null;
                }
                DirectoryInfo binDir = Directory.GetParent(win64Dir);
                if (binDir == null)
                {
                    return null;
                }
                DirectoryInfo gameDir = binDir.Parent;
                if (gameDir == null)
                {
                    return null;
                }
                DirectoryInfo rootDir = gameDir.Parent;
                if (rootDir == null)
                {
                    return null;
                }
                return NormalizePath(rootDir.FullName);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Normalizes a raw directory path and canonicalizes valid rooted Windows paths.
        /// </summary>
        public static string NormalizePath(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            string trimmed = raw.Trim().Trim('"').Replace('/', '\\');
            if (trimmed.StartsWith(@"\\?\", StringComparison.Ordinal))
            {
                trimmed = trimmed.Substring(4);
            }

            if (IsAbsoluteWindowsPath(trimmed))
            {
                try
                {
                    trimmed = Path.GetFullPath(trimmed);
                }
                catch
                {
                    return null;
                }
            }

            while (trimmed.Length > 3 && trimmed.EndsWith("\\", StringComparison.Ordinal))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - 1);
            }

            return trimmed;
        }

        private static bool IsAbsoluteWindowsPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            if (path.Length >= 3 &&
                ((path[0] >= 'A' && path[0] <= 'Z') || (path[0] >= 'a' && path[0] <= 'z')) &&
                path[1] == ':' &&
                path[2] == '\\')
            {
                return true;
            }

            if (path.StartsWith(@"\\", StringComparison.Ordinal) && path.Length > 2)
            {
                int slashIndex = path.IndexOf('\\', 2);
                if (slashIndex > 2 && slashIndex + 1 < path.Length && path[slashIndex + 1] != '\\')
                {
                    return true;
                }
            }

            return false;
        }

        private static void AddIfNotEmpty(List<string> list, string value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                list.Add(value);
            }
        }
    }
}
