using System.Collections.Generic;
using System.Text;

namespace SyncVerse.Chat {
    /// <summary>Rich-text rendering shared by the uGUI and UI Toolkit panels. Player text is escaped so "&lt;color&gt;" shows as typed.</summary>
    public static class ChatFormat {
        public static string NameColor = "#7fd1ff";
        public static string LocalNameColor = "#a8f0a0";
        public static string WhisperColor = "#e59bff";
        public static string ChannelColor = "#ffd27f";
        public static string SystemColor = "#9a9a9a";

        /// <summary>
        /// Breaks rich-text tags in player text by putting a zero-width space after every '&lt;'. Works for uGUI Text and
        /// UI Toolkit labels alike (neither has a portable "noparse").
        /// </summary>
        public static string Escape (string text) {
            if (string.IsNullOrEmpty (text) || text.IndexOf ('<') < 0) return text ?? string.Empty;
            return text.Replace ("<", "<​");
        }

        /// <param name="nameOf">Resolves a player id to a display name (for whisper targets). May be null.</param>
        public static string Line (ChatMessage m, System.Func<ushort, string> nameOf = null) {
            var sb = new StringBuilder ();
            switch (m.Kind) {
                case ChatKind.System:
                    sb.Append ("<color=").Append (SystemColor).Append (">").Append (Escape (m.Text)).Append ("</color>");
                    return sb.ToString ();
                case ChatKind.Whisper:
                    sb.Append ("<color=").Append (WhisperColor).Append (">");
                    if (m.IsLocal) sb.Append ("to ").Append (Escape (nameOf?.Invoke (m.TargetId) ?? ("Player " + m.TargetId)));
                    else sb.Append ("from ").Append (Escape (m.SenderName));
                    sb.Append (": ").Append (Escape (m.Text)).Append ("</color>");
                    return sb.ToString ();
                case ChatKind.Channel:
                    sb.Append ("<color=").Append (ChannelColor).Append (">[#").Append (Escape (m.Channel)).Append ("]</color> ");
                    break;
            }
            sb.Append ("<color=").Append (m.IsLocal ? LocalNameColor : NameColor).Append ("><b>").Append (Escape (m.SenderName)).Append ("</b></color>: ");
            sb.Append (Escape (m.Text));
            return sb.ToString ();
        }

        /// <summary>"Sara is typing…", "Sara and Omar are typing…", "4 people are typing…", or empty.</summary>
        public static string Typing (IReadOnlyList<string> names) {
            if (names == null || names.Count == 0) return string.Empty;
            if (names.Count == 1) return Escape (names[0]) + " is typing…";
            if (names.Count == 2) return Escape (names[0]) + " and " + Escape (names[1]) + " are typing…";
            return names.Count + " people are typing…";
        }

        /// <summary>
        /// Parses chat commands typed in the input: "/w name text" (whisper), "/c channel text" (channel line),
        /// "/join channel", "/leave channel". Returns false for a plain line.
        /// </summary>
        public static bool TryParseCommand (string input, out string command, out string arg, out string rest) {
            command = arg = rest = null;
            if (string.IsNullOrEmpty (input) || input[0] != '/') return false;
            var trimmed = input.Substring (1).TrimStart ();
            int space = trimmed.IndexOf (' ');
            command = (space < 0 ? trimmed : trimmed.Substring (0, space)).ToLowerInvariant ();
            var after = space < 0 ? string.Empty : trimmed.Substring (space + 1).TrimStart ();
            int space2 = after.IndexOf (' ');
            arg = space2 < 0 ? after : after.Substring (0, space2);
            rest = space2 < 0 ? string.Empty : after.Substring (space2 + 1);
            return command.Length > 0;
        }
    }
}
