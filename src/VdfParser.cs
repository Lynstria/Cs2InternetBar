namespace Cibo
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    /// <summary>
    /// Pure C# 5.0 Valve KeyValues (VDF) parser for Steam libraryfolders.vdf files.
    /// </summary>
    public static class VdfParser
    {
        private enum TokenType
        {
            String,
            OpenBrace,
            CloseBrace
        }

        private sealed class Token
        {
            public TokenType Type { get; set; }
            public string Value { get; set; }
        }

        /// <summary>
        /// Extracts normalized, deduplicated Steam library root paths from VDF content.
        /// Supports both modern ("0" { "path" "..." }) and legacy ("1" "D:\\...") formats.
        /// </summary>
        public static List<string> ExtractLibraryPaths(string content)
        {
            List<string> results = new List<string>();
            if (string.IsNullOrWhiteSpace(content))
            {
                return results;
            }

            if (content[0] == '\uFEFF')
            {
                content = content.Substring(1);
            }

            List<Token> tokens = Tokenize(content);
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            int i = 0;
            while (i < tokens.Count)
            {
                Token tok = tokens[i];
                if (tok.Type == TokenType.OpenBrace || tok.Type == TokenType.CloseBrace)
                {
                    i++;
                    continue;
                }

                if (i + 1 < tokens.Count)
                {
                    Token next = tokens[i + 1];
                    if (next.Type == TokenType.OpenBrace)
                    {
                        i += 2;
                        continue;
                    }

                    if (next.Type == TokenType.String)
                    {
                        string key = tok.Value;
                        string val = next.Value;

                        if (string.Equals(key, "path", StringComparison.OrdinalIgnoreCase))
                        {
                            AddNormalizedPath(val, seen, results);
                        }
                        else if (IsDigitsOnly(key) && LooksLikePath(val))
                        {
                            AddNormalizedPath(val, seen, results);
                        }

                        i += 2;
                        continue;
                    }
                }

                i++;
            }

            return results;
        }

        private static List<Token> Tokenize(string content)
        {
            List<Token> tokens = new List<Token>();
            int len = content.Length;
            int i = 0;

            while (i < len)
            {
                char c = content[i];

                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }

                if (c == '/' && i + 1 < len && content[i + 1] == '/')
                {
                    i += 2;
                    while (i < len && content[i] != '\n' && content[i] != '\r')
                    {
                        i++;
                    }
                    continue;
                }

                if (c == '{')
                {
                    tokens.Add(new Token { Type = TokenType.OpenBrace, Value = "{" });
                    i++;
                    continue;
                }

                if (c == '}')
                {
                    tokens.Add(new Token { Type = TokenType.CloseBrace, Value = "}" });
                    i++;
                    continue;
                }

                if (c == '"')
                {
                    i++;
                    StringBuilder sb = new StringBuilder();
                    while (i < len)
                    {
                        char sc = content[i];
                        if (sc == '\\' && i + 1 < len)
                        {
                            char esc = content[i + 1];
                            if (esc == '\\')
                            {
                                sb.Append('\\');
                            }
                            else if (esc == '"')
                            {
                                sb.Append('"');
                            }
                            else if (esc == 'n')
                            {
                                sb.Append('\n');
                            }
                            else if (esc == 'r')
                            {
                                sb.Append('\r');
                            }
                            else if (esc == 't')
                            {
                                sb.Append('\t');
                            }
                            else
                            {
                                sb.Append(esc);
                            }
                            i += 2;
                            continue;
                        }

                        if (sc == '"')
                        {
                            i++;
                            break;
                        }

                        sb.Append(sc);
                        i++;
                    }

                    tokens.Add(new Token { Type = TokenType.String, Value = sb.ToString() });
                    continue;
                }

                StringBuilder unquoted = new StringBuilder();
                while (i < len)
                {
                    char uc = content[i];
                    if (char.IsWhiteSpace(uc) || uc == '{' || uc == '}' || uc == '"')
                    {
                        break;
                    }
                    if (uc == '/' && i + 1 < len && content[i + 1] == '/')
                    {
                        break;
                    }
                    unquoted.Append(uc);
                    i++;
                }

                if (unquoted.Length > 0)
                {
                    tokens.Add(new Token { Type = TokenType.String, Value = unquoted.ToString() });
                }
            }

            return tokens;
        }

        private static bool IsDigitsOnly(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return false;
            }

            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] < '0' || s[i] > '9')
                {
                    return false;
                }
            }

            return true;
        }

        private static bool LooksLikePath(string val)
        {
            if (string.IsNullOrWhiteSpace(val))
            {
                return false;
            }

            if (val.Length >= 2 && val[1] == ':')
            {
                return true;
            }

            return val.IndexOf('\\') >= 0 || val.IndexOf('/') >= 0;
        }

        private static void AddNormalizedPath(string rawPath, HashSet<string> seen, List<string> results)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return;
            }

            string normalized = rawPath.Trim().Replace('/', '\\');
            while (normalized.Length > 3 && normalized.EndsWith("\\", StringComparison.Ordinal))
            {
                normalized = normalized.Substring(0, normalized.Length - 1);
            }

            if (normalized.Length > 0 && seen.Add(normalized))
            {
                results.Add(normalized);
            }
        }
    }
}
