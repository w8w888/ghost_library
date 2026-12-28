// Japanese ghosts whose script engine (SHIORI) never says its text is Shift_JIS. SSP then reads it in the language Windows
// is set to, so on an English PC it comes out as symbols, and no setting in SSP changes that. They're installed with
// plugin/shift_jis.c between SSP and the engine. It adds the missing line, and leaves answers that have one alone.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace GhostLibrary
{
    /// <summary>What a ghost needs so its Japanese can be read: files to add to its ghost/master, and its descript.txt with the helper named in it.</summary>
    class Charset
    {
        public const string Helper = "shift_jis.dll", ListFile = "shift_jis.txt";
        const string Master = "ghost/master/";
        public byte[] Dll, List, Descript;

        // Packed engines (UPX) can't be read, so these and one other are known by the start of their MD5: the 48 KAWARI, AYA and others among
        // 3,882 packages that don't name a charset, or, for some KAWARI, may not. Unpacked ones are read instead.
        static readonly HashSet<string> quiet = new HashSet<string>((
            "0795503b5c64 0feb1111bc63 103010f99483 118d5bb9e5d9 1353d4f295b7 1473d2a96c8c 1607465bb1e3 20d05f875be8 "
            + "23643fa5645f 38668a2c4836 3e0f18b50d7f 3e3c66b44fca 405cc87c91aa 417907dda591 4eba55dca01f 501869b338c1 "
            + "5e2161cdf6d2 632954af5f85 66379d8b546a 67f0624e021d 6d99e6751ce9 70270cc0053a 735bcf38a6d2 73cc9d107e1f "
            + "7671a8cb5fcd 7724b813b527 81a02afcd5c2 8765db759727 89007c5ffdd4 91a7504cb16b 9261441c5f42 96783b98a8f8 "
            + "a2e2f7b3da18 ab303fd93cae ac797ae71b3e ad58b7c0d00e aeb29982a08a b00cb37affc3 bc54fe785a10 bfeef330cf31 "
            + "c537da25a03f d18882c2ffce d96f83089aa2 df3dd0f37035 e43e999a73ad e8bed936f1c3 f087b4773468 85fdf5a02adf").Split(' '));

        /// <summary>Null if the ghost doesn't need it, or if it can't be told.</summary>
        public static Charset For(View v, Encoding old)
        {
            if (old.CodePage == 932 || v.Has(Master + Helper) || v.Has(Master + ListFile)) return null;
            var d = v.Read(Master + "descript.txt");
            if (d == null || d.Length > 1 && (d[0] == 0xFF && d[1] == 0xFE || d[0] == 0xFE && d[1] == 0xFF)) return null;
            var engine = v.Pairs(Master + "descript.txt").Get("shiori");
            if (engine == "") engine = "shiori.dll";
            if (engine.IndexOfAny("/\\:".ToCharArray()) >= 0 || Encoding.UTF8.GetByteCount(engine) > 250) return null;
            var b = v.Read(Master + engine);
            var has = Exports(b);
            if (!has.Contains("load") || !has.Contains("request") || has.Contains("loadu") || has.Contains("loadex") || !Quiet(b) || !Japanese(v)) return null;
            return new Charset
            {
                Dll = Resource(has.Contains("getversion") ? "shift_jis_version.dll" : Helper),
                List = new UTF8Encoding(false).GetBytes(Note(engine)),
                Descript = Named(d)
            };
        }

        static byte[] Resource(string name)
        {
            using (var s = typeof(Charset).Assembly.GetManifestResourceStream(name))
            using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
        }

        static readonly Encoding latin = Encoding.GetEncoding(28591);       // one character for each byte, so nothing else in a file changes

        /// <summary>descript.txt with the helper as its engine. Everything else stays byte for byte.</summary>
        public static byte[] Named(byte[] descript)
        {
            var s = latin.GetString(descript);
            const string line = "shiori," + Helper;
            var own = new Regex(@"^((?:\xEF\xBB\xBF)?)[ \t]*shiori[ \t]*,[^\r\n]*", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant);
            if (own.IsMatch(s)) s = own.Replace(s, "$1" + line);
            else s += (s == "" || s.EndsWith("\n", StringComparison.Ordinal) ? "" : "\r\n") + line + "\r\n";
            return latin.GetBytes(s);
        }

        /// <summary>Whether an engine doesn't name a charset in its answers, or may not.</summary>
        public static bool Quiet(byte[] dll)
        {
            using (var m = MD5.Create()) if (quiet.Contains(BitConverter.ToString(m.ComputeHash(dll), 0, 6).Replace("-", "").ToLowerInvariant())) return true;
            var s = latin.GetString(dll);
            if (s.IndexOf("UPX0", StringComparison.Ordinal) >= 0 || s.IndexOf("UPX!", StringComparison.Ordinal) >= 0) return false;       // unknown
            // Windows' own names for charsets don't count, or what it says to SAORI, its helpers
            s = Regex.Replace(s, @"[A-Z0-9]+_CHARSET|TFontCharset|Font\.Charset|SAORI/1\.0\r\n[\x20-\x7e\r\n]*", "", RegexOptions.CultureInvariant);
            return s.IndexOf("charset", StringComparison.OrdinalIgnoreCase) < 0 && s.IndexOf("c\0h\0a\0r\0s\0e\0t", StringComparison.OrdinalIgnoreCase) < 0;
        }

        static readonly Regex notText = new Regex(@"\.(dll|exe|png|bmp|gif|jpe?g|ico|cur|wav|mp3|ogg|mid|zip|nar|dat|ayc)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Whether its files have Japanese in Shift_JIS. Other languages in old encodings must be left alone.</summary>
        static bool Japanese(View v)
        {
            return v.Names.Where(n => n.StartsWith(Master, StringComparison.OrdinalIgnoreCase) && !notText.IsMatch(n) && v.Box.Weight(v.Root + n) < 4 << 20)
                .OrderBy(n => n.Split('/').Length).Take(60).Any(n => Japanese(v.Read(n)));
        }
        public static bool Japanese(byte[] b)
        {
            if (b == null) return false;
            try { new UTF8Encoding(false, true).GetString(b); return false; } catch (DecoderFallbackException) { }
            string s;
            try { s = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(b); } catch (DecoderFallbackException) { return false; }
            return s.Count(c => c >= 'ぁ' && c <= 'ん') >= 3;
        }

        /// <summary>The names of the functions a 32-bit DLL offers. Empty for anything else. It's only read, never run.</summary>
        public static HashSet<string> Exports(byte[] b)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                if (b == null || b[0] != 'M' || b[1] != 'Z') return names;
                int pe = BitConverter.ToInt32(b, 60);
                if (BitConverter.ToInt32(b, pe) != 0x4550 || BitConverter.ToUInt16(b, pe + 4) != 0x14C) return names;
                int sections = BitConverter.ToUInt16(b, pe + 6), first = pe + 24 + BitConverter.ToUInt16(b, pe + 20);
                Func<int, int> at = a =>
                {
                    for (int i = 0; i < sections; i++)
                    {
                        int h = first + 40 * i, start = BitConverter.ToInt32(b, h + 12);
                        if (a >= start && a < start + Math.Max(BitConverter.ToInt32(b, h + 8), BitConverter.ToInt32(b, h + 16))) return a - start + BitConverter.ToInt32(b, h + 20);
                    }
                    throw new IndexOutOfRangeException();
                };
                int table = at(BitConverter.ToInt32(b, pe + 24 + 96)), count = Math.Min(BitConverter.ToInt32(b, table + 24), 2000), list = at(BitConverter.ToInt32(b, table + 32));
                for (int i = 0; i < count; i++)
                {
                    int from = at(BitConverter.ToInt32(b, list + 4 * i)), to = Array.IndexOf(b, (byte)0, from);
                    names.Add(Encoding.ASCII.GetString(b, from, to - from));
                }
            }
            catch (IndexOutOfRangeException) { }       // damaged
            catch (ArgumentException) { }
            return names;
        }

        /// <summary>shift_jis.txt: the engine's name for the helper, then an explanation for people.</summary>
        static string Note(string engine)
        {
            return string.Join("\r\n",
                engine,
                "",
                "The line above names this ghost's own script engine. Please leave it first.",
                "",
                "Why these files are here",
                "This ghost speaks Japanese in an old text format, Shift_JIS, but its script engine doesn't always tell SSP so.",
                "SSP then reads it in the language Windows is set to, and the Japanese comes out as symbols.",
                "shift_jis.dll passes everything between SSP and the ghost's own engine, and adds \"Charset: Shift_JIS\" where it's missing.",
                "Nothing the ghost says is changed.",
                "",
                "To undo it: close SSP and change the line \"shiori," + Helper + "\" in descript.txt to \"shiori," + engine + "\".",
                "Then delete shift_jis.dll and this file.",
                "");
        }
    }
}
