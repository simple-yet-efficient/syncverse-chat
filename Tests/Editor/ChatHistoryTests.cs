using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace SyncVerse.Chat.Tests {
    public class ChatHistoryTests {
        static ChatMessage Line (int n, ChatKind kind = ChatKind.Room) {
            return new ChatMessage { Kind = kind, SenderId = 1, SenderName = "p", Seq = (uint) n, Text = "line " + n };
        }

        /// <summary>Publishes like the master (applying each flush as LastBufferedRPC would: one entry per slot) and replays like a joiner.</summary>
        static List<string> PublishAndReplay (ChatHistoryRing ring, Dictionary<int, byte[]> log) {
            foreach (var page in ring.TakeDirtyPages ()) log[page.Key] = page.Value;
            var replay = new ChatHistoryReplay ();
            // Log order is not chronological after a wrap: feed slots in reverse to prove sorting does not depend on it.
            foreach (var slot in log.Keys.OrderByDescending (k => k)) {
                Assert.IsTrue (ChatCodec.TryDecodePage (log[slot], out var first, out var msgs));
                replay.AddPage (first, msgs);
            }
            return replay.Ordered ().Select (m => m.Text).ToList ();
        }

        [Test]
        public void ReplayBeforeWrap () {
            var ring = new ChatHistoryRing (4, 3);
            var log = new Dictionary<int, byte[]> ();
            for (int i = 0; i < 6; i++) ring.Append (Line (i));
            CollectionAssert.AreEqual (Enumerable.Range (0, 6).Select (i => "line " + i), PublishAndReplay (ring, log));
            Assert.AreEqual (2, log.Count, "6 lines with 4 per page use two slots");
        }

        [Test]
        public void ReplayAfterWrapKeepsTheNewestLines () {
            var ring = new ChatHistoryRing (4, 3); // 12 lines
            var log = new Dictionary<int, byte[]> ();
            for (int i = 0; i < 30; i++) {
                ring.Append (Line (i));
                if (i % 5 == 0) PublishAndReplay (ring, log); // flushes at arbitrary points
            }
            var replayed = PublishAndReplay (ring, log);
            // Newest page (24..27, 28..29 partial) plus the two before it: 20..29 at least, never more than capacity.
            Assert.LessOrEqual (replayed.Count, ring.Capacity);
            Assert.AreEqual ("line 29", replayed.Last ());
            CollectionAssert.IsOrdered (replayed.Select (t => int.Parse (t.Substring (5))).ToList ());
            CollectionAssert.IsSubsetOf (Enumerable.Range (20, 10).Select (i => "line " + i).ToList (), replayed);
            Assert.AreEqual (3, log.Count, "never more log entries than pages");
        }

        [Test]
        public void OnlyChangedPagesAreFlushed () {
            var ring = new ChatHistoryRing (4, 4);
            for (int i = 0; i < 8; i++) ring.Append (Line (i));
            Assert.AreEqual (2, ring.TakeDirtyPages ().Count);
            Assert.IsFalse (ring.HasDirty);
            ring.Append (Line (8));
            var dirty = ring.TakeDirtyPages ();
            Assert.AreEqual (1, dirty.Count);
            Assert.AreEqual (2, dirty[0].Key);
        }

        [Test]
        public void WhispersAndSystemLinesAreNotRecorded () {
            var ring = new ChatHistoryRing (4, 2);
            Assert.IsFalse (ring.Append (Line (1, ChatKind.Whisper)));
            Assert.IsFalse (ring.Append (Line (2, ChatKind.System)));
            Assert.IsTrue (ring.Append (Line (3, ChatKind.Channel)));
            Assert.AreEqual (1u, ring.NextIndex);
        }

        [Test]
        public void ResetKeepsTheLastCapacityLines () {
            var ring = new ChatHistoryRing (2, 2);
            ring.Reset (Enumerable.Range (0, 7).Select (i => Line (i)));
            var log = new Dictionary<int, byte[]> ();
            CollectionAssert.AreEqual (new[] { "line 3", "line 4", "line 5", "line 6" }, PublishAndReplay (ring, log));
        }

        [Test]
        public void ReplayDeduplicatesBySenderAndSeq () {
            var replay = new ChatHistoryReplay ();
            replay.AddPage (0, new List<ChatMessage> { Line (1), Line (2) });
            replay.AddPage (2, new List<ChatMessage> { Line (2), Line (3) });
            CollectionAssert.AreEqual (new[] { "line 1", "line 2", "line 3" }, replay.Ordered ().Select (m => m.Text));
        }

        [Test]
        public void SizesAreClamped () {
            var ring = new ChatHistoryRing (1000, 1000);
            Assert.AreEqual (ChatHistoryRing.MaxPageSize, ring.PageSize);
            Assert.AreEqual (ChatHistoryRing.MaxPages, ring.Pages);
            Assert.AreEqual ("SvChatH7", ChatHistoryRing.MethodFor (7));
        }

        [Test]
        public void OversizedPagesDropTheirOldestLines () {
            var ring = new ChatHistoryRing (32, 1);
            for (int i = 0; i < 32; i++) ring.Append (new ChatMessage { Kind = ChatKind.Room, SenderId = 1, Seq = (uint) i, Text = new string ('x', 1000) });
            var page = ring.PageMessages (0, out var first);
            Assert.Less (page.Count, 32);
            Assert.LessOrEqual (ChatCodec.PageSize (page), ChatHistoryRing.MaxPageBytes);
            Assert.AreEqual (31u, page.Last ().Seq);
            Assert.AreEqual ((uint) (32 - page.Count), first);
        }
    }
}
