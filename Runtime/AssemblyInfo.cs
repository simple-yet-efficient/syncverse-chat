using System.Runtime.CompilerServices;

// Read-only diagnostics hooks (send limiter, refusal counters) for Window > SyncVerse > Chat Diagnostics and its tests.
[assembly: InternalsVisibleTo ("SyncVerse.Chat.Editor")]
[assembly: InternalsVisibleTo ("SyncVerse.Chat.Tests.Editor")]
