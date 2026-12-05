using System;
using System.Collections.Generic;
using System.Text;

namespace SyncVerse.Chat {
    /// <summary>
    /// Byte layout of chat payloads. They travel as a single <c>byte[]</c> RPC argument (RpcArgType.ByteArray), so the
    /// SyncVerse server never parses them. All integers little-endian, strings u16 byte length + UTF-8 (SyncVerseStream).
    /// <code>
    /// Message (RPC "SvChatMsg"):
    ///   u8 version (1), u8 kind, u32 seq, u32 sentAtMs, string channel, string text
    /// History page (RPC "SvChatH0".."SvChatH7", LastBufferedRPC):
    ///   u8 version (1), u32 firstIndex, u8 count,
    ///   count × (u16 senderId, string senderName, u8 kind, u32 seq, u32 sentAtMs, string channel, string text)
    /// </code>
    /// Sender id and name of a live message come from the RPC sender (checked by the server), not from the payload.
    /// History pages carry them because the sender may have left by the time a late joiner reads the page.
    /// </summary>
    public static class ChatCodec {
        public const byte Version = 1;
        /// <summary>Hard cap on a decoded text, in UTF-16 chars, whatever the sender's settings.</summary>
        public const int MaxTextChars = 1000;
        public const int MaxChannelChars = 32;
        public const int MaxNameChars = 64;

        public static byte[] EncodeMessage (ChatMessage m) {
            var s = new SyncVerseStream (32 + Utf8Max (m.Text) + Utf8Max (m.Channel));
            s.Write (Version);
            s.Write ((byte) m.Kind);
            s.Write (m.Seq);
            s.Write (m.SentAtMs);
            s.Write (Clip (m.Channel, MaxChannelChars));
            s.Write (Clip (m.Text, MaxTextChars));
            return s.ToArray ();
        }

        /// <summary>Returns null for an unknown version or an unknown kind (newer client). Throws on truncated data.</summary>
        public static ChatMessage DecodeMessage (byte[] data, ushort senderId, string senderName) {
            if (data == null || data.Length == 0) throw new FormatException ("empty chat payload");
            var s = new SyncVerseStream (new ArraySegment<byte> (data));
            if (s.ReadByte () != Version) return null;
            var kind = s.ReadByte ();
            if (kind > (byte) ChatKind.Whisper) return null;
            var m = new ChatMessage {
                Kind = (ChatKind) kind,
                SenderId = senderId,
                SenderName = senderName ?? string.Empty,
                Seq = s.ReadUInt32 (),
                SentAtMs = s.ReadUInt32 (),
                Channel = Clip (s.ReadString (), MaxChannelChars),
                Text = Clip (s.ReadString (), MaxTextChars),
            };
            if (m.Kind != ChatKind.Channel) m.Channel = string.Empty;
            return m;
        }

        public static byte[] EncodePage (uint firstIndex, IReadOnlyList<ChatMessage> messages) {
            if (messages.Count > byte.MaxValue) throw new ArgumentException ("At most 255 messages per page");
            var s = new SyncVerseStream (64 + messages.Count * 48);
            s.Write (Version);
            s.Write (firstIndex);
            s.Write ((byte) messages.Count);
            for (int i = 0; i < messages.Count; i++) {
                var m = messages[i];
                s.Write (m.SenderId);
                s.Write (Clip (m.SenderName, MaxNameChars));
                s.Write ((byte) m.Kind);
                s.Write (m.Seq);
                s.Write (m.SentAtMs);
                s.Write (Clip (m.Channel, MaxChannelChars));
                s.Write (Clip (m.Text, MaxTextChars));
            }
            return s.ToArray ();
        }

        /// <summary>Returns false for an unknown version. Messages of unknown kinds are skipped. Throws on truncated data.</summary>
        public static bool TryDecodePage (byte[] data, out uint firstIndex, out List<ChatMessage> messages) {
            firstIndex = 0;
            messages = null;
            if (data == null || data.Length == 0) throw new FormatException ("empty history page");
            var s = new SyncVerseStream (new ArraySegment<byte> (data));
            if (s.ReadByte () != Version) return false;
            firstIndex = s.ReadUInt32 ();
            int count = s.ReadByte ();
            messages = new List<ChatMessage> (count);
            for (int i = 0; i < count; i++) {
                var m = new ChatMessage {
                    SenderId = s.ReadUInt16 (),
                    SenderName = Clip (s.ReadString (), MaxNameChars),
                };
                var kind = s.ReadByte ();
                m.Seq = s.ReadUInt32 ();
                m.SentAtMs = s.ReadUInt32 ();
                m.Channel = Clip (s.ReadString (), MaxChannelChars);
                m.Text = Clip (s.ReadString (), MaxTextChars);
                m.FromHistory = true;
                if (kind != (byte) ChatKind.Room && kind != (byte) ChatKind.Channel) continue; // whispers are never paged
                m.Kind = (ChatKind) kind;
                if (m.Kind != ChatKind.Channel) m.Channel = string.Empty;
                messages.Add (m);
            }
            return true;
        }

        /// <summary>Bytes a page would take on the wire (to keep pages well under MAX_PAYLOAD).</summary>
        public static int PageSize (IReadOnlyList<ChatMessage> messages) {
            int n = 6;
            for (int i = 0; i < messages.Count; i++) {
                var m = messages[i];
                n += 2 + 2 + Encoding.UTF8.GetByteCount (Clip (m.SenderName, MaxNameChars)) + 1 + 4 + 4
                    + 2 + Encoding.UTF8.GetByteCount (Clip (m.Channel, MaxChannelChars))
                    + 2 + Encoding.UTF8.GetByteCount (Clip (m.Text, MaxTextChars));
            }
            return n;
        }

        /// <summary>Cuts to at most <paramref name="max"/> UTF-16 chars without splitting a surrogate pair.</summary>
        public static string Clip (string value, int max) {
            if (string.IsNullOrEmpty (value)) return string.Empty;
            if (value.Length <= max) return value;
            int n = max;
            if (n > 0 && char.IsHighSurrogate (value[n - 1])) n--;
            return value.Substring (0, n);
        }

        static int Utf8Max (string value) {
            return value == null ? 0 : value.Length * 3;
        }
    }
}
