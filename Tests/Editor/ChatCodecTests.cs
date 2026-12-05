using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace SyncVerse.Chat.Tests {
    public class ChatCodecTests {
        [Test]
        public void MessageRoundTrip () {
            var m = new ChatMessage { Kind = ChatKind.Channel, Channel = "team-red", Text = "مرحبا, hello <b>", Seq = 42, SentAtMs = 123456 };
            var back = ChatCodec.DecodeMessage (ChatCodec.EncodeMessage (m), 7, "Sara");
            Assert.AreEqual (ChatKind.Channel, back.Kind);
            Assert.AreEqual ("team-red", back.Channel);
            Assert.AreEqual ("مرحبا, hello <b>", back.Text);
            Assert.AreEqual (42u, back.Seq);
            Assert.AreEqual (123456u, back.SentAtMs);
            Assert.AreEqual (7, back.SenderId);
            Assert.AreEqual ("Sara", back.SenderName);
        }

        [Test]
        public void MessageBytesArePinned () {
            // u8 version, u8 kind, u32 seq, u32 sentAt, string channel (u16 len + utf8), string text. Little-endian.
            var bytes = ChatCodec.EncodeMessage (new ChatMessage { Kind = ChatKind.Room, Text = "hi", Seq = 1, SentAtMs = 0x01020304 });
            CollectionAssert.AreEqual (new byte[] { 1, 0, 1, 0, 0, 0, 4, 3, 2, 1, 0, 0, 2, 0, (byte) 'h', (byte) 'i' }, bytes);
        }

        [Test]
        public void ChannelIsDroppedForNonChannelKinds () {
            var bytes = ChatCodec.EncodeMessage (new ChatMessage { Kind = ChatKind.Room, Channel = "x", Text = "a" });
            Assert.AreEqual (string.Empty, ChatCodec.DecodeMessage (bytes, 1, "a").Channel);
        }

        [Test]
        public void UnknownVersionOrKindDecodesToNull () {
            var bytes = ChatCodec.EncodeMessage (new ChatMessage { Text = "a" });
            bytes[0] = 2;
            Assert.IsNull (ChatCodec.DecodeMessage (bytes, 1, "a"));
            bytes[0] = 1;
            bytes[1] = 9;
            Assert.IsNull (ChatCodec.DecodeMessage (bytes, 1, "a"));
        }

        [Test]
        public void TruncatedMessageThrows () {
            var bytes = ChatCodec.EncodeMessage (new ChatMessage { Text = "hello" });
            var cut = new byte[bytes.Length - 2];
            Array.Copy (bytes, cut, cut.Length);
            Assert.Catch<Exception> (() => ChatCodec.DecodeMessage (cut, 1, "a"));
            Assert.Catch<Exception> (() => ChatCodec.DecodeMessage (new byte[0], 1, "a"));
        }

        [Test]
        public void LongTextIsClippedWithoutSplittingSurrogates () {
            var text = new string ('a', ChatCodec.MaxTextChars - 1) + "😀"; // the emoji straddles the limit
            var back = ChatCodec.DecodeMessage (ChatCodec.EncodeMessage (new ChatMessage { Text = text }), 1, "a");
            Assert.AreEqual (ChatCodec.MaxTextChars - 1, back.Text.Length);
            Assert.IsFalse (char.IsHighSurrogate (back.Text[back.Text.Length - 1]));
        }

        [Test]
        public void PageRoundTrip () {
            var lines = new List<ChatMessage> {
                new ChatMessage { Kind = ChatKind.Room, SenderId = 1, SenderName = "Omar", Text = "first", Seq = 1, SentAtMs = 10 },
                new ChatMessage { Kind = ChatKind.Channel, SenderId = 2, SenderName = "Lina", Channel = "general", Text = "second", Seq = 9, SentAtMs = 20 },
            };
            Assert.IsTrue (ChatCodec.TryDecodePage (ChatCodec.EncodePage (16, lines), out var first, out var back));
            Assert.AreEqual (16u, first);
            Assert.AreEqual (2, back.Count);
            Assert.AreEqual ("Omar", back[0].SenderName);
            Assert.AreEqual ("first", back[0].Text);
            Assert.AreEqual (ChatKind.Channel, back[1].Kind);
            Assert.AreEqual ("general", back[1].Channel);
            Assert.AreEqual (9u, back[1].Seq);
            Assert.IsTrue (back[1].FromHistory);
            Assert.AreEqual (ChatCodec.EncodePage (16, lines).Length, ChatCodec.PageSize (lines));
        }

        [Test]
        public void PagesNeverCarryWhispers () {
            var lines = new List<ChatMessage> {
                new ChatMessage { Kind = ChatKind.Whisper, SenderId = 1, Text = "secret" },
                new ChatMessage { Kind = ChatKind.Room, SenderId = 1, Text = "public" },
            };
            ChatCodec.TryDecodePage (ChatCodec.EncodePage (0, lines), out _, out var back);
            Assert.AreEqual (1, back.Count);
            Assert.AreEqual ("public", back[0].Text);
        }

        [Test]
        public void EmptyPage () {
            Assert.IsTrue (ChatCodec.TryDecodePage (ChatCodec.EncodePage (5, new List<ChatMessage> ()), out var first, out var back));
            Assert.AreEqual (5u, first);
            Assert.AreEqual (0, back.Count);
        }
    }
}
