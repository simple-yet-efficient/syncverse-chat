using System;
using System.Collections.Generic;
using System.Text;

namespace SyncVerse.Chat {
    /// <summary>
    /// Normalisation for matching, ported from syncverse-cloud's live-island name filter (moderation.ts): compatibility
    /// forms (NFKC), lower case, Latin accents, Arabic tashkeel / tatweel / letter variants, zero-width characters,
    /// Cyrillic and Greek look-alikes (plus a few Latin letters NFKD does not decompose: ƒ ı ł ø đ). Then a substitution map (leetspeak or Arabizi digits) and "letters only".
    /// </summary>
    public static class TextFold {
        /// <summary>Leetspeak digits and symbols to Latin letters.</summary>
        public static readonly IReadOnlyDictionary<char, string> Leet = new Dictionary<char, string> {
            ['0'] = "o", ['1'] = "i", ['3'] = "e", ['4'] = "a", ['5'] = "s", ['6'] = "g", ['7'] = "t", ['8'] = "b", ['9'] = "g",
            ['@'] = "a", ['$'] = "s", ['!'] = "i", ['|'] = "i", ['+'] = "t", ['€'] = "e", ['£'] = "l",
        };

        /// <summary>Arabizi (Arabic chat alphabet): 3→a, 7→h, 5→kh, 2→a, 8→gh, 9→q.</summary>
        public static readonly IReadOnlyDictionary<char, string> Arabizi = new Dictionary<char, string> {
            ['2'] = "a", ['3'] = "a", ['5'] = "kh", ['7'] = "h", ['8'] = "gh", ['9'] = "q", ['@'] = "a", ['$'] = "s", ['0'] = "o", ['1'] = "i",
        };

        static readonly Dictionary<char, char> LookAlike = new Dictionary<char, char> {
            ['а'] = 'a', ['в'] = 'b', ['е'] = 'e', ['ё'] = 'e', ['к'] = 'k', ['м'] = 'm', ['н'] = 'h', ['о'] = 'o', ['р'] = 'p',
            ['с'] = 'c', ['т'] = 't', ['у'] = 'y', ['х'] = 'x', ['і'] = 'i', ['ї'] = 'i', ['ј'] = 'j', ['ѕ'] = 's',
            ['α'] = 'a', ['β'] = 'b', ['ε'] = 'e', ['η'] = 'n', ['ι'] = 'i', ['κ'] = 'k', ['ν'] = 'v', ['ο'] = 'o', ['ρ'] = 'p',
            ['τ'] = 't', ['υ'] = 'u', ['χ'] = 'x',
            ['ƒ'] = 'f', ['ı'] = 'i', ['ł'] = 'l', ['ø'] = 'o', ['đ'] = 'd',
        };

        /// <summary>Lower case, compatibility forms, accents, Arabic variants, tashkeel, tatweel, zero-width, look-alikes.</summary>
        public static string Fold (string raw) {
            if (string.IsNullOrEmpty (raw)) return string.Empty;
            string s = Normalize (raw, NormalizationForm.FormKC).ToLowerInvariant ();
            s = Normalize (s, NormalizationForm.FormD);
            var sb = new StringBuilder (s.Length);
            foreach (char c in s) {
                if (c >= '̀' && c <= 'ͯ') continue; // combining accents
                if ((c >= 'ً' && c <= 'ٟ') || c == 'ٰ' || c == 'ـ') continue; // tashkeel, superscript alef, tatweel
                if ((c >= '​' && c <= '‏') || c == '⁠' || c == '﻿') continue; // zero-width, direction marks
                switch (c) {
                    case 'أ': case 'إ': case 'آ': case 'ٱ': sb.Append ('ا'); continue; // alef variants → ا
                    case 'ة': sb.Append ('ه'); continue; // ة → ه
                    case 'ى': sb.Append ('ي'); continue; // ى → ي
                    case 'ؤ': sb.Append ('و'); continue; // ؤ → و
                    case 'ئ': sb.Append ('ي'); continue; // ئ → ي
                }
                sb.Append (LookAlike.TryGetValue (c, out var latin) ? latin : c);
            }
            return Normalize (sb.ToString (), NormalizationForm.FormC);
        }

        /// <summary>Folds, applies <paramref name="map"/>, and keeps letters only (the map runs first so "a55" is "ass").</summary>
        public static string Letters (string raw, IReadOnlyDictionary<char, string> map) {
            var folded = Fold (raw);
            var sb = new StringBuilder (folded.Length);
            foreach (char c in folded) {
                if (map != null && map.TryGetValue (c, out var sub)) sb.Append (sub);
                else if (char.IsLetter (c)) sb.Append (c);
            }
            return sb.ToString ();
        }

        /// <summary>Collapses runs of the same character: "fuuuck" → "fuck", "ass" → "as".</summary>
        public static string Collapse (string s) {
            if (string.IsNullOrEmpty (s)) return string.Empty;
            var sb = new StringBuilder (s.Length);
            char prev = '\0';
            for (int i = 0; i < s.Length; i++) {
                if (i > 0 && s[i] == prev) continue;
                sb.Append (s[i]);
                prev = s[i];
            }
            return sb.ToString ();
        }

        // Some runtimes ship without normalisation data (e.g. .NET with InvariantGlobalization). Fall back to a small
        // manual fold of full-width ASCII so matching still works on the common evasions.
        static string Normalize (string s, NormalizationForm form) {
            try {
                return s.Normalize (form);
            } catch (Exception) {
                if (form != NormalizationForm.FormKC) return s;
                var sb = new StringBuilder (s.Length);
                foreach (char c in s) sb.Append (c >= '！' && c <= '～' ? (char) (c - 0xfee0) : c);
                return sb.ToString ();
            }
        }

        internal static bool IsSingleLetter (string s) {
            return s.Length == 1 || (s.Length == 2 && char.IsSurrogatePair (s, 0));
        }
    }
}
