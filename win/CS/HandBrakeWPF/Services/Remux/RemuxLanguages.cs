// --------------------------------------------------------------------------------------------------------------------
// <copyright file="RemuxLanguages.cs" company="HandBrake Project (http://handbrake.fr)">
//   This file is part of the HandBrake source code - It may be used under the terms of the GNU General Public License.
// </copyright>
// <summary>
//   ISO 639-2 language codes for track tagging.
// </summary>
// --------------------------------------------------------------------------------------------------------------------

namespace HandBrakeWPF.Services.Remux
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    public static class RemuxLanguages
    {
        // code, 2-letter, English name
        private static readonly (string Code, string Short, string Name)[] Table =
        {
            ("und", "", "Undetermined"),
            ("eng", "en", "English"), ("fre", "fr", "French"), ("spa", "es", "Spanish"), ("ger", "de", "German"),
            ("ita", "it", "Italian"), ("por", "pt", "Portuguese"), ("dut", "nl", "Dutch"), ("swe", "sv", "Swedish"),
            ("nor", "no", "Norwegian"), ("dan", "da", "Danish"), ("fin", "fi", "Finnish"), ("ice", "is", "Icelandic"),
            ("pol", "pl", "Polish"), ("cze", "cs", "Czech"), ("slo", "sk", "Slovak"), ("hun", "hu", "Hungarian"),
            ("rum", "ro", "Romanian"), ("bul", "bg", "Bulgarian"), ("hrv", "hr", "Croatian"), ("srp", "sr", "Serbian"),
            ("slv", "sl", "Slovenian"), ("gre", "el", "Greek"), ("tur", "tr", "Turkish"), ("rus", "ru", "Russian"),
            ("ukr", "uk", "Ukrainian"), ("heb", "he", "Hebrew"), ("ara", "ar", "Arabic"), ("per", "fa", "Persian"),
            ("hin", "hi", "Hindi"), ("tam", "ta", "Tamil"), ("tel", "te", "Telugu"), ("ben", "bn", "Bengali"),
            ("tha", "th", "Thai"), ("vie", "vi", "Vietnamese"), ("ind", "id", "Indonesian"), ("may", "ms", "Malay"),
            ("fil", "tl", "Filipino"), ("chi", "zh", "Chinese"), ("jpn", "ja", "Japanese"), ("kor", "ko", "Korean"),
            ("cat", "ca", "Catalan"), ("baq", "eu", "Basque"), ("glg", "gl", "Galician"), ("est", "et", "Estonian"),
            ("lav", "lv", "Latvian"), ("lit", "lt", "Lithuanian"), ("lat", "la", "Latin"), ("wel", "cy", "Welsh"),
            ("gle", "ga", "Irish"), ("afr", "af", "Afrikaans"), ("swa", "sw", "Swahili"), ("zxx", "", "No linguistic content"),
        };

        private static readonly Dictionary<string, string> Lookup = BuildLookup();

        public static IReadOnlyList<string> Codes { get; } = Table.Select(t => t.Code).ToList();

        public static string Describe(string code)
        {
            var hit = Table.FirstOrDefault(t => t.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
            return hit.Code == null ? code : $"{hit.Code} - {hit.Name}";
        }

        /// <summary>Returns the ISO 639-2/B code for a 2- or 3-letter code or English name, or null.</summary>
        public static string ToIso639_2(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            return Lookup.TryGetValue(text.Trim(), out string code) ? code : null;
        }

        private static Dictionary<string, string> BuildLookup()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in Table)
            {
                if (t.Code == "und" || t.Code == "zxx") continue;
                d[t.Code] = t.Code;
                d[t.Name] = t.Code;
                if (!string.IsNullOrEmpty(t.Short)) d[t.Short] = t.Code;
            }

            // ISO 639-2/T aliases
            string[,] aliases =
            {
                { "fra", "fre" }, { "deu", "ger" }, { "nld", "dut" }, { "ces", "cze" }, { "slk", "slo" }, { "ron", "rum" },
                { "ell", "gre" }, { "fas", "per" }, { "zho", "chi" }, { "msa", "may" }, { "isl", "ice" }, { "eus", "baq" },
                { "cym", "wel" }, { "nob", "nor" }, { "nno", "nor" }, { "pt-br", "por" }, { "pob", "por" },
            };
            for (int i = 0; i < aliases.GetLength(0); i++) d[aliases[i, 0]] = aliases[i, 1];
            return d;
        }
    }
}
