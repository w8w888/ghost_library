// Folder names old ghosts can open. A ghost's own DLLs usually open their files the old way, in the language Windows
// is set to. If that can't write the folder's name, the ghost can't find its scripts and stays invisible and silent.
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace GhostLibrary
{
    static class Plain
    {
        public const string NoteFile = "folder name changed.txt";

        /// <summary>Whether the old text setting can write this name exactly.</summary>
        public static bool Fits(string folder, Encoding old) { return old.GetString(old.GetBytes(folder)) == folder; }

        /// <summary>The folder to install a ghost to: its own if this PC's old programs can open it, or else one in plain letters.</summary>
        public static string For(string folder) { return folder == "" || Fits(folder, Encoding.Default) ? folder : Name(folder); }

        const string Kana = "あaいiうuえeおoかkaきkiくkuけkeこkoがgaぎgiぐguげgeごgoさsaしshiすsuせseそsoざzaじjiずzuぜzeぞzoたtaちchiつtsuてteとto"
            + "だdaぢjiづzuでdeどdoなnaにniぬnuねneのnoはhaひhiふfuへheほhoばbaびbiぶbuべbeぼboぱpaぴpiぷpuぺpeぽpoまmaみmiむmuめmeもmo"
            + "やyaゆyuよyoらraりriるruれreろroわwaゐiゑeをoんnゔvuゎwaゕkaゖke";
        static string Sound(char c) { int at = Kana.IndexOf(c); return at < 0 || c < 128 ? "" : new string(Kana.Skip(at + 1).TakeWhile(x => x < 128).ToArray()); }

        /// <summary>The name in plain letters: kana as it sounds. If anything else is lost, a few characters keep it apart from other names.</summary>
        public static string Name(string folder)
        {
            var s = folder;
            try { s = s.Normalize(NormalizationForm.FormKC); } catch (ArgumentException) { }
            var b = new StringBuilder();
            bool twice = false, lost = false;
            char before = '\0';
            foreach (var x in s)
            {
                var c = x >= 'ァ' && x <= 'ヶ' ? (char)(x - 0x60) : x;
                var sound = Sound(c);
                int little = "ゃゅょ".IndexOf(c), vowel = "ぁぃぅぇぉ".IndexOf(c);
                if (c == 'っ') { twice = true; continue; }
                if (c == 'ー') continue;
                if (little >= 0)
                {
                    bool joins = b.Length > 1 && b[b.Length - 1] == 'i' && Sound(before) != "";
                    if (joins) b.Length--;
                    sound = (joins && "しちじぢ".IndexOf(before) >= 0 ? "" : "y") + "auo"[little];
                }
                else if (vowel >= 0)
                {
                    if (b.Length > 0 && "ふゔてで".IndexOf(before) >= 0) b.Length--;         // ふぁ is fa
                    sound = "aiueo"[vowel].ToString();
                }
                else if (c < 128 && (char.IsLetterOrDigit(c) || c == '-' || c == '.')) sound = c.ToString();
                else if (sound == "" && char.IsLetterOrDigit(c)) lost = true;
                else if (sound == "") sound = "_";
                if (twice && sound != "" && char.IsLetter(sound[0]) && "aiueo".IndexOf(sound[0]) < 0) b.Append(sound[0] == 'c' ? 't' : sound[0]);
                twice = false;
                b.Append(sound);
                before = c;
            }
            var name = Regex.Replace(b.ToString(), "_+", "_").Trim('_', '.', '-', ' ');
            if (name.Length > 40) { name = name.Substring(0, 40).TrimEnd('_', '.', '-'); lost = true; }
            if (name == "") { name = "ghost"; lost = true; }
            if (lost || !Box.SafeName(name + "/x"))
                using (var m = MD5.Create()) name += "_" + BitConverter.ToString(m.ComputeHash(Encoding.UTF8.GetBytes(folder)), 0, 2).Replace("-", "").ToLowerInvariant();
            return name;
        }

        /// <summary>What's written in the ghost's folder, so nobody has to wonder where the name came from.</summary>
        public static string Note(string ghost, string original, string now, string package)
        {
            return string.Join("\r\n",
                "Why this folder has a different name",
                "",
                "Ghost:            " + ghost,
                "Original folder:  " + original,
                "This folder:      " + now,
                "Installed from:   " + package,
                "",
                "Many ghosts, especially older ones, open their own files in an old way that only works with folder names",
                "in the language Windows is set to. This computer's setting can't write the original folder name, so the",
                "ghost might not have found its own scripts, and would then have stayed invisible and silent.",
                "",
                "That's why it was given a folder name in plain letters. The ghost's name, pictures and scripts are the same.",
                "The package it was installed from wasn't changed.",
                "");
        }
    }
}
