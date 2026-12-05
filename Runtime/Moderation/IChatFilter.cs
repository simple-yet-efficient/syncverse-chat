namespace SyncVerse.Chat {
    public enum ChatDirection {
        /// <summary>The local player is sending. Block refuses the send; Mask sends the masked text.</summary>
        Outgoing,
        /// <summary>A line arrived. Block hides it; Mask shows the masked text.</summary>
        Incoming,
    }

    public enum ChatFilterAction {
        Allow,
        Mask,
        Block,
    }

    /// <summary>What a filter is looking at.</summary>
    public readonly struct ChatFilterContext {
        public readonly ChatDirection Direction;
        public readonly ChatKind Kind;
        public readonly ushort SenderId;
        public readonly string Channel;

        public ChatFilterContext (ChatDirection direction, ChatKind kind, ushort senderId, string channel) {
            Direction = direction;
            Kind = kind;
            SenderId = senderId;
            Channel = channel ?? string.Empty;
        }
    }

    public readonly struct ChatFilterResult {
        public readonly ChatFilterAction Action;
        /// <summary>The text to use (masked for <see cref="ChatFilterAction.Mask"/>, unchanged for Allow).</summary>
        public readonly string Text;
        /// <summary>Shown to the sender when an outgoing line is blocked. May be null.</summary>
        public readonly string Reason;

        public ChatFilterResult (ChatFilterAction action, string text, string reason = null) {
            Action = action;
            Text = text;
            Reason = reason;
        }

        public static ChatFilterResult Allow (string text) {
            return new ChatFilterResult (ChatFilterAction.Allow, text);
        }

        public static ChatFilterResult Mask (string masked) {
            return new ChatFilterResult (ChatFilterAction.Mask, masked);
        }

        public static ChatFilterResult Block (string text, string reason) {
            return new ChatFilterResult (ChatFilterAction.Block, text, reason);
        }
    }

    /// <summary>
    /// Moderation hook. Filters run in order on every outgoing line (before it is sent) and every incoming line (before
    /// it is shown); a Mask passes the masked text to the next filter, a Block stops the chain. Run on every client, so
    /// a modified client that skips its outgoing filters is still masked on everyone else's screen. Implementations must
    /// be fast (they run on the main thread for every line) and must not throw.
    /// </summary>
    public interface IChatFilter {
        ChatFilterResult Filter (string text, ChatFilterContext context);
    }
}
