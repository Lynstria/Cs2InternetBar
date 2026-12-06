namespace Cibo
{
    using System;
    using System.Security.Principal;

    public static class Program
    {
        public static int Main(string[] args)
        {
            Console.WriteLine("======================================================");
            Console.WriteLine("      CIBO CORE - CS2 & WINDOWS OPTIMIZER PIPELINE    ");
            Console.WriteLine("======================================================");

            CliOptions options = CliOptions.Parse(args);
            if (options.HasErrors)
            {
                for (int i = 0; i < options.Errors.Count; i++)
                {
                    Console.Error.WriteLine("[!] " + options.Errors[i]);
                }
                Console.Error.WriteLine(CliOptions.GetUsage());
                return 1;
            }

            if (options.ShowHelp)
            {
                Console.WriteLine(CliOptions.GetUsage());
                return 0;
            }

            bool isAdmin = IsAdministrator();
            if (!options.NoOptimize && !isAdmin)
            {
                Console.WriteLine("[!] Administrator privileges are required for Windows optimizations.");
                Console.WriteLine("    Re-run PowerShell as Administrator or pass --no-optimize.");
                return 1;
            }

            if (!isAdmin)
            {
                Console.WriteLine("[*] Running without Administrator privileges (--no-optimize). HKLM writes may fail.");
            }

            bool skipConfig = options.SkipConfig;
            if (!skipConfig && !options.NonInteractive)
            {
                Console.WriteLine();
                Console.Write("[?] Deploy autoexec.cfg? (Y/N): ");
                string answer = Console.ReadLine();
                if (answer == null)
                {
                    skipConfig = true;
                }
                else
                {
                    string trimmed = answer.Trim();
                    if (!trimmed.Equals("Y", StringComparison.OrdinalIgnoreCase) &&
                        !trimmed.Equals("YES", StringComparison.OrdinalIgnoreCase))
                    {
                        skipConfig = true;
                    }
                }
            }

            Console.WriteLine();
            Console.WriteLine("[*] Locating Counter-Strike 2 installation...");
            string cs2Path = Cs2Locator.FindCs2Root(options.Cs2Path, options.NonInteractive);

            if (string.IsNullOrEmpty(cs2Path))
            {
                Console.WriteLine("[!] CS2 installation directory not found.");
                return 2;
            }

            Console.WriteLine("[+] CS2 Path: " + cs2Path);

            Console.WriteLine();
            Console.WriteLine("[*] Applying CS2 configuration & DPI settings...");
            bool applyOk = Cs2Applier.Apply(cs2Path, skipConfig, options.Online);
            if (!applyOk)
            {
                Console.WriteLine("[!] Failed applying CS2 configuration or DPI settings.");
                return 3;
            }
            Console.WriteLine("[+] CS2 configuration & DPI settings applied.");

            if (!options.NoOptimize)
            {
                Console.WriteLine();
                Console.WriteLine("[*] Applying Windows optimizations...");
                int optResult = WinOptimizer.Optimize(options.DisableSecurity);
                if (optResult != 0)
                {
                    Console.WriteLine();
                    Console.WriteLine("[!] Completed with optimization warnings/errors. A reboot is recommended.");
                    return 4;
                }
            }
            else
            {
                Console.WriteLine("[*] Skipping Windows optimizations (--no-optimize).");
            }

            Console.WriteLine();
            Console.WriteLine("======================================================");
            Console.WriteLine(" [+] PIPELINE COMPLETE");
            if (!options.NoOptimize)
            {
                Console.WriteLine(" [!] Reboot recommended for service, kernel, and power changes to take effect.");
            }
            Console.WriteLine("======================================================");

            return 0;
        }

        private static bool IsAdministrator()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    if (identity == null)
                    {
                        return false;
                    }
                    WindowsPrincipal principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
