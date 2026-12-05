namespace SyncVerse.Chat {
    /// <summary>What a chat line is. Values are on the wire (ChatCodec); never renumber.</summary>
    public enum ChatKind : byte {
        /// <summary>Everyone in the room.</summary>
        Room = 0,
        /// <summary>Players who joined <see cref="ChatMessage.Channel"/>. Delivered to everyone, filtered on receipt.</summary>
        Channel = 1,
        /// <summary>One player. Routed by the server to the target only.</summary>
        Whisper = 2,
        /// <summary>Local notices (joins, leaves, refusals). Never sent.</summary>
        System = 3,
    }

    /// <summary>One chat line. Sender id and name come from the server-checked RPC sender, never from the payload.</summary>
    public sealed class ChatMessage {
        public ChatKind Kind { get; set; }
        /// <summary>Player id of the sender (0 for system lines).</summary>
        public ushort SenderId { get; set; }
        /// <summary>Sender's nickname when the line arrived (kept so history still shows it after they leave).</summary>
        public string SenderName { get; set; } = string.Empty;
        /// <summary>Whisper target (0 otherwise).</summary>
        public ushort TargetId { get; set; }
        /// <summary>Channel name for <see cref="ChatKind.Channel"/>, empty otherwise.</summary>
        public string Channel { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        /// <summary>Per-sender counter. (SenderId, Seq) identifies a line within a room; used to de-duplicate history.</summary>
        public uint Seq { get; set; }
        /// <summary>Sender's estimate of server time in ms (SyncVerseRoom.ServerTimeMs), 0 when unknown.</summary>
        public uint SentAtMs { get; set; }
        /// <summary>True for lines the local player sent.</summary>
        public bool IsLocal { get; set; }
        /// <summary>True when a filter changed the text.</summary>
        public bool WasFiltered { get; set; }
        /// <summary>True for lines that came from the history replay rather than live.</summary>
        public bool FromHistory { get; set; }

        public ChatMessage Clone () {
            return (ChatMessage) MemberwiseClone ();
        }

        public override string ToString () {
            switch (Kind) {
                case ChatKind.Channel: return $"[#{Channel}] {SenderName}: {Text}";
                case ChatKind.Whisper: return $"[whisper] {SenderName}: {Text}";
                case ChatKind.System: return $"* {Text}";
                default: return $"{SenderName}: {Text}";
            }
        }
    }
}
