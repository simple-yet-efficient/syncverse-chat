using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace SyncVerse.Chat {
    public enum ChatSendResult {
        Sent,
        Empty,
        /// <summary>Not joined to a room yet.</summary>
        NotInRoom,
        /// <summary>Sending too fast; see <see cref="SyncVerseChat.SendBurst"/>.</summary>
        RateLimited,
        /// <summary>A filter refused the line; the reason is in <see cref="SyncVerseChat.OnSendRejected"/>.</summary>
        Blocked,
        /// <summary>The master client muted you.</summary>
        Muted,
        InvalidChannel,
        UnknownPlayer,
    }

    /// <summary>
    /// Room text chat over SyncVerse RPCs: room lines, channels, whispers, history for late joiners, typing indicators,
    /// moderation filters and rate limits. Client-only: works with any SyncVerse server (self-hosted or Cloud) as is.
    /// <para>
    /// Needs a <see cref="SyncVerseView"/> on the same GameObject that every client shares. A scene view (placed in the
    /// editor, e.g. with GameObject &gt; SyncVerse &gt; Chat) is best. Without one, the component adds a view and gives it
    /// the scene view id <see cref="FallbackSceneViewId"/> at runtime, so it also works when created from code.
    /// </para>
    /// <para>Wire: RPC "SvChatMsg"(byte[]) for lines (Others, or one Player for whispers), "SvChatTyping"(bool, string),
    /// and "SvChatH0".."SvChatH7"(byte[]) history pages (OthersBufferedLast, master client only). See ChatCodec.</para>
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu ("SyncVerse/Chat")]
    public sealed class SyncVerseChat : MonoBehaviour {
        /// <summary>The most recently enabled chat (UIs find it here when not wired in the inspector).</summary>
        public static SyncVerseChat Instance { get; private set; }

        [Header ("Network")]
        [Tooltip ("Scene view id used when this GameObject has no editor-assigned SyncVerseView. Must be the same on every client and unique in the scene.")]
        public ushort FallbackSceneViewId = 65000;

        [Header ("Limits")]
        [Tooltip ("Longest line in characters. Longer input is cut.")]
        [Range (1, ChatCodec.MaxTextChars)] public int MaxLength = 300;
        [Tooltip ("Lines a player may send at once before the rate limit kicks in.")]
        [Min (1)] public int SendBurst = 5;
        [Tooltip ("Lines per second refilled after a burst.")]
        [Min (0.01f)] public float SendPerSecond = 1f;
        [Tooltip ("Per-sender limit on receipt. Lines from a client that ignores the send limit are dropped.")]
        [Min (1)] public int ReceiveBurst = 8;
        [Min (0.01f)] public float ReceivePerSecond = 2f;

        [Header ("History for late joiners")]
        [Tooltip ("Pages the master client keeps in the server's buffered log (one log entry each). 0 turns history off.")]
        [Range (0, ChatHistoryRing.MaxPages)] public int HistoryPages = 8;
        [Tooltip ("Lines per page. History holds Pages × PageSize lines.")]
        [Range (1, ChatHistoryRing.MaxPageSize)] public int HistoryPageSize = 8;
        [Tooltip ("Seconds between history page updates (pages are re-sent to every client, so don't make this tiny).")]
        [Min (0.1f)] public float HistoryFlushInterval = 1f;
        [Tooltip ("Lines kept locally for the UI.")]
        [Min (10)] public int MaxStoredLines = 200;

        [Header ("Typing")]
        [Min (0.5f)] public float TypingRepeatInterval = 2f;
        [Min (1f)] public float TypingTimeout = 4f;

        [Header ("Channels")]
        [Tooltip ("Channels the local player joins on entering a room (comma separated). Empty: none.")]
        public string AutoJoinChannels = "";
        [Tooltip ("Show channel lines even for channels you have not joined.")]
        public bool ReceiveAllChannels;

        [Header ("Moderation")]
        [Tooltip ("Add the built-in English/Arabic profanity filter to Filters.")]
        public bool UseProfanityFilter = true;
        [Tooltip ("Mild insults (stupid, idiot, loser, كلب, حمار…) count as profanity.")]
        public bool IncludeMildInsults = true;
        [Tooltip ("Refuse outgoing lines that match instead of masking them.")]
        public bool BlockOutgoingProfanity;
        [Tooltip ("Add local 'X joined' / 'X left' lines.")]
        public bool SystemLines = true;

        public SyncVerseView View { get; private set; }
        /// <summary>The room the chat is bound to (follows SyncVerseRoom.Current).</summary>
        public SyncVerseRoom Room { get; private set; }
        public bool IsReady => Room != null && Room.IsJoined && View != null;

        /// <summary>Lines to show, oldest first (room, channels you are in, whispers to and from you, system lines).</summary>
        public IReadOnlyList<ChatMessage> Lines => lines;
        /// <summary>Run in order on every outgoing and incoming line. Add your own; remove the default if you like.</summary>
        public List<IChatFilter> Filters { get; } = new List<IChatFilter> ();
        /// <summary>The built-in filter when <see cref="UseProfanityFilter"/> is on (also used to mask nicknames).</summary>
        public ProfanityFilter Profanity { get; private set; }

        /// <summary>A line was added (live, local echo, or system).</summary>
        public event Action<ChatMessage> OnLine;
        /// <summary>Lines were replaced wholesale (history arrived, room changed). Redraw from <see cref="Lines"/>.</summary>
        public event Action OnLinesReset;
        public event Action<Player, bool> OnTypingChanged;
        public event Action<ChatSendResult, string> OnSendRejected;

        readonly List<ChatMessage> lines = new List<ChatMessage> ();
        /// <summary>Every room/channel line seen (also channels we are not in), so a new master can republish history.</summary>
        readonly List<ChatMessage> archive = new List<ChatMessage> ();
        readonly HashSet<ulong> seen = new HashSet<ulong> ();
        readonly ChatHistoryReplay replay = new ChatHistoryReplay ();
        readonly HashSet<ushort> localMutes = new HashSet<ushort> ();
        TypingTracker typing;
        TypingSender typingSender;
        RateLimiter sendLimiter;
        KeyedRateLimiter receiveLimiter;
        ChatHistoryRing ring;
        uint nextSeq = 1;
        double nextFlush;
        string typingChannel = string.Empty;
        bool warnedFlood;

        static double Now => Time.realtimeSinceStartupAsDouble;

        // ---- lifecycle -------------------------------------------------------------

        void Awake () {
            EnsureView ();
            typing = new TypingTracker (TypingTimeout);
            typingSender = new TypingSender (TypingRepeatInterval);
            sendLimiter = new RateLimiter (SendBurst, SendPerSecond);
            receiveLimiter = new KeyedRateLimiter (ReceiveBurst, ReceivePerSecond);
            if (UseProfanityFilter) {
                Profanity = new ProfanityFilter (IncludeMildInsults) {
                    Outgoing = BlockOutgoingProfanity ? ProfanityFilter.Mode.Block : ProfanityFilter.Mode.Mask,
                };
                Filters.Add (Profanity);
            }
        }

        void OnEnable () {
            Instance = this;
        }

        void OnDisable () {
            if (Instance == this) Instance = null;
        }

        void OnDestroy () {
            Bind (null);
        }

        void Update () {
            if (Room != SyncVerseRoom.Current) Bind (SyncVerseRoom.Current);
            if (Room == null) return;
            double now = Now;
            var stopped = typing.Expire (now);
            for (int i = 0; i < stopped.Count; i++) RaiseTyping (stopped[i], false);
            if (ring != null && Room.IsMasterClient && ring.HasDirty && now >= nextFlush) FlushHistory (now);
        }

        void EnsureView () {
            View = GetComponent<SyncVerseView> ();
            if (View == null) {
                View = gameObject.AddComponent<SyncVerseView> ();
                View.Sync = SyncVerseView.Synchronization.Off;
            }
            if (!View.IsSceneView) AssignSceneViewId (View, FallbackSceneViewId);
            View.RefreshComponents ();
        }

        // SyncVerseView keeps its scene id in a private serialized field that the editor fills in. Setting it here lets a
        // chat created from code act as a scene view. Toggling the component re-runs OnEnable, which registers it.
        // (A public setter in com.syncverse.unity would remove this reflection; see docs/design.md.)
        static readonly FieldInfo SceneViewIdField = typeof (SyncVerseView).GetField ("sceneViewId", BindingFlags.Instance | BindingFlags.NonPublic);

        static void AssignSceneViewId (SyncVerseView view, ushort id) {
            if (SceneViewIdField == null || id == 0) {
                SyncVerseLog.Error ("Chat: the SyncVerseView has no scene view id. Add the chat in the editor (GameObject > SyncVerse > Chat) so it gets one.");
                return;
            }
            bool wasEnabled = view.enabled;
            view.enabled = false;
            SceneViewIdField.SetValue (view, (int) id);
            view.enabled = wasEnabled;
        }

        // ---- room binding ----------------------------------------------------------

        void Bind (SyncVerseRoom room) {
            if (Room != null) {
                Room.OnJoined -= HandleJoined;
                Room.OnPlayerJoined -= HandlePlayerJoined;
                Room.OnPlayerLeft -= HandlePlayerLeft;
                Room.OnMasterClientChanged -= HandleMasterChanged;
                Room.OnDisconnected -= HandleDisconnected;
            }
            Room = room;
            lines.Clear ();
            archive.Clear ();
            seen.Clear ();
            replay.Clear ();
            typing?.Clear ();
            typingSender?.Reset ();
            receiveLimiter?.Clear ();
            localMutes.Clear ();
            ring = HistoryPages > 0 ? new ChatHistoryRing (HistoryPageSize, HistoryPages) : null;
            nextSeq = 1;
            warnedFlood = false;
            if (Room != null) {
                Room.OnJoined += HandleJoined;
                Room.OnPlayerJoined += HandlePlayerJoined;
                Room.OnPlayerLeft += HandlePlayerLeft;
                Room.OnMasterClientChanged += HandleMasterChanged;
                Room.OnDisconnected += HandleDisconnected;
                if (Room.IsJoined) HandleJoined ();
            }
            OnLinesReset?.Invoke ();
        }

        void HandleJoined () {
            // History pages arrived on open, before we had an id. Show them first, oldest to newest.
            var history = replay.Ordered ();
            replay.Clear ();
            var restored = new List<ChatMessage> ();
            foreach (var m in history) {
                if (!seen.Add (ChatHistoryReplay.Key (m))) continue;
                if (IsMutedForEveryone (m.SenderId)) continue;
                if (!ApplyIncomingFilters (m)) continue;
                m.SenderName = DisplayName (m.SenderName, m.SenderId);
                Archive (m);
                if (ShouldShow (m)) restored.Add (m);
            }
            lines.InsertRange (0, restored);
            Trim ();
            if (Room.IsMasterClient) ring?.Reset (archive);
            if (!string.IsNullOrEmpty (AutoJoinChannels)) {
                foreach (var ch in ChatChannels.ParseList (AutoJoinChannels)) JoinChannel (ch);
            }
            OnLinesReset?.Invoke ();
        }

        void HandlePlayerJoined (Player player) {
            if (Room == null || !Room.IsJoined) return; // the PlayerJoinedEvents sent on open are not news
            if (SystemLines) AddSystem ($"{DisplayName (player)} joined");
        }

        void HandlePlayerLeft (Player player) {
            if (player == null) return;
            if (typing.Set (player.Id, false, Now)) RaiseTyping (player.Id, false);
            receiveLimiter.Forget (player.Id);
            if (SystemLines && Room != null && Room.IsJoined) AddSystem ($"{DisplayName (player)} left");
        }

        void HandleMasterChanged (Player master) {
            // The old master's history pages left the buffered log with them. Republish ours.
            if (ring == null || Room == null || !Room.IsMasterClient) return;
            ring.Reset (archive);
            nextFlush = 0;
        }

        void HandleDisconnected () {
            typing.Clear ();
        }

        // ---- sending ---------------------------------------------------------------

        /// <summary>Sends a line to the room, or to a channel when <paramref name="channel"/> is set.</summary>
        public ChatSendResult Send (string text, string channel = null) {
            string normalizedChannel = null;
            if (!string.IsNullOrEmpty (channel)) {
                normalizedChannel = ChatChannels.Normalize (channel);
                if (normalizedChannel == null || !ChannelExists (normalizedChannel)) return Reject (ChatSendResult.InvalidChannel, $"No channel '{channel}'.");
            }
            var kind = normalizedChannel == null ? ChatKind.Room : ChatKind.Channel;
            return SendLine (kind, text, normalizedChannel ?? string.Empty, null);
        }

        /// <summary>Sends a line to one player. The server delivers it to them only.</summary>
        public ChatSendResult Whisper (Player to, string text) {
            if (to == null || Room == null || to.IsLocal || !Room.Players.ContainsKey (to.Id)) return Reject (ChatSendResult.UnknownPlayer, "That player is not here.");
            return SendLine (ChatKind.Whisper, text, string.Empty, to);
        }

        ChatSendResult SendLine (ChatKind kind, string text, string channel, Player to) {
            if (!IsReady) return Reject (ChatSendResult.NotInRoom, "Not in a room yet.");
            text = Clean (text);
            if (text.Length == 0) return ChatSendResult.Empty;
            if (IsMutedForEveryone (Room.LocalPlayer.Id)) return Reject (ChatSendResult.Muted, "You are muted in this room.");
            var context = new ChatFilterContext (ChatDirection.Outgoing, kind, Room.LocalPlayer.Id, channel);
            bool filtered = false;
            for (int i = 0; i < Filters.Count; i++) {
                var result = SafeFilter (Filters[i], text, context);
                if (result.Action == ChatFilterAction.Block) return Reject (ChatSendResult.Blocked, result.Reason ?? ProfanityFilter.DefaultBlockMessage);
                if (result.Action == ChatFilterAction.Mask) { text = result.Text ?? string.Empty; filtered = true; }
            }
            if (!sendLimiter.TryTake (Now)) {
                return Reject (ChatSendResult.RateLimited, $"Slow down: wait {Math.Ceiling (sendLimiter.WaitTime (Now))} s.");
            }
            var message = new ChatMessage {
                Kind = kind,
                SenderId = Room.LocalPlayer.Id,
                SenderName = DisplayName (Room.LocalPlayer),
                TargetId = to?.Id ?? 0,
                Channel = channel,
                Text = text,
                Seq = nextSeq++,
                SentAtMs = Room.HasServerTime ? Room.ServerTimeMs : 0,
                IsLocal = true,
                WasFiltered = filtered,
            };
            var payload = ChatCodec.EncodeMessage (message);
            if (to != null) View.RPC ("SvChatMsg", to, payload);
            else View.RPC ("SvChatMsg", RpcTarget.Others, payload);
            StopTyping ();
            seen.Add (ChatHistoryReplay.Key (message));
            Archive (message);
            AddLine (message);
            return ChatSendResult.Sent;
        }

        ChatSendResult Reject (ChatSendResult result, string reason) {
            RejectedSends++;
            LastRejection = result;
            LastRejectionReason = reason;
            LastRejectionAt = Now;
            OnSendRejected?.Invoke (result, reason);
            return result;
        }

        // ---- editor diagnostics (read-only; Window > SyncVerse > Chat Diagnostics) ----------------

        /// <summary>The send token bucket (lines left now, refill rate).</summary>
        internal RateLimiter SendLimiter => sendLimiter;
        /// <summary>The clock the limiters run on.</summary>
        internal static double Clock => Now;
        /// <summary>Sends refused since this component started, and the last one.</summary>
        internal int RejectedSends { get; private set; }
        internal ChatSendResult LastRejection { get; private set; }
        internal string LastRejectionReason { get; private set; }
        internal double LastRejectionAt { get; private set; } = double.NegativeInfinity;
        /// <summary>Incoming lines dropped because their sender went over the receive rate limit.</summary>
        internal int DroppedIncoming { get; private set; }

        string Clean (string text) {
            if (string.IsNullOrEmpty (text)) return string.Empty;
            var chars = text.ToCharArray ();
            for (int i = 0; i < chars.Length; i++) if (char.IsControl (chars[i])) chars[i] = ' ';
            return ChatCodec.Clip (new string (chars).Trim (), MaxLength);
        }

        // ---- typing ----------------------------------------------------------------

        /// <summary>Call from your input field's change callback (UIs in this package do). Cheap; sends at most one RPC per interval.</summary>
        public void NotifyInput (string currentText, string channel = null) {
            if (!IsReady) return;
            typingSender.RepeatInterval = TypingRepeatInterval;
            bool hasText = !string.IsNullOrWhiteSpace (currentText);
            string ch = ChatChannels.Normalize (channel) ?? string.Empty;
            if (hasText && ch != typingChannel) typingSender.Reset ();
            if (typingSender.Update (hasText, Now, out bool state)) {
                if (state) typingChannel = ch;
                View.RPC ("SvChatTyping", RpcTarget.Others, state, typingChannel);
            }
        }

        void StopTyping () {
            if (typingSender.Update (false, Now, out bool state) && IsReady) View.RPC ("SvChatTyping", RpcTarget.Others, state, typingChannel);
        }

        /// <summary>Players typing right now (in the room or in a channel you are in).</summary>
        public List<Player> TypingPlayers () {
            var result = new List<Player> ();
            if (Room == null) return result;
            foreach (var id in typing.Typing) if (Room.Players.TryGetValue (id, out var p)) result.Add (p);
            return result;
        }

        void RaiseTyping (ushort id, bool isTyping) {
            if (Room != null && Room.Players.TryGetValue (id, out var p)) OnTypingChanged?.Invoke (p, isTyping);
        }

        // ---- RPC handlers ----------------------------------------------------------

        [SyncRPC]
        void SvChatMsg (byte[] payload, SyncVerseMessageInfo info) {
            CatchUpBinding (info);
            var sender = info.Sender;
            if (sender == null || sender.IsLocal || Room == null) return;
            if (!receiveLimiter.TryTake (sender.Id, Now)) {
                DroppedIncoming++;
                if (!warnedFlood) SyncVerseLog.Warning ($"Chat: dropping lines from {sender} (over the receive rate limit)");
                warnedFlood = true;
                return;
            }
            ChatMessage m;
            try {
                m = ChatCodec.DecodeMessage (payload, sender.Id, sender.NickName);
            } catch (Exception ex) {
                SyncVerseLog.Warning ($"Chat: bad line from {sender}: {ex.Message}");
                return;
            }
            if (m == null) return; // newer format
            if (!seen.Add (ChatHistoryReplay.Key (m))) return;
            if (m.Kind == ChatKind.Whisper) m.TargetId = Room.LocalPlayer.Id;
            m.Text = ChatCodec.Clip (m.Text, MaxLength);
            if (IsMutedForEveryone (sender.Id) || localMutes.Contains (sender.Id)) return;
            if (!ApplyIncomingFilters (m)) return;
            m.SenderName = DisplayName (sender);
            if (typing.Set (sender.Id, false, Now)) RaiseTyping (sender.Id, false);
            Archive (m);
            if (ShouldShow (m)) AddLine (m);
        }

        [SyncRPC]
        void SvChatTyping (bool isTyping, string channel, SyncVerseMessageInfo info) {
            CatchUpBinding (info);
            var sender = info.Sender;
            if (sender == null || sender.IsLocal || Room == null || !Room.IsJoined) return;
            if (localMutes.Contains (sender.Id) || IsMutedForEveryone (sender.Id)) return;
            var ch = ChatChannels.Normalize (channel);
            if (isTyping && ch != null && !ReceiveAllChannels && !IsInChannel (ch)) return;
            if (typing.Set (sender.Id, isTyping, Now)) RaiseTyping (sender.Id, isTyping);
        }

        // One method per page slot: LastBufferedRPC keeps one log entry per (view, method).
        [SyncRPC] void SvChatH0 (byte[] page, SyncVerseMessageInfo info) { ReceivePage (page, info); }
        [SyncRPC] void SvChatH1 (byte[] page, SyncVerseMessageInfo info) { ReceivePage (page, info); }
        [SyncRPC] void SvChatH2 (byte[] page, SyncVerseMessageInfo info) { ReceivePage (page, info); }
        [SyncRPC] void SvChatH3 (byte[] page, SyncVerseMessageInfo info) { ReceivePage (page, info); }
        [SyncRPC] void SvChatH4 (byte[] page, SyncVerseMessageInfo info) { ReceivePage (page, info); }
        [SyncRPC] void SvChatH5 (byte[] page, SyncVerseMessageInfo info) { ReceivePage (page, info); }
        [SyncRPC] void SvChatH6 (byte[] page, SyncVerseMessageInfo info) { ReceivePage (page, info); }
        [SyncRPC] void SvChatH7 (byte[] page, SyncVerseMessageInfo info) { ReceivePage (page, info); }

        void ReceivePage (byte[] page, SyncVerseMessageInfo info) {
            CatchUpBinding (info);
            // Joined clients saw these lines live; pages only matter during the replay on open.
            if (Room == null || Room.IsJoined || HistoryPages == 0) return;
            try {
                if (ChatCodec.TryDecodePage (page, out var first, out var messages)) replay.AddPage (first, messages);
            } catch (Exception ex) {
                SyncVerseLog.Warning ($"Chat: bad history page: {ex.Message}");
            }
        }

        // RPCs can arrive in the frame the room is created, before Update has bound to it.
        void CatchUpBinding (SyncVerseMessageInfo info) {
            var room = info.View != null ? info.View.Room : SyncVerseRoom.Current;
            if (room != null && room != Room) Bind (room);
        }

        void FlushHistory (double now) {
            nextFlush = now + HistoryFlushInterval;
            foreach (var page in ring.TakeDirtyPages ()) {
                View.RPC (ChatHistoryRing.MethodFor (page.Key), RpcTarget.OthersBufferedLast, page.Value);
            }
        }

        // ---- lines -----------------------------------------------------------------

        bool ApplyIncomingFilters (ChatMessage m) {
            var context = new ChatFilterContext (ChatDirection.Incoming, m.Kind, m.SenderId, m.Channel);
            for (int i = 0; i < Filters.Count; i++) {
                var result = SafeFilter (Filters[i], m.Text, context);
                if (result.Action == ChatFilterAction.Block) return false;
                if (result.Action == ChatFilterAction.Mask) { m.Text = result.Text ?? string.Empty; m.WasFiltered = true; }
            }
            return true;
        }

        static ChatFilterResult SafeFilter (IChatFilter filter, string text, ChatFilterContext context) {
            try {
                return filter?.Filter (text, context) ?? ChatFilterResult.Allow (text);
            } catch (Exception ex) {
                Debug.LogException (ex);
                return ChatFilterResult.Allow (text);
            }
        }

        bool ShouldShow (ChatMessage m) {
            if (m.Kind != ChatKind.Channel || m.IsLocal || ReceiveAllChannels) return true;
            return IsInChannel (m.Channel);
        }

        void Archive (ChatMessage m) {
            if (m.Kind != ChatKind.Room && m.Kind != ChatKind.Channel) return;
            archive.Add (m);
            int cap = ring?.Capacity ?? 0;
            if (archive.Count > Math.Max (cap, 1) * 2) archive.RemoveRange (0, archive.Count - Math.Max (cap, 1));
            if (ring != null && Room != null && Room.IsMasterClient) ring.Append (m);
        }

        void AddLine (ChatMessage m) {
            lines.Add (m);
            Trim ();
            OnLine?.Invoke (m);
        }

        void Trim () {
            if (lines.Count > MaxStoredLines) lines.RemoveRange (0, lines.Count - MaxStoredLines);
        }

        /// <summary>Adds a local-only line (never sent).</summary>
        public void AddSystem (string text) {
            AddLine (new ChatMessage { Kind = ChatKind.System, Text = text ?? string.Empty, SentAtMs = Room != null && Room.HasServerTime ? Room.ServerTimeMs : 0 });
        }

        /// <summary>Clears the local view of the chat (does not affect others or the history).</summary>
        public void ClearLines () {
            lines.Clear ();
            OnLinesReset?.Invoke ();
        }

        /// <summary>Nickname to show: trimmed, at most 24 chars, "Player N" when empty or caught by the profanity filter.</summary>
        public string DisplayName (Player player) {
            return player == null ? "?" : DisplayName (player.NickName, player.Id);
        }

        string DisplayName (string raw, ushort id) {
            var name = ChatCodec.Clip ((raw ?? string.Empty).Replace ('\n', ' ').Trim (), 24);
            if (name.Length == 0 || (Profanity != null && Profanity.IsBlockedName (name))) return $"Player {id}";
            return name;
        }

        // ---- channels --------------------------------------------------------------

        /// <summary>Channels defined by the master client (room prop svchat.channels). Empty: any valid name works.</summary>
        public List<string> RoomChannels () {
            if (Room == null || !Room.Props.TryGetValue (ChatChannels.RoomChannelsKey, out var value)) return new List<string> ();
            return ChatChannels.ParseList (value);
        }

        /// <summary>Master client only: the channels that exist in this room.</summary>
        public void SetRoomChannels (params string[] names) {
            if (!IsReady || !Room.IsMasterClient) { SyncVerseLog.Error ("Chat: only the master client can define channels"); return; }
            Room.SetCustomProperties (new StringDictionary { [ChatChannels.RoomChannelsKey] = ChatChannels.FormatList (names) });
        }

        public bool ChannelExists (string channel) {
            var list = RoomChannels ();
            return list.Count == 0 || list.Contains (channel);
        }

        /// <summary>Channels a player listens to (player prop svchat.ch).</summary>
        public List<string> ChannelsOf (Player player) {
            if (player == null || !player.Props.TryGetValue (ChatChannels.PlayerChannelsKey, out var value)) return new List<string> ();
            return ChatChannels.ParseList (value);
        }

        public List<string> MyChannels () {
            return ChannelsOf (Room?.LocalPlayer);
        }

        public bool IsInChannel (string channel) {
            return MyChannels ().Contains (channel);
        }

        public bool JoinChannel (string channel) {
            var ch = ChatChannels.Normalize (channel);
            if (ch == null || !IsReady || !ChannelExists (ch)) return false;
            var mine = MyChannels ();
            if (mine.Contains (ch)) return true;
            mine.Add (ch);
            Room.LocalPlayer.SetCustomProperty (ChatChannels.PlayerChannelsKey, ChatChannels.FormatList (mine));
            return true;
        }

        public void LeaveChannel (string channel) {
            var ch = ChatChannels.Normalize (channel);
            if (ch == null || !IsReady) return;
            var mine = MyChannels ();
            if (!mine.Remove (ch)) return;
            Room.LocalPlayer.SetCustomProperty (ChatChannels.PlayerChannelsKey, ChatChannels.FormatList (mine));
        }

        public List<Player> PlayersInChannel (string channel) {
            var result = new List<Player> ();
            if (Room == null) return result;
            foreach (var p in Room.Players.Values) if (ChannelsOf (p).Contains (channel)) result.Add (p);
            return result;
        }

        // ---- mutes -----------------------------------------------------------------

        /// <summary>Hides a player's lines and typing on this client only.</summary>
        public void SetLocalMute (Player player, bool muted) {
            if (player == null) return;
            if (muted) localMutes.Add (player.Id);
            else localMutes.Remove (player.Id);
        }

        public bool IsLocallyMuted (Player player) {
            return player != null && localMutes.Contains (player.Id);
        }

        /// <summary>Master client only: mutes a player for everyone (room prop svchat.muted). Their client refuses to send and every other client drops their lines.</summary>
        public void MuteForEveryone (Player player, bool muted) {
            if (!IsReady || player == null) return;
            if (!Room.IsMasterClient) { SyncVerseLog.Error ("Chat: only the master client can mute for everyone"); return; }
            var ids = MutedIds ();
            if (muted) ids.Add (player.Id);
            else ids.Remove (player.Id);
            Room.SetCustomProperties (new StringDictionary { [ChatChannels.MutedKey] = ChatChannels.FormatIds (ids) });
        }

        public bool IsMutedForEveryone (ushort playerId) {
            return playerId != 0 && MutedIds ().Contains (playerId);
        }

        HashSet<ushort> MutedIds () {
            if (Room == null || !Room.Props.TryGetValue (ChatChannels.MutedKey, out var value)) return new HashSet<ushort> ();
            return ChatChannels.ParseIds (value);
        }
    }
}
