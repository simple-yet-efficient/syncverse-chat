using System.Collections.Generic;

namespace SyncVerse.Chat {
    /// <summary>
    /// Rebuilds the chat history a late joiner receives from the buffered log. Pages arrive in log order, which is not
    /// chronological once the master's ring has wrapped (LastBufferedRPC keeps the original log position), so lines are
    /// keyed by their global index and read back sorted. A page replaces whatever an older copy of the same slot said.
    /// </summary>
    public sealed class ChatHistoryReplay {
        readonly SortedDictionary<uint, ChatMessage> lines = new SortedDictionary<uint, ChatMessage> ();
        readonly HashSet<ulong> seen = new HashSet<ulong> ();

        public int Count => lines.Count;

        public void AddPage (uint firstIndex, IReadOnlyList<ChatMessage> messages) {
            for (int i = 0; i < messages.Count; i++) lines[firstIndex + (uint) i] = messages[i];
        }

        /// <summary>Lines oldest first, de-duplicated by (sender, seq).</summary>
        public List<ChatMessage> Ordered () {
            var result = new List<ChatMessage> (lines.Count);
            seen.Clear ();
            foreach (var pair in lines) {
                if (seen.Add (Key (pair.Value))) result.Add (pair.Value);
            }
            return result;
        }

        public void Clear () {
            lines.Clear ();
        }

        public static ulong Key (ChatMessage m) {
            return ((ulong) m.SenderId << 32) | m.Seq;
        }
    }
}
