namespace Cibo
{
    using System;
    using System.IO;
    using System.Net;
    using System.Text;
    using Microsoft.Win32;

    /// <summary>
    /// Validates CS2 installation, deploys autoexec.cfg atomically, and configures High DPI compatibility.
    /// </summary>
    public static class Cs2Applier
    {
        private const string AutoexecRawUrl = "https://raw.githubusercontent.com/Lynstria/Cs2InternetBar/main/CS2/Config/autoexec.cfg";
        private const string AppCompatLayersKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";

        /// <summary>
        /// Applies CS2 configuration and High DPI registry flag.
        /// Returns true on success, false on validation or I/O failure.
        /// </summary>
        public static bool Apply(string cs2Root, bool skipConfig, bool online)
        {
            if (!Cs2Locator.IsValidCs2Root(cs2Root))
            {
                Console.WriteLine("[!] Invalid CS2 root directory: missing game\\bin\\win64\\cs2.exe");
                return false;
            }

            string normalizedRoot = Cs2Locator.NormalizePath(cs2Root);
            if (string.IsNullOrEmpty(normalizedRoot))
            {
                Console.WriteLine("[!] Invalid CS2 root directory: missing game\\bin\\win64\\cs2.exe");
                return false;
            }

            string cs2ExePath = Path.Combine(normalizedRoot, "game", "bin", "win64", "cs2.exe");

            if (!skipConfig)
            {
                if (!DeployAutoexec(normalizedRoot, online))
                {
                    return false;
                }
            }
            else
            {
                Console.WriteLine("[*] Skipping autoexec.cfg deployment (--skip-config).");
            }

            if (!SetHighDpiFlag(cs2ExePath))
            {
                Console.WriteLine("[!] Failed to set High DPI compatibility flag for: " + cs2ExePath);
                return false;
            }

            return true;
        }

        private static bool DeployAutoexec(string cs2Root, bool online)
        {
            string content = LoadAutoexecContent(online);
            if (content == null)
            {
                return false;
            }

            if (content.Length > 0 && content[0] == '\uFEFF')
            {
                content = content.Substring(1);
            }

            string cfgDir = Path.Combine(cs2Root, "game", "csgo", "cfg");
            string destPath = Path.Combine(cfgDir, "autoexec.cfg");
            string tmpPath = Path.Combine(cfgDir, "autoexec.cfg.tmp");
            string backupPath = Path.Combine(cfgDir, "autoexec.cfg.bak");

            try
            {
                Directory.CreateDirectory(cfgDir);

                UTF8Encoding utf8NoBom = new UTF8Encoding(false);
                File.WriteAllText(tmpPath, content, utf8NoBom);

                if (File.Exists(destPath))
                {
                    ClearReadOnly(destPath);
                    ClearReadOnly(backupPath);
                    File.Replace(tmpPath, destPath, backupPath, true);
                    Console.WriteLine("[+] Replaced autoexec.cfg (backup saved to autoexec.cfg.bak).");
                }
                else
                {
                    File.Move(tmpPath, destPath);
                    Console.WriteLine("[+] Deployed autoexec.cfg to: " + destPath);
                }

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine("[!] Failed to write autoexec.cfg: " + ex.Message);
                try
                {
                    if (File.Exists(tmpPath))
                    {
                        File.Delete(tmpPath);
                    }
                }
                catch
                {
                }
                return false;
            }
        }

        private static void ClearReadOnly(string path)
        {
            if (!File.Exists(path))
            {
                return;
            }

            FileAttributes attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
            }
        }

        private static string LoadAutoexecContent(bool online)
        {
            if (!online)
            {
                string localPath = FindLocalAutoexec();
                if (localPath != null)
                {
                    try
                    {
                        Console.WriteLine("[*] Using local autoexec.cfg: " + localPath);
                        return File.ReadAllText(localPath, new UTF8Encoding(false));
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("[!] Failed to read local autoexec.cfg: " + ex.Message);
                    }
                }
            }

            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                using (WebClient client = new WebClient())
                {
                    client.Encoding = new UTF8Encoding(false);
                    Console.WriteLine("[*] Downloading autoexec.cfg from GitHub...");
                    return client.DownloadString(AutoexecRawUrl);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("[!] Failed to download autoexec.cfg: " + ex.Message);
                return null;
            }
        }

        private static string FindLocalAutoexec()
        {
            string[] candidates = new string[]
            {
                Path.Combine(Environment.CurrentDirectory, "CS2", "Config", "autoexec.cfg"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "CS2", "Config", "autoexec.cfg")
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                try
                {
                    if (File.Exists(candidates[i]))
                    {
                        return candidates[i];
                    }
                }
                catch
                {
                }
            }

            return null;
        }

        private static bool SetHighDpiFlag(string cs2ExePath)
        {
            bool hklmOk = WriteAppCompatFlag(RegistryHive.LocalMachine, cs2ExePath);
            bool hkcuOk = WriteAppCompatFlag(RegistryHive.CurrentUser, cs2ExePath);

            if (hklmOk || hkcuOk)
            {
                Console.WriteLine("[+] Set ~ HIGHDPIAWARE for: " + cs2ExePath);
                return true;
            }

            return false;
        }

        private static bool WriteAppCompatFlag(RegistryHive hive, string cs2ExePath)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (RegistryKey key = baseKey.CreateSubKey(AppCompatLayersKey))
                {
                    if (key == null)
                    {
                        return false;
                    }

                    string existing = key.GetValue(cs2ExePath) as string;
                    string updated = MergeHighDpiFlag(existing);
                    key.SetValue(cs2ExePath, updated, RegistryValueKind.String);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string MergeHighDpiFlag(string existing)
        {
            if (string.IsNullOrWhiteSpace(existing))
            {
                return "~ HIGHDPIAWARE";
            }

            string trimmed = existing.Trim();
            string[] parts = trimmed.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                if (string.Equals(parts[i], "HIGHDPIAWARE", StringComparison.OrdinalIgnoreCase))
                {
                    return trimmed;
                }
            }

            if (trimmed.StartsWith("~", StringComparison.Ordinal))
            {
                return trimmed + " HIGHDPIAWARE";
            }

            return "~ " + trimmed + " HIGHDPIAWARE";
        }
    }
}
