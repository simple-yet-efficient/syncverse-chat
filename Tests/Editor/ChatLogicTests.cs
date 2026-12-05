using System.Linq;
using NUnit.Framework;

namespace SyncVerse.Chat.Tests {
    public class RateLimiterTests {
        [Test]
        public void BurstThenRefill () {
            var limiter = new RateLimiter (3, 1);
            Assert.IsTrue (limiter.TryTake (0));
            Assert.IsTrue (limiter.TryTake (0));
            Assert.IsTrue (limiter.TryTake (0));
            Assert.IsFalse (limiter.TryTake (0.5));
            Assert.AreEqual (0.5, limiter.WaitTime (0.5), 1e-9);
            Assert.IsTrue (limiter.TryTake (1.0));
            Assert.IsFalse (limiter.TryTake (1.0));
        }

        [Test]
        public void NeverExceedsBurstAfterIdle () {
            var limiter = new RateLimiter (2, 10);
            limiter.TryTake (0);
            Assert.IsTrue (limiter.TryTake (100));
            Assert.IsTrue (limiter.TryTake (100));
            Assert.IsFalse (limiter.TryTake (100));
        }

        [Test]
        public void ClockGoingBackwardsDoesNotMintTokens () {
            var limiter = new RateLimiter (1, 1);
            Assert.IsTrue (limiter.TryTake (10));
            Assert.IsFalse (limiter.TryTake (5));
            Assert.IsFalse (limiter.TryTake (10.5));
            Assert.IsTrue (limiter.TryTake (11));
        }

        [Test]
        public void KeyedLimitersAreIndependent () {
            var limiter = new KeyedRateLimiter (1, 1);
            Assert.IsTrue (limiter.TryTake (1, 0));
            Assert.IsFalse (limiter.TryTake (1, 0));
            Assert.IsTrue (limiter.TryTake (2, 0));
            limiter.Forget (1);
            Assert.IsTrue (limiter.TryTake (1, 0));
        }
    }

    public class TypingTests {
        [Test]
        public void TrackerExpires () {
            var tracker = new TypingTracker (4);
            Assert.IsTrue (tracker.Set (5, true, 0));
            Assert.IsFalse (tracker.Set (5, true, 1), "repeat is not a change");
            Assert.AreEqual (0, tracker.Expire (4.5).Count);
            CollectionAssert.AreEqual (new ushort[] { 5 }, tracker.Expire (5.5));
            Assert.IsFalse (tracker.IsTyping (5));
            Assert.IsFalse (tracker.Set (5, false, 6), "stopping when not typing is not a change");
        }

        [Test]
        public void SenderThrottles () {
            var sender = new TypingSender (2);
            Assert.IsTrue (sender.Update (true, 0, out var state));
            Assert.IsTrue (state);
            Assert.IsFalse (sender.Update (true, 1, out _));
            Assert.IsTrue (sender.Update (true, 2, out state));
            Assert.IsTrue (state);
            Assert.IsTrue (sender.Update (false, 2.5, out state));
            Assert.IsFalse (state);
            Assert.IsFalse (sender.Update (false, 3, out _), "stop is sent once");
            Assert.IsTrue (sender.Update (true, 3.1, out state), "typing again right after a stop is sent immediately");
        }
    }

    public class ChannelTests {
        [TestCase ("General", "general")]
        [TestCase ("#team-red", "team-red")]
        [TestCase (" a_b ", "a_b")]
        [TestCase ("bad name", null)]
        [TestCase ("", null)]
        [TestCase ("this-name-is-way-too-long-for-a-channel", null)]
        public void Normalize (string input, string expected) {
            Assert.AreEqual (expected, ChatChannels.Normalize (input));
        }

        [Test]
        public void Lists () {
            CollectionAssert.AreEqual (new[] { "general", "team-red" }, ChatChannels.ParseList ("General, team-red,,bad name,GENERAL"));
            Assert.AreEqual ("a,b", ChatChannels.FormatList (new[] { "A", "b", "no way" }));
            CollectionAssert.AreEquivalent (new ushort[] { 3, 7 }, ChatChannels.ParseIds ("7, 3,x,0").ToArray ());
            Assert.AreEqual ("3,7", ChatChannels.FormatIds (new ushort[] { 7, 3 }));
        }
    }

    public class FormatTests {
        [Test]
        public void EscapesRichText () {
            var line = ChatFormat.Line (new ChatMessage { Kind = ChatKind.Room, SenderName = "<b>x", Text = "<color=red>hi" });
            // Ordinal: culture-aware search skips the zero-width space the escape inserts.
            Assert.IsFalse (line.Contains ("<color=red>"), line);
            Assert.IsFalse (line.Contains ("<b>x"), line);
            StringAssert.Contains ("hi", line);
        }

        [Test]
        public void TypingText () {
            Assert.AreEqual ("", ChatFormat.Typing (new string[0]));
            Assert.AreEqual ("Sara is typing…", ChatFormat.Typing (new[] { "Sara" }));
            Assert.AreEqual ("Sara and Omar are typing…", ChatFormat.Typing (new[] { "Sara", "Omar" }));
            Assert.AreEqual ("3 people are typing…", ChatFormat.Typing (new[] { "a", "b", "c" }));
        }

        [Test]
        public void Commands () {
            Assert.IsFalse (ChatFormat.TryParseCommand ("hello", out _, out _, out _));
            Assert.IsTrue (ChatFormat.TryParseCommand ("/w Sara see you there", out var cmd, out var arg, out var rest));
            Assert.AreEqual ("w", cmd);
            Assert.AreEqual ("Sara", arg);
            Assert.AreEqual ("see you there", rest);
            Assert.IsTrue (ChatFormat.TryParseCommand ("/JOIN team-red", out cmd, out arg, out rest));
            Assert.AreEqual ("join", cmd);
            Assert.AreEqual ("team-red", arg);
            Assert.AreEqual ("", rest);
        }
    }
}
