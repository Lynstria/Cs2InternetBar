namespace Cibo
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Security;
    using System.ServiceProcess;
    using System.Text;
    using System.Text.RegularExpressions;
    using Microsoft.Win32;

    public static class WinOptimizer
    {
        private static readonly string[] HyperVServices = new string[]
        {
            "hvhost",
            "vmickvpexchange",
            "vmicguestinterface",
            "vmicshutdown",
            "vmictimesync",
            "vmicrdv",
            "vmicvmsession",
            "vmicvss",
            "vmcompute"
        };

        private static readonly string[] DebloatServices = new string[]
        {
            "SysMain",
            "DiagTrack",
            "WSearch",
            "TabletInputService",
            "Spooler",
            "WerSvc",
            "XblAuthManager",
            "XblGameSave",
            "XboxNetApiSvc",
            "MapsBroker",
            "PhoneSvc"
        };

        public static int Optimize(bool disableSecurity)
        {
            int failures = 0;

            WriteSection("STAGE 1: INPUT & VISUALS");
            failures += ApplyInputAndVisualTweaks();

            WriteSection("STAGE 2: GPU, DVR & PRIORITY");
            failures += ApplyGpuDvrAndPriorityTweaks();

            WriteSection("STAGE 3: KERNEL & NETWORK REGISTRY");
            failures += ApplyKernelAndNetworkRegistryTweaks(disableSecurity);

            WriteSection("STAGE 4: SERVICES & VIRTUALIZATION");
            failures += ApplyServiceTweaks();

            WriteSection("STAGE 5: POWER PLAN");
            failures += ApplyPowerTweaks();

            WriteSection("STAGE 6: NETSH TCP STACK");
            failures += ApplyNetshTweaks();

            if (disableSecurity)
            {
                WriteSection("STAGE 7: SECURITY OVERRIDES (--disable-security)");
                failures += ApplySecurityOverrides();
            }
            else
            {
                Console.WriteLine("[*] Security settings preserved (pass --disable-security to override Defender/SmartScreen/Firewall).");
            }

            return failures == 0 ? 0 : 1;
        }

        private static int ApplyInputAndVisualTweaks()
        {
            int failures = 0;

            failures += SetRegValue(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseSpeed", "0", RegistryValueKind.String);
            failures += SetRegValue(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseThreshold1", "0", RegistryValueKind.String);
            failures += SetRegValue(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseThreshold2", "0", RegistryValueKind.String);
            failures += SetRegValue(RegistryHive.CurrentUser, @"Control Panel\Keyboard", "KeyboardDelay", "0", RegistryValueKind.String);
            failures += SetRegValue(RegistryHive.CurrentUser, @"Control Panel\Keyboard", "KeyboardSpeed", "31", RegistryValueKind.String);

            byte[] visualMask = new byte[] { 0x90, 0x12, 0x03, 0x80, 0x10, 0x00, 0x00, 0x00 };
            failures += SetRegValue(RegistryHive.CurrentUser, @"Control Panel\Desktop", "UserPreferencesMask", visualMask, RegistryValueKind.Binary);
            failures += SetRegValue(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0, RegistryValueKind.DWord);

            if (failures == 0)
            {
                Console.WriteLine("  [OK] Input lag and visual effects optimized.");
            }
            return failures;
        }

        private static int ApplyGpuDvrAndPriorityTweaks()
        {
            int failures = 0;

            failures += SetRegValue(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, RegistryValueKind.DWord);

            string gameTasks = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games";
            failures += SetRegValue(RegistryHive.LocalMachine, gameTasks, "GPU Priority", 8, RegistryValueKind.DWord);
            failures += SetRegValue(RegistryHive.LocalMachine, gameTasks, "Priority", 6, RegistryValueKind.DWord);
            failures += SetRegValue(RegistryHive.LocalMachine, gameTasks, "Scheduling Category", "High", RegistryValueKind.String);
            failures += SetRegValue(RegistryHive.LocalMachine, gameTasks, "SFIO Priority", "High", RegistryValueKind.String);

            failures += SetRegValue(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0, RegistryValueKind.DWord);
            failures += SetRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0, RegistryValueKind.DWord);
            failures += SetRegValue(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 38, RegistryValueKind.DWord);

            if (failures == 0)
            {
                Console.WriteLine("  [OK] GPU scheduling, GameDVR, and Win32PrioritySeparation configured.");
            }
            return failures;
        }

        private static int ApplyKernelAndNetworkRegistryTweaks(bool disableSecurity)
        {
            int failures = 0;

            failures += SetRegValue(
                RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters",
                "EnablePrefetcher",
                0,
                RegistryValueKind.DWord);

            if (disableSecurity)
            {
                failures += SetRegValue(
                    RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management",
                    "DisablePagingExecutive",
                    1,
                    RegistryValueKind.DWord);
            }

            failures += SetRegValue(
                RegistryHive.LocalMachine,
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile",
                "NetworkThrottlingIndex",
                unchecked((int)0xFFFFFFFF),
                RegistryValueKind.DWord);

            failures += ApplyTcpInterfaceTweaks();

            return failures;
        }

        private static int ApplyTcpInterfaceTweaks()
        {
            int failures = 0;
            const string interfacesPath = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces";

            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey interfacesKey = baseKey.OpenSubKey(interfacesPath, false))
                {
                    if (interfacesKey == null)
                    {
                        Console.WriteLine("  [!] TCP Interfaces registry key not found.");
                        return 1;
                    }

                    string[] subKeys = interfacesKey.GetSubKeyNames();
                    int updated = 0;
                    for (int i = 0; i < subKeys.Length; i++)
                    {
                        try
                        {
                            using (RegistryKey subKey = interfacesKey.OpenSubKey(subKeys[i], true))
                            {
                                if (subKey == null)
                                {
                                    Console.WriteLine("  [!] Failed to open TCP interface key: " + subKeys[i]);
                                    failures++;
                                    continue;
                                }

                                subKey.SetValue("TcpAckFrequency", 1, RegistryValueKind.DWord);
                                subKey.SetValue("TCPNoDelay", 1, RegistryValueKind.DWord);
                                updated++;
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine("  [!] Registry error (" + subKeys[i] + "): " + ex.Message);
                            failures++;
                        }
                    }
                    Console.WriteLine(string.Format("  [OK] TCP Nagle/Ack disabled on {0} network interface(s).", updated));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("  [!] Failed enumerating TCP interfaces: " + ex.Message);
                failures++;
            }

            return failures;
        }

        private static int ApplyServiceTweaks()
        {
            int failures = 0;

            failures += SetRegValue(
                RegistryHive.LocalMachine,
                @"SYSTEM\CurrentControlSet\Control\DeviceGuard",
                "EnableVirtualizationBasedSecurity",
                0,
                RegistryValueKind.DWord);

            for (int i = 0; i < HyperVServices.Length; i++)
            {
                failures += DisableServiceGracefully(HyperVServices[i]);
            }

            for (int i = 0; i < DebloatServices.Length; i++)
            {
                failures += DisableServiceGracefully(DebloatServices[i]);
            }

            return failures;
        }

        private static int DisableServiceGracefully(string serviceName)
        {
            try
            {
                using (ServiceController sc = new ServiceController(serviceName))
                {
                    if (sc.Status != ServiceControllerStatus.Stopped &&
                        sc.Status != ServiceControllerStatus.StopPending)
                    {
                        if (sc.CanStop)
                        {
                            sc.Stop();
                            sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(5));
                        }
                    }
                }
            }
            catch
            {
                // Service may not exist, may already be stopped, or may be protected; proceed to registry Start=4.
            }

            string serviceRegPath = @"SYSTEM\CurrentControlSet\Services\" + serviceName;

            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey svcKey = baseKey.OpenSubKey(serviceRegPath, true))
                {
                    if (svcKey == null)
                    {
                        Console.WriteLine("  [-] Service not present (skipped): " + serviceName);
                        return 0;
                    }

                    svcKey.SetValue("Start", 4, RegistryValueKind.DWord);
                    Console.WriteLine("  [OK] Disabled service: " + serviceName);
                    return 0;
                }
            }
            catch (SecurityException ex)
            {
                Console.WriteLine("  [WARN] Access denied disabling protected service " + serviceName + ": " + ex.Message);
                return 0;
            }
            catch (UnauthorizedAccessException ex)
            {
                Console.WriteLine("  [WARN] Access denied disabling protected service " + serviceName + ": " + ex.Message);
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("  [!] Could not disable service " + serviceName + ": " + ex.Message);
                return 1;
            }
        }

        private static int ApplyPowerTweaks()
        {
            int powerWarnings = 0;
            string activeScheme = "SCHEME_CURRENT";
            string ultimateGuid = FindUltimatePerformanceGuid();

            if (string.IsNullOrEmpty(ultimateGuid))
            {
                string dupOut;
                int dupCode = RunProcess("powercfg.exe", "/duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61", out dupOut);
                if (dupCode == 0 && !string.IsNullOrEmpty(dupOut))
                {
                    Match m = Regex.Match(dupOut, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                    if (m.Success)
                    {
                        ultimateGuid = m.Value;
                    }
                }
            }

            if (!string.IsNullOrEmpty(ultimateGuid))
            {
                string actOut;
                if (RunProcess("powercfg.exe", "/setactive " + ultimateGuid, out actOut) == 0)
                {
                    activeScheme = ultimateGuid;
                    Console.WriteLine("  [OK] Activated Ultimate Performance scheme: " + ultimateGuid);
                }
            }

            if (activeScheme == "SCHEME_CURRENT")
            {
                Console.WriteLine("  [*] Using SCHEME_CURRENT fallback for processor power settings.");
            }

            string cmdOut;
            if (RunProcess("powercfg.exe", "/setacvalueindex " + activeScheme + " SUB_PROCESSOR PROCTHROTTLEMIN 100", out cmdOut) != 0)
            {
                powerWarnings++;
            }
            if (RunProcess("powercfg.exe", "/setacvalueindex " + activeScheme + " SUB_PROCESSOR PROCTHROTTLEMAX 100", out cmdOut) != 0)
            {
                powerWarnings++;
            }
            if (RunProcess("powercfg.exe", "/setacvalueindex " + activeScheme + " SUB_PROCESSOR CPMINCORES 100", out cmdOut) != 0)
            {
                powerWarnings++;
            }
            if (RunProcess("powercfg.exe", "/setactive " + activeScheme, out cmdOut) != 0)
            {
                powerWarnings++;
            }

            if (powerWarnings == 0)
            {
                Console.WriteLine("  [OK] Power plan processor throttle/core parking set to 100%.");
            }
            else
            {
                Console.WriteLine("  [WARN] Some powercfg settings could not be applied (Modern Standby or policy restriction).");
            }

            return 0;
        }

        private static string FindUltimatePerformanceGuid()
        {
            string listOut;
            if (RunProcess("powercfg.exe", "/list", out listOut) != 0 || string.IsNullOrEmpty(listOut))
            {
                return null;
            }

            string[] lines = listOut.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].IndexOf("e9a42b02-d5df-448d-aa00-03f14749eb61", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    lines[i].IndexOf("Ultimate Performance", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Match m = Regex.Match(lines[i], @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                    if (m.Success)
                    {
                        return m.Value;
                    }
                }
            }

            return null;
        }

        private static int ApplyNetshTweaks()
        {
            int failures = 0;
            string[] netshArgs = new string[]
            {
                "int tcp set global rss=enabled",
                "int tcp set global ecncapability=disabled",
                "int tcp set global timestamps=disabled",
                "int tcp set global initialrto=600",
                "int tcp set global rsc=disabled",
                "int tcp set global nonsackrttresiliency=disabled",
                "int tcp set global fastopen=enabled",
                "int tcp set heuristics disabled"
            };

            for (int i = 0; i < netshArgs.Length; i++)
            {
                string output;
                int rc = RunProcess("netsh.exe", netshArgs[i], out output);
                if (rc != 0)
                {
                    bool isOptional =
                        netshArgs[i].IndexOf("fastopen", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        netshArgs[i].IndexOf("rsc", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        netshArgs[i].IndexOf("heuristics", StringComparison.OrdinalIgnoreCase) >= 0;

                    string flatOut = (output ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
                    if (isOptional)
                    {
                        Console.WriteLine("  [WARN] netsh unsupported (" + netshArgs[i] + "): " + flatOut);
                    }
                    else
                    {
                        Console.WriteLine("  [!] netsh failed (" + netshArgs[i] + "): " + flatOut);
                        failures++;
                    }
                }
            }

            if (failures == 0)
            {
                Console.WriteLine("  [OK] TCP global parameters refined (autotuninglevel preserved).");
            }

            return failures;
        }

        private static int ApplySecurityOverrides()
        {
            int failures = 0;

            string defenderPath = @"SOFTWARE\Policies\Microsoft\Windows Defender";
            failures += SetRegValue(RegistryHive.LocalMachine, defenderPath, "DisableAntiSpyware", 1, RegistryValueKind.DWord);
            failures += SetRegValue(RegistryHive.LocalMachine, defenderPath + @"\Real-Time Protection", "DisableRealtimeMonitoring", 1, RegistryValueKind.DWord);
            failures += SetRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled", "Off", RegistryValueKind.String);

            string fwOut;
            if (RunProcess("netsh.exe", "advfirewall set allprofiles state off", out fwOut) != 0)
            {
                Console.WriteLine("  [!] Failed disabling Windows Firewall: " + fwOut.Trim());
                failures++;
            }

            if (failures == 0)
            {
                Console.WriteLine("  [OK] Defender, SmartScreen, and Firewall disabled.");
            }

            return failures;
        }

        private static int SetRegValue(RegistryHive hive, string subKeyPath, string valueName, object value, RegistryValueKind kind)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (RegistryKey key = baseKey.CreateSubKey(subKeyPath))
                {
                    if (key == null)
                    {
                        Console.WriteLine("  [!] Failed to create/open registry key: " + subKeyPath);
                        return 1;
                    }
                    key.SetValue(valueName, value, kind);
                    return 0;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(string.Format("  [!] Registry error ({0}\\{1}): {2}", subKeyPath, valueName, ex.Message));
                return 1;
            }
        }

        private static int RunProcess(string exeName, string arguments, out string output)
        {
            output = string.Empty;
            try
            {
                string resolvedExe = exeName;
                if (!string.IsNullOrEmpty(exeName) &&
                    !Path.IsPathRooted(exeName) &&
                    string.Equals(Path.GetFileName(exeName), exeName, StringComparison.Ordinal))
                {
                    string sysPath = Path.Combine(Environment.SystemDirectory, exeName);
                    if (File.Exists(sysPath))
                    {
                        resolvedExe = sysPath;
                    }
                }

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = resolvedExe;
                psi.Arguments = arguments;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.CreateNoWindow = true;

                using (Process proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        return -1;
                    }

                    StringBuilder stdoutBuilder = new StringBuilder();
                    StringBuilder stderrBuilder = new StringBuilder();
                    proc.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data != null)
                        {
                            stdoutBuilder.AppendLine(e.Data);
                        }
                    };
                    proc.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data != null)
                        {
                            stderrBuilder.AppendLine(e.Data);
                        }
                    };
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();

                    bool exited = proc.WaitForExit(15000);
                    if (!exited)
                    {
                        try
                        {
                            proc.Kill();
                        }
                        catch
                        {
                        }
                        output = "Timed out";
                        return -1;
                    }

                    proc.WaitForExit();

                    string stdout = stdoutBuilder.ToString().TrimEnd();
                    string stderr = stderrBuilder.ToString().TrimEnd();
                    output = string.IsNullOrEmpty(stderr) ? stdout : (stdout + Environment.NewLine + stderr);
                    return proc.ExitCode;
                }
            }
            catch (Exception ex)
            {
                output = ex.Message;
                return -1;
            }
        }

        private static void WriteSection(string title)
        {
            Console.WriteLine();
            Console.WriteLine("================================================================");
            Console.WriteLine("  " + title);
            Console.WriteLine("================================================================");
        }
    }
}
