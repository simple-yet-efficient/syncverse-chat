using System;
using System.Collections.Generic;

namespace SyncVerse.Chat {
    /// <summary>
    /// Token bucket: up to <see cref="Burst"/> actions at once, refilled at <see cref="PerSecond"/>. The caller passes the
    /// clock (seconds), so it is deterministic in tests. Used on send (polite clients) and per sender on receive (a
    /// modified client can still flood the socket, but its lines are dropped before they reach the UI).
    /// </summary>
    public sealed class RateLimiter {
        public int Burst { get; }
        public double PerSecond { get; }

        double tokens;
        double last = double.NaN;

        public RateLimiter (int burst, double perSecond) {
            Burst = Math.Max (1, burst);
            PerSecond = Math.Max (0.001, perSecond);
            tokens = Burst;
        }

        /// <summary>Consumes one token if available.</summary>
        public bool TryTake (double now) {
            Refill (now);
            if (tokens < 1) return false;
            tokens -= 1;
            return true;
        }

        /// <summary>Tokens available at <paramref name="now"/>, without changing the bucket (for diagnostics).</summary>
        internal double Peek (double now) {
            if (double.IsNaN (last)) return tokens;
            return now > last ? Math.Min (Burst, tokens + (now - last) * PerSecond) : tokens;
        }

        /// <summary>Seconds until the next token (0 when one is available).</summary>
        public double WaitTime (double now) {
            Refill (now);
            return tokens >= 1 ? 0 : (1 - tokens) / PerSecond;
        }

        void Refill (double now) {
            if (double.IsNaN (last)) { last = now; return; }
            if (now > last) tokens = Math.Min (Burst, tokens + (now - last) * PerSecond);
            last = Math.Max (last, now);
        }
    }

    /// <summary>One <see cref="RateLimiter"/> per key (player id), created on first use.</summary>
    public sealed class KeyedRateLimiter {
        readonly Dictionary<ushort, RateLimiter> limiters = new Dictionary<ushort, RateLimiter> ();
        readonly int burst;
        readonly double perSecond;

        public KeyedRateLimiter (int burst, double perSecond) {
            this.burst = burst;
            this.perSecond = perSecond;
        }

        public bool TryTake (ushort key, double now) {
            if (!limiters.TryGetValue (key, out var limiter)) limiters[key] = limiter = new RateLimiter (burst, perSecond);
            return limiter.TryTake (now);
        }

        public void Forget (ushort key) {
            limiters.Remove (key);
        }

        public void Clear () {
            limiters.Clear ();
        }
    }
}
