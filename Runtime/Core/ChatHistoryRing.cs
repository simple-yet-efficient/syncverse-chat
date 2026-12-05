using System;
using System.Collections.Generic;

namespace SyncVerse.Chat {
    /// <summary>
    /// The history the master client publishes for late joiners: the last <see cref="Capacity"/> room and channel lines,
    /// split into <see cref="Pages"/> pages of <see cref="PageSize"/>. Each page is one LastBufferedRPC on the chat view
    /// (method "SvChatH&lt;slot&gt;"), so the server's buffered log holds at most <see cref="Pages"/> entries for chat no
    /// matter how long the room lives (BUFFER_LOG_LIMIT is 1000 per room, shared with spawns and other RPCs).
    /// Line <c>i</c> lives in slot <c>(i / PageSize) % Pages</c>; when the ring wraps, a slot is overwritten in place.
    /// Pure logic: no Unity calls, so it runs in EditMode tests.
    /// </summary>
    public sealed class ChatHistoryRing {
        public const int MaxPages = 8;
        public const int MaxPageSize = 32;
        /// <summary>Pages above this many bytes drop their oldest lines (MAX_PAYLOAD is 64 KiB per frame).</summary>
        public const int MaxPageBytes = 24 * 1024;

        public int PageSize { get; }
        public int Pages { get; }
        public int Capacity => PageSize * Pages;
        /// <summary>Index the next appended line gets.</summary>
        public uint NextIndex { get; private set; }

        readonly Dictionary<uint, ChatMessage> lines = new Dictionary<uint, ChatMessage> ();
        readonly bool[] dirty;

        public ChatHistoryRing (int pageSize, int pages) {
            PageSize = Math.Max (1, Math.Min (MaxPageSize, pageSize));
            Pages = Math.Max (1, Math.Min (MaxPages, pages));
            dirty = new bool[Pages];
        }

        public static string MethodFor (int slot) {
            return "SvChatH" + slot;
        }

        public int SlotOf (uint index) {
            return (int) (index / (uint) PageSize % (uint) Pages);
        }

        /// <summary>Adds a room or channel line (whispers and system lines are ignored) and marks its page dirty.</summary>
        public bool Append (ChatMessage message) {
            if (message == null || (message.Kind != ChatKind.Room && message.Kind != ChatKind.Channel)) return false;
            uint index = NextIndex++;
            lines[index] = message;
            if (index >= (uint) Capacity) lines.Remove (index - (uint) Capacity);
            dirty[SlotOf (index)] = true;
            return true;
        }

        /// <summary>Starts over from <paramref name="recent"/> (oldest first), as a new master does with its local log.</summary>
        public void Reset (IEnumerable<ChatMessage> recent) {
            lines.Clear ();
            NextIndex = 0;
            Array.Clear (dirty, 0, dirty.Length);
            var keep = new List<ChatMessage> ();
            foreach (var m in recent) if (m != null && (m.Kind == ChatKind.Room || m.Kind == ChatKind.Channel)) keep.Add (m);
            int start = Math.Max (0, keep.Count - Capacity);
            for (int i = start; i < keep.Count; i++) Append (keep[i]);
        }

        public bool HasDirty {
            get {
                for (int i = 0; i < dirty.Length; i++) if (dirty[i]) return true;
                return false;
            }
        }

        /// <summary>Lines currently in a slot, oldest first, and the index of the first one (the page's base index).</summary>
        public List<ChatMessage> PageMessages (int slot, out uint firstIndex) {
            var result = new List<ChatMessage> (PageSize);
            firstIndex = 0;
            if (NextIndex == 0) return result;
            // The newest page that maps to this slot.
            uint lastPage = (NextIndex - 1) / (uint) PageSize;
            uint page = lastPage - (uint) (((int) (lastPage % (uint) Pages) - slot + Pages) % Pages);
            if (page > lastPage) return result; // slot not used yet (wrapped below zero)
            firstIndex = page * (uint) PageSize;
            for (uint i = firstIndex; i < firstIndex + (uint) PageSize; i++) {
                if (lines.TryGetValue (i, out var m)) result.Add (m);
            }
            // Keep the payload far below MAX_PAYLOAD: drop the oldest lines of an oversized page.
            while (result.Count > 0 && ChatCodec.PageSize (result) > MaxPageBytes) {
                result.RemoveAt (0);
                firstIndex++;
            }
            return result;
        }

        /// <summary>Encodes and clears every dirty page. Each item is (slot, payload for the SvChatH&lt;slot&gt; RPC).</summary>
        public List<KeyValuePair<int, byte[]>> TakeDirtyPages () {
            var result = new List<KeyValuePair<int, byte[]>> ();
            for (int slot = 0; slot < Pages; slot++) {
                if (!dirty[slot]) continue;
                dirty[slot] = false;
                var page = PageMessages (slot, out var first);
                result.Add (new KeyValuePair<int, byte[]> (slot, ChatCodec.EncodePage (first, page)));
            }
            return result;
        }
    }
}
