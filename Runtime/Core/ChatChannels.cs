using System;
using System.Collections.Generic;
using System.Text;

namespace SyncVerse.Chat {
    /// <summary>
    /// Channel names and the props that carry them:
    /// <list type="bullet">
    /// <item><c>svchat.channels</c> room prop (set by the master client): the channels that exist, comma separated.
    /// Empty or missing means "any name is allowed".</item>
    /// <item><c>svchat.ch</c> player prop: the channels that player listens to, comma separated.</item>
    /// <item><c>svchat.muted</c> room prop (master client): player ids muted for everyone, comma separated.</item>
    /// </list>
    /// Channel lines are delivered to the whole room and dropped on receipt by players outside the channel; they are a
    /// way to organise chat, not a privacy boundary. Use whispers for private lines.
    /// </summary>
    public static class ChatChannels {
        public const string RoomChannelsKey = "svchat.channels";
        public const string PlayerChannelsKey = "svchat.ch";
        public const string MutedKey = "svchat.muted";
        public const int MaxNameLength = 24;

        /// <summary>Lower-cases and checks a channel name: 1–24 of a–z, 0–9, '-' or '_'. Returns null when invalid.</summary>
        public static string Normalize (string name) {
            if (string.IsNullOrWhiteSpace (name)) return null;
            name = name.Trim ().TrimStart ('#').ToLowerInvariant ();
            if (name.Length == 0 || name.Length > MaxNameLength) return null;
            for (int i = 0; i < name.Length; i++) {
                char c = name[i];
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_')) return null;
            }
            return name;
        }

        /// <summary>Parses a comma list of channel names, skipping invalid ones and duplicates.</summary>
        public static List<string> ParseList (string value) {
            var result = new List<string> ();
            if (string.IsNullOrEmpty (value)) return result;
            foreach (var part in value.Split (',')) {
                var n = Normalize (part);
                if (n != null && !result.Contains (n)) result.Add (n);
            }
            return result;
        }

        public static string FormatList (IEnumerable<string> names) {
            var sb = new StringBuilder ();
            foreach (var name in names) {
                var n = Normalize (name);
                if (n == null) continue;
                if (sb.Length > 0) sb.Append (',');
                sb.Append (n);
            }
            return sb.ToString ();
        }

        public static HashSet<ushort> ParseIds (string value) {
            var result = new HashSet<ushort> ();
            if (string.IsNullOrEmpty (value)) return result;
            foreach (var part in value.Split (',')) {
                if (ushort.TryParse (part.Trim (), out var id) && id != 0) result.Add (id);
            }
            return result;
        }

        public static string FormatIds (IEnumerable<ushort> ids) {
            var list = new List<ushort> (ids);
            list.Sort ();
            return string.Join (",", list.ConvertAll (i => i.ToString ()));
        }
    }
}
