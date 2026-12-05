using System;
using System.Collections.Generic;
using System.Text;

namespace SyncVerse.Chat {
    /// <summary>
    /// Default chat filter: English and Arabic insults and slurs, leetspeak ("f4gg0t"), Arabizi ("kos 2mak", "7mar"),
    /// look-alike letters, accents, tashkeel, zero-width tricks, stretched letters ("fuuuck") and spaced-out letters
    /// ("f u c k"). Ported from the SyncVerse live-island name filter and adapted to sentences:
    /// <list type="bullet">
    /// <item>"anywhere" entries match inside a word ("motherfucker"), and when two or three neighbouring words spell one
    /// exactly ("kill your self");</item>
    /// <item>"word" entries match whole words only, because they hide inside harmless words ("ass" in "class", "نيك" in
    /// "نيكول");</item>
    /// <item>an allow list wins over both ("Scunthorpe", "therapist", "shiitake").</item>
    /// </list>
    /// Offending words are replaced with asterisks (Mask) or the whole line is refused (Block). Lists are per instance:
    /// add your own with <see cref="AddAnywhere"/>, <see cref="AddWords"/> and <see cref="AddAllowed"/>.
    /// No list is perfect; pair this with reporting and the master client's mute (SyncVerseChat.MuteForEveryone).
    /// </summary>
    public sealed class ProfanityFilter : IChatFilter {
        public enum Mode {
            Mask,
            Block,
        }

        public const string DefaultBlockMessage = "Let's keep the chat friendly.";

        static readonly string[] AnywhereEn = {
            "fuck", "fuk", "fck", "shit", "cunt", "nigg", "niga", "faggot", "whore", "slut", "bitch", "pussy", "porn", "hitler",
            "asshole", "bastard", "retard", "dickhead", "motherf", "wanker", "killyourself", "suckit", "suckmy", "yousuck",
            "sucksdick", "blowjob", "cocksuck", "rapist",
        };
        static readonly string[] WordsEn = {
            "ass", "arse", "rape", "nazi", "dick", "cock", "fag", "kys", "twat", "tit", "tits", "cum", "sex", "nude", "hoe",
        };
        static readonly string[] MildEn = { "suck", "sucks", "sucker", "idiot", "moron", "loser", "stupid", "dumb" };
        static readonly string[] AnywhereAr = { "شرموط", "قحب", "منيوك", "متناك", "يلعن", "لوطي", "عرص", "كسمك", "كس امك", "ابن الكلب", "ابن الحرام" };
        static readonly string[] WordsAr = { "كس", "زب", "طيز", "نيك", "انيك", "خول", "تفو", "زق", "خرا", "خره" };
        static readonly string[] MildAr = { "كلب", "حمار", "حقير", "وسخ", "غبي", "حيوان", "واطي" };
        static readonly string[] AnywhereArabizi = { "sharmot", "sharmut", "kahba", "manyok", "manyak", "metnak", "kosomak", "kosommak", "yel3an" };
        static readonly string[] WordsArabizi = { "kos", "kus", "zib", "teez", "tiz", "ayri", "khawal", "ahba", "khara" };
        static readonly string[] MildArabizi = { "kalb", "hmar", "himar", "wati" };
        /// <summary>Real words that contain an "anywhere" entry.</summary>
        static readonly string[] AllowedDefault = {
            "scunthorpe", "therapist", "therapists", "shiitake", "niggle", "niggles", "niggling", "snigger", "sniggers", "sniggering",
            "retardant", "retardants", "cockpit", "cocktail", "cocktails", "hancock", "peacock", "shuttlecock", "dickens", "pussycat",
        };

        sealed class Lists {
            public readonly HashSet<string> Anywhere = new HashSet<string> ();
            public readonly HashSet<string> Words = new HashSet<string> ();
            public readonly HashSet<string> WordsCollapsed = new HashSet<string> ();
        }

        /// <summary>What to do with a matching outgoing line. Default Mask.</summary>
        public Mode Outgoing { get; set; } = Mode.Mask;
        /// <summary>What to do with a matching incoming line. Default Mask.</summary>
        public Mode Incoming { get; set; } = Mode.Mask;
        public string BlockMessage { get; set; } = DefaultBlockMessage;
        public char MaskChar { get; set; } = '*';

        readonly Lists leet = new Lists ();
        readonly Lists arabizi = new Lists ();
        readonly HashSet<string> allowed = new HashSet<string> ();

        /// <param name="includeMildInsults">Also match "stupid", "idiot", "loser", "sucks", "كلب", "حمار"… (on by default, like the name filter).</param>
        public ProfanityFilter (bool includeMildInsults = true) {
            Add (leet, AnywhereEn, TextFold.Leet, true);
            Add (leet, AnywhereAr, TextFold.Leet, true);
            Add (leet, WordsEn, TextFold.Leet, false);
            Add (leet, WordsAr, TextFold.Leet, false);
            Add (arabizi, AnywhereArabizi, TextFold.Arabizi, true);
            Add (arabizi, WordsArabizi, TextFold.Arabizi, false);
            if (includeMildInsults) {
                Add (leet, MildEn, TextFold.Leet, false);
                Add (leet, MildAr, TextFold.Leet, false);
                Add (arabizi, MildArabizi, TextFold.Arabizi, false);
            }
            AddAllowed (AllowedDefault);
        }

        /// <summary>Entries matched anywhere inside a word. English/Arabic spelling; leetspeak variants are covered.</summary>
        public void AddAnywhere (params string[] entries) {
            Add (leet, entries, TextFold.Leet, true);
        }

        /// <summary>Entries matched as whole words only.</summary>
        public void AddWords (params string[] entries) {
            Add (leet, entries, TextFold.Leet, false);
        }

        /// <summary>Arabizi entries (written with 3/7/5/2 digits), matched anywhere or as whole words.</summary>
        public void AddArabizi (bool anywhere, params string[] entries) {
            Add (arabizi, entries, TextFold.Arabizi, anywhere);
        }

        /// <summary>Words that are never masked even if they contain an entry.</summary>
        public void AddAllowed (params string[] words) {
            foreach (var w in words) {
                var letters = TextFold.Letters (w, null);
                if (letters.Length > 0) allowed.Add (letters);
            }
        }

        static void Add (Lists lists, string[] entries, IReadOnlyDictionary<char, string> map, bool anywhere) {
            if (entries == null) return;
            foreach (var e in entries) {
                var letters = TextFold.Letters (e, map);
                if (letters.Length == 0) continue;
                if (anywhere) lists.Anywhere.Add (TextFold.Collapse (letters));
                else {
                    lists.Words.Add (letters);
                    lists.WordsCollapsed.Add (TextFold.Collapse (letters));
                }
            }
        }

        // ---- IChatFilter -------------------------------------------------------------

        public ChatFilterResult Filter (string text, ChatFilterContext context) {
            var masked = MaskText (text, out bool changed);
            if (!changed) return ChatFilterResult.Allow (text);
            var mode = context.Direction == ChatDirection.Outgoing ? Outgoing : Incoming;
            return mode == Mode.Block ? ChatFilterResult.Block (text, BlockMessage) : ChatFilterResult.Mask (masked);
        }

        // ---- matching ----------------------------------------------------------------

        struct Token {
            public int Start;
            public int Length;
            public string Leet;    // letters after the leet map, parts joined
            public string Arabizi; // letters after the Arabizi map, parts joined
            public List<string> LeetParts;
            public List<string> ArabiziParts;
        }

        /// <summary>True when the text contains a listed word.</summary>
        public bool Contains (string text) {
            MaskText (text, out bool changed);
            return changed;
        }

        /// <summary>
        /// True when a name should not be shown. Stricter than chat: "anywhere" entries also match across the whole name
        /// with spaces removed, like the live-island filter.
        /// </summary>
        public bool IsBlockedName (string name) {
            if (string.IsNullOrEmpty (name)) return false;
            if (Contains (name)) return true;
            return FlatHit (name, TextFold.Leet, leet) || FlatHit (name, TextFold.Arabizi, arabizi);
        }

        bool FlatHit (string raw, IReadOnlyDictionary<char, string> map, Lists lists) {
            var flat = TextFold.Letters (raw, map);
            if (flat.Length == 0 || allowed.Contains (flat)) return false;
            var collapsed = TextFold.Collapse (flat);
            foreach (var w in lists.Anywhere) if (collapsed.Contains (w)) return true;
            return WordHit (flat, lists);
        }

        /// <summary>Replaces every offending word with <see cref="MaskChar"/>. <paramref name="changed"/> tells whether any was found.</summary>
        public string MaskText (string text, out bool changed) {
            changed = false;
            if (string.IsNullOrEmpty (text)) return text ?? string.Empty;
            var tokens = Tokenize (text);
            if (tokens.Count == 0) return text;
            var hit = new bool[tokens.Count];

            // Single tokens.
            for (int i = 0; i < tokens.Count; i++) hit[i] = TokenHit (tokens[i]);

            // Runs of single letters: "f u c k", "s.u.c.k" split by spaces.
            for (int i = 0; i < tokens.Count;) {
                if (!IsSingle (tokens[i])) { i++; continue; }
                int j = i;
                var sbL = new StringBuilder ();
                var sbA = new StringBuilder ();
                while (j < tokens.Count && IsSingle (tokens[j])) { sbL.Append (tokens[j].Leet); sbA.Append (tokens[j].Arabizi); j++; }
                if (j - i > 1 && (JoinedHit (sbL.ToString (), leet) || JoinedHit (sbA.ToString (), arabizi))) {
                    for (int k = i; k < j; k++) hit[k] = true;
                }
                i = j;
            }

            // Two or three neighbouring words that spell one entry exactly: "kill your self", "كس امك".
            for (int n = 2; n <= 3; n++) {
                for (int i = 0; i + n <= tokens.Count; i++) {
                    var sbL = new StringBuilder ();
                    var sbA = new StringBuilder ();
                    for (int k = i; k < i + n; k++) { sbL.Append (tokens[k].Leet); sbA.Append (tokens[k].Arabizi); }
                    if (ExactHit (sbL.ToString (), leet) || ExactHit (sbA.ToString (), arabizi)) {
                        for (int k = i; k < i + n; k++) hit[k] = true;
                    }
                }
            }

            var chars = text.ToCharArray ();
            for (int i = 0; i < tokens.Count; i++) {
                if (!hit[i]) continue;
                changed = true;
                for (int c = tokens[i].Start; c < tokens[i].Start + tokens[i].Length; c++) {
                    if (!char.IsWhiteSpace (chars[c])) chars[c] = MaskChar;
                }
            }
            return changed ? new string (chars) : text;
        }

        static bool IsSingle (Token t) {
            return t.LeetParts.Count == 1 && TextFold.IsSingleLetter (t.Leet);
        }

        bool TokenHit (Token t) {
            return PartsHit (t.Leet, t.LeetParts, leet) || PartsHit (t.Arabizi, t.ArabiziParts, arabizi);
        }

        bool PartsHit (string joined, List<string> parts, Lists lists) {
            if (joined.Length == 0) return false;
            if (allowed.Contains (joined)) return false;
            if (JoinedHit (joined, lists)) return true;
            if (parts.Count > 1) {
                for (int i = 0; i < parts.Count; i++) {
                    if (!allowed.Contains (parts[i]) && WordHit (parts[i], lists)) return true;
                }
            }
            return false;
        }

        bool JoinedHit (string joined, Lists lists) {
            if (joined.Length == 0 || allowed.Contains (joined)) return false;
            var collapsed = TextFold.Collapse (joined);
            foreach (var w in lists.Anywhere) if (collapsed.Contains (w)) return true;
            return WordHit (joined, lists);
        }

        bool ExactHit (string joined, Lists lists) {
            if (joined.Length == 0 || allowed.Contains (joined)) return false;
            return lists.Anywhere.Contains (TextFold.Collapse (joined)) || lists.Words.Contains (joined);
        }

        /// <summary>
        /// Whole-word match. Exact spelling, or a plural/verb "s", or a stretched spelling ("asss") — the collapsed form
        /// only counts when the word really had repeated letters, so "as" does not match "ass".
        /// </summary>
        static bool WordHit (string word, Lists lists) {
            if (lists.Words.Contains (word)) return true;
            if (word.Length > 2 && word[word.Length - 1] == 's' && lists.Words.Contains (word.Substring (0, word.Length - 1))) return true;
            var collapsed = TextFold.Collapse (word);
            if (collapsed.Length == word.Length) return false;
            if (lists.WordsCollapsed.Contains (collapsed)) return true;
            return collapsed.Length > 2 && collapsed[collapsed.Length - 1] == 's' && lists.WordsCollapsed.Contains (collapsed.Substring (0, collapsed.Length - 1));
        }

        static List<Token> Tokenize (string text) {
            var tokens = new List<Token> ();
            int i = 0;
            while (i < text.Length) {
                while (i < text.Length && char.IsWhiteSpace (text[i])) i++;
                int start = i;
                while (i < text.Length && !char.IsWhiteSpace (text[i])) i++;
                if (i == start) break;
                var raw = text.Substring (start, i - start);
                var leetParts = Parts (raw, TextFold.Leet);
                var arabiziParts = Parts (raw, TextFold.Arabizi);
                tokens.Add (new Token {
                    Start = start,
                    Length = i - start,
                    LeetParts = leetParts,
                    ArabiziParts = arabiziParts,
                    Leet = string.Concat (leetParts),
                    Arabizi = string.Concat (arabiziParts),
                });
            }
            return tokens;
        }

        /// <summary>
        /// Sentence punctuation around a word ("ass!", "(idiot)") is not leetspeak; symbols inside a word ("sh!t") and
        /// leading/trailing "$" or "@" ("a$$", "@ss") still are.
        /// </summary>
        static string TrimPunctuation (string raw) {
            int start = 0, end = raw.Length;
            while (start < end && "([{\"'«“‘¿¡".IndexOf (raw[start]) >= 0) start++;
            while (end > start && ".,;:!?)]}\"'»”’…|؟،؛".IndexOf (raw[end - 1]) >= 0) end--;
            return raw.Substring (start, end - start);
        }

        /// <summary>Letter runs of one token after folding and mapping; runs of single letters ("s.u.c.k") are joined.</summary>
        static List<string> Parts (string raw, IReadOnlyDictionary<char, string> map) {
            var folded = TextFold.Fold (TrimPunctuation (raw));
            var parts = new List<string> ();
            var current = new StringBuilder ();
            foreach (char c in folded) {
                if (map.TryGetValue (c, out var sub)) current.Append (sub);
                else if (char.IsLetter (c)) current.Append (c);
                else if (current.Length > 0) { parts.Add (current.ToString ()); current.Clear (); }
            }
            if (current.Length > 0) parts.Add (current.ToString ());
            if (parts.Count < 2) return parts;
            var joined = new List<string> ();
            var run = new StringBuilder ();
            foreach (var p in parts) {
                if (p.Length == 1) { run.Append (p); continue; }
                if (run.Length > 0) { joined.Add (run.ToString ()); run.Clear (); }
                joined.Add (p);
            }
            if (run.Length > 0) joined.Add (run.ToString ());
            return joined;
        }
    }
}
