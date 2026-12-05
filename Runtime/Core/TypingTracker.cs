using System.Collections.Generic;

namespace SyncVerse.Chat {
    /// <summary>
    /// Who is typing. Senders repeat "typing" every few seconds while the input has text and say "stopped" on send or
    /// clear; receivers expire an entry after <see cref="Timeout"/> seconds without a repeat, so a player who closed the
    /// game mid-sentence does not type forever. Pure logic; the caller passes the clock.
    /// </summary>
    public sealed class TypingTracker {
        public double Timeout { get; set; }

        readonly Dictionary<ushort, double> lastSeen = new Dictionary<ushort, double> ();
        readonly List<ushort> scratch = new List<ushort> ();

        public TypingTracker (double timeout = 4) {
            Timeout = timeout;
        }

        /// <summary>Returns true when the player's typing state changed.</summary>
        public bool Set (ushort playerId, bool typing, double now) {
            if (typing) {
                bool added = !lastSeen.ContainsKey (playerId);
                lastSeen[playerId] = now;
                return added;
            }
            return lastSeen.Remove (playerId);
        }

        public bool IsTyping (ushort playerId) {
            return lastSeen.ContainsKey (playerId);
        }

        /// <summary>Drops stale entries; returns the ids that stopped typing.</summary>
        public List<ushort> Expire (double now) {
            scratch.Clear ();
            foreach (var pair in lastSeen) if (now - pair.Value > Timeout) scratch.Add (pair.Key);
            for (int i = 0; i < scratch.Count; i++) lastSeen.Remove (scratch[i]);
            return scratch;
        }

        public IEnumerable<ushort> Typing => lastSeen.Keys;

        public int Count => lastSeen.Count;

        public void Clear () {
            lastSeen.Clear ();
        }
    }

    /// <summary>Sender side: decides when to send "typing" / "stopped" so a held key costs one RPC per interval.</summary>
    public sealed class TypingSender {
        public double RepeatInterval { get; set; }

        bool typing;
        double lastSent = double.NegativeInfinity;

        public TypingSender (double repeatInterval = 2) {
            RepeatInterval = repeatInterval;
        }

        /// <summary>
        /// Call whenever the input changes (and once per frame is fine). Returns true and the state to send when an RPC is
        /// due: on start, every <see cref="RepeatInterval"/> while typing, and once on stop.
        /// </summary>
        public bool Update (bool hasText, double now, out bool send) {
            send = hasText;
            if (hasText) {
                if (!typing || now - lastSent >= RepeatInterval) {
                    typing = true;
                    lastSent = now;
                    return true;
                }
                return false;
            }
            if (!typing) return false;
            typing = false;
            lastSent = double.NegativeInfinity;
            return true;
        }

        public void Reset () {
            typing = false;
            lastSent = double.NegativeInfinity;
        }
    }
}
