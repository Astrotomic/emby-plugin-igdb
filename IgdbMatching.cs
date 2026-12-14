using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Emby.IGDB
{
    internal static class IgdbMatching
    {
        private static readonly Dictionary<string, string> Extensions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".nes"] = "nes", [".sfc"] = "snes", [".smc"] = "snes",
            [".gb"] = "gb", [".gbc"] = "gbc", [".gba"] = "gba",
            [".n64"] = "n64", [".z64"] = "n64", [".v64"] = "n64",
            [".nds"] = "nds", [".sms"] = "sms", [".gg"] = "gg",
            [".md"] = "genesis", [".gen"] = "genesis",
            [".a26"] = "a2600", [".a78"] = "a7800",
            [".lnx"] = "lynx", [".pce"] = "pce",
            [".ws"] = "ws", [".wsc"] = "wsc"
        };

        // Exact aliases only. Never infer a platform from an arbitrary filename substring.
        private static readonly Dictionary<string, string> Platforms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["nes"] = "nes", ["nintendo entertainment system"] = "nes", ["famicom"] = "nes",
            ["snes"] = "snes", ["super nintendo entertainment system"] = "snes", ["super famicom"] = "snes",
            ["gb"] = "gb", ["game boy"] = "gb",
            ["gbc"] = "gbc", ["game boy color"] = "gbc",
            ["gba"] = "gba", ["game boy advance"] = "gba",
            ["n64"] = "n64", ["nintendo 64"] = "n64",
            ["nds"] = "nds", ["nintendo ds"] = "nds", ["ds"] = "nds",
            ["sms"] = "sms", ["sega master system"] = "sms", ["master system"] = "sms",
            ["gg"] = "gg", ["game gear"] = "gg", ["sega game gear"] = "gg",
            ["genesis"] = "genesis", ["sega genesis"] = "genesis", ["mega drive"] = "genesis", ["sega mega drive"] = "genesis",
            ["a2600"] = "a2600", ["atari 2600"] = "a2600",
            ["a7800"] = "a7800", ["atari 7800"] = "a7800",
            ["lynx"] = "lynx", ["atari lynx"] = "lynx",
            ["pce"] = "pce", ["pc engine"] = "pce", ["turbografx-16"] = "pce", ["turbografx 16"] = "pce",
            ["ws"] = "ws", ["wonderswan"] = "ws",
            ["wsc"] = "wsc", ["wonderswan color"] = "wsc"
        };

        private static readonly Regex RomSuffix = new Regex(
            @"\s*(?:\((?:[A-Za-z]{1,3}(?:\s*[,;+]\s*[A-Za-z]{1,3})*|Europe|USA|Japan|World|Germany|France|English|Rev\s*[A-Za-z0-9.]+)\)|\[(?:!|b\d*|f\d*|h\d*|o\d*|t\d*|a\d*|p\d*|T[+-][A-Za-z0-9]+)\])\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        internal static string ResolvePlatform(string path, string system, out string reason)
        {
            var signals = new List<string>();
            var ext = Path.GetExtension(path ?? "");
            if (Extensions.TryGetValue(ext, out var fromExt)) signals.Add(fromExt);
            if (!string.IsNullOrWhiteSpace(system))
            {
                if (Platforms.TryGetValue(system.Trim(), out var fromSystem)) signals.Add(fromSystem);
                else { reason = "unrecognized Emby game system: " + system; return null; }
            }
            var directory = Path.GetDirectoryName((path ?? "").Replace('\\', '/')) ?? "";
            foreach (var segment in directory.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
                if (Platforms.TryGetValue(segment.Trim(), out var fromDirectory)) signals.Add(fromDirectory);
            if (signals.Distinct(StringComparer.Ordinal).Count() > 1)
            { reason = "conflicting platform signals: " + string.Join(", ", signals); return null; }
            if (signals.Count == 0)
            { reason = "platform unavailable (no recognized extension, game system or directory)"; return null; }
            reason = null;
            return signals[0];
        }

        internal static bool SupportsPlatform(IgdbGame game, string platform) =>
            (game.Platforms ?? new List<IgdbNamed>()).Any(p =>
                p != null && !string.IsNullOrWhiteSpace(p.Name) &&
                Platforms.TryGetValue(p.Name.Trim(), out var mapped) && mapped == platform);

        internal static bool TitleEquals(string a, string b) =>
            NormalizeTitle(a) == NormalizeTitle(b) ||
            NormalizeGermanTitle(a) == NormalizeGermanTitle(b);

        private static string StripRomSuffixes(string value)
        {
            var text = value ?? "";
            string old;
            do { old = text; text = RomSuffix.Replace(text, ""); } while (old != text);
            return text;
        }

        private static string NormalizeTitle(string title) => Normalize(title, false);
        private static string NormalizeGermanTitle(string title) => Normalize(title, true);

        private static string Normalize(string title, bool transliterate)
        {
            if (string.IsNullOrWhiteSpace(title)) return "";
            var input = StripRomSuffixes(title).Trim().ToLowerInvariant();
            if (transliterate)
                input = input.Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss");
            else input = input.Replace("ß", "ss");
            input = input.Normalize(NormalizationForm.FormD);
            var buffer = new StringBuilder(input.Length);
            foreach (var c in input)
            {
                var category = CharUnicodeInfo.GetUnicodeCategory(c);
                if (category == UnicodeCategory.NonSpacingMark || category == UnicodeCategory.SpacingCombiningMark) continue;
                if (c == '&') { buffer.Append(" and "); continue; }
                if (c == '\'' || c == '’' || c == '‘' || c == '"' || c == '“' || c == '”') continue;
                if (char.IsLetterOrDigit(c)) buffer.Append(c);
                else buffer.Append(' ');
            }
            return Regex.Replace(buffer.ToString(), @"\s+", " ").Trim();
        }

        internal static string DescribeCandidates(IEnumerable<IgdbGame> games) =>
            string.Join("; ", games.Take(20).Select(g =>
                "id=" + g.Id + " title=" + g.Name + " year=" + IgdbClient.Year(g) +
                " platforms=[" + string.Join(",", (g.Platforms ?? new List<IgdbNamed>()).Select(p => p.Name)) +
                "] url=https://www.igdb.com/games/" + g.Slug));
    }
}
