namespace Cibo
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    /// <summary>
    /// Pure C# 5.0 command-line options parser for CIBO.
    /// </summary>
    public sealed class CliOptions
    {
        public string Cs2Path { get; set; }
        public bool SkipConfig { get; set; }
        public bool NonInteractive { get; set; }
        public bool NoOptimize { get; set; }
        public bool DisableSecurity { get; set; }
        public bool Online { get; set; }
        public bool ShowHelp { get; set; }
        public List<string> Errors { get; private set; }

        public bool HasErrors
        {
            get { return Errors.Count > 0; }
        }

        public CliOptions()
        {
            Errors = new List<string>();
        }

        public static CliOptions Parse(string[] args)
        {
            CliOptions options = new CliOptions();
            if (args == null)
            {
                return options;
            }

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.IsNullOrEmpty(arg))
                {
                    continue;
                }

                if (arg.StartsWith("--cs2-path=", StringComparison.OrdinalIgnoreCase))
                {
                    string val = arg.Substring("--cs2-path=".Length).Trim();
                    if (string.IsNullOrEmpty(val))
                    {
                        options.Errors.Add("Missing value for --cs2-path.");
                    }
                    else
                    {
                        options.Cs2Path = val;
                    }
                    continue;
                }

                string lower = arg.ToLowerInvariant();
                if (lower == "--cs2-path")
                {
                    if (i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1]))
                    {
                        options.Errors.Add("Missing value for --cs2-path.");
                    }
                    else
                    {
                        options.Cs2Path = args[++i].Trim();
                    }
                }
                else if (lower == "--skip-config")
                {
                    options.SkipConfig = true;
                }
                else if (lower == "--non-interactive")
                {
                    options.NonInteractive = true;
                }
                else if (lower == "--no-optimize")
                {
                    options.NoOptimize = true;
                }
                else if (lower == "--disable-security")
                {
                    options.DisableSecurity = true;
                }
                else if (lower == "--online")
                {
                    options.Online = true;
                }
                else if (lower == "--help" || lower == "-h" || lower == "/?")
                {
                    options.ShowHelp = true;
                }
                else
                {
                    options.Errors.Add("Unknown argument: " + arg);
                }
            }

            return options;
        }

        public static string GetUsage()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Usage: Cibo [options]");
            sb.AppendLine("  --cs2-path <dir>      Explicit Counter-Strike 2 root directory");
            sb.AppendLine("  --skip-config         Do not deploy or overwrite autoexec.cfg");
            sb.AppendLine("  --non-interactive     Disable interactive prompts and folder picker");
            sb.AppendLine("  --no-optimize         Skip Windows system & network optimizations");
            sb.AppendLine("  --disable-security    Disable Defender, SmartScreen, Firewall, and paging executive");
            sb.AppendLine("  --online              Force downloading autoexec.cfg from GitHub");
            sb.AppendLine("  -h, --help            Show this help message");
            return sb.ToString();
        }
    }
}
