// Reading the text files inside ghosts, which come in many encodings.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace GhostLibrary
{
    static class Text
    {
        public static readonly Encoding Sjis = Encoding.GetEncoding(932);

        /// <summary>Uses the byte order mark, then the file's own charset line, then UTF-8 if it's valid, then Shift_JIS.</summary>
        public static string Decode(byte[] b)
        {
            if (b == null) return "";
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return Encoding.UTF8.GetString(b, 3, b.Length - 3);
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
            var start = Encoding.ASCII.GetString(b, 0, Math.Min(b.Length, 4000));
            var m = Regex.Match(start, @"^[ \t]*charset[ \t]*,[ \t]*([\w\-]+)", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant);
            if (m.Success && !Regex.IsMatch(m.Groups[1].Value, "^(ascii|us-ascii|default)$", RegexOptions.IgnoreCase))
            {
                try
                {
                    var name = m.Groups[1].Value.ToLowerInvariant();
                    var e = name == "shift_jis" || name == "shift-jis" || name == "sjis" || name == "cp932" ? Sjis : name == "utf8" ? Encoding.UTF8 : Encoding.GetEncoding(name);
                    return e.GetString(b);
                }
                catch (ArgumentException) { }       // a charset Windows doesn't know
            }
            try { return new UTF8Encoding(false, true).GetString(b); }
            catch (DecoderFallbackException) { return Sjis.GetString(b); }
        }

        public static string[] Lines(string s) { return s.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None); }

        /// <summary>"key,value" lines, as in descript.txt. The first of two equal keys wins.</summary>
        public static Dictionary<string, string> Pairs(byte[] b)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in Lines(Decode(b)))
            {
                var line = raw.Trim('\0', ' ', '\t', '\u3000');
                int comma = line.IndexOf(',');
                if (comma < 1 || line.StartsWith("//", StringComparison.Ordinal)) continue;
                var key = line.Substring(0, comma).Trim();
                if (!d.ContainsKey(key)) d[key] = Clean(line.Substring(comma + 1));
            }
            return d;
        }

        public static string Get(this Dictionary<string, string> d, params string[] keys)
        {
            foreach (var k in keys) { string v; if (d.TryGetValue(k, out v) && v != "") return v; }
            return "";
        }
        public static int Number(this Dictionary<string, string> d, string key, int other)
        {
            int n;
            return int.TryParse(d.Get(key).TrimStart('+'), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n) ? n : other;
        }

        /// <summary>One line, without control characters.</summary>
        public static string Clean(string s) { return new string((s ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim(); }
        public static string Cut(string s, int most) { return s.Length <= most ? s : s.Substring(0, most - 1) + "…"; }

        /// <summary>For comparing and searching: width, case and kana type don't matter.</summary>
        public static string Fold(string s)
        {
            try { s = (s ?? "").Normalize(NormalizationForm.FormKC); } catch (ArgumentException) { }
            var b = new StringBuilder(s.Length);
            foreach (var c in s.ToLowerInvariant()) b.Append(c >= 'ァ' && c <= 'ヶ' ? (char)(c - 0x60) : c);
            return b.ToString().Trim();
        }

        /// <summary>
        /// A name as one argument of a SakuraScript tag. A package chooses its own name, so nothing in it may act as script.
        /// Inside quotes SSP takes \, % and ] as they are, and "" as one quote. But "] ends the tag even when that quote is doubled.
        /// </summary>
        public static string Argument(string s)
        {
            s = Clean(s);
            if (s.Contains("\"") && s.Contains("]")) throw new Unusable("Its name, " + Cut(s, 60) + ", has characters SSP would take as a command, so it can't be opened from here.");
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        public static string Count(int n, string one, string many = null) { return n.ToString("N0", CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many ?? one + "s"); }
    }
}
