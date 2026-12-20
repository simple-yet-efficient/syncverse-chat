using System.Collections.Generic;
using SyncVerse.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SyncVerse.Chat.Editor {
    /// <summary>
    /// Window > SyncVerse > Chat Diagnostics: the room and channels, the last messages, the send rate limit (lines left,
    /// refusals) and a test line box. Copies SyncVerseChat state into a <see cref="ChatSnapshot"/> four times a second;
    /// <see cref="ChatDiagnosticsModel"/> decides what to show.
    /// </summary>
    public sealed class ChatDiagnosticsWindow : EditorWindow {
        const long RefreshMs = 250;

        readonly ChatDiagnosticsModel model = new ChatDiagnosticsModel ();
        bool builtForDark;
        IVisualElementScheduledItem ticker;
        bool sceneDirty = true;
        bool sceneHasChat, sceneHasBootstrap;

        VisualElement bannerHost, messagesCard, messagesList, rateCard, statsCard;
        Label noMessages, rateStatus, rateDetail, sendResult;
        PanelStyle.Meter rateMeter;
        TextField sendField;
        readonly List<PanelStyle.StatRow> statRows = new List<PanelStyle.StatRow> ();
        readonly List<LineRow> lineRows = new List<LineRow> ();
        PanelKind shownKind = (PanelKind) (-1);
        string shownTitle, shownMessage;

        [MenuItem ("Window/SyncVerse/Chat Diagnostics", false, 2021)]
        public static void Open () {
            var w = GetWindow<ChatDiagnosticsWindow> ();
            w.titleContent = PanelStyle.TitleContent ("Chat Diagnostics");
            w.minSize = new Vector2 (380, 380);
            w.Show ();
        }

        void OnEnable () {
            titleContent = PanelStyle.TitleContent ("Chat Diagnostics");
            EditorApplication.hierarchyChanged += MarkSceneDirty;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        void OnDisable () {
            EditorApplication.hierarchyChanged -= MarkSceneDirty;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        }

        void MarkSceneDirty () => sceneDirty = true;

        void OnPlayModeChanged (PlayModeStateChange change) {
            sceneDirty = true;
            if (sendResult != null) sendResult.text = string.Empty;
            Tick ();
        }

        public void CreateGUI () {
            builtForDark = PanelStyle.IsDark;
            shownKind = (PanelKind) (-1);
            statRows.Clear ();
            lineRows.Clear ();
            var scroll = PanelStyle.Root (rootVisualElement, "Chat Diagnostics", "Channels, messages and rate limits", SetupWizardWindow.PackageVersion (typeof (ChatDiagnosticsWindow)));

            bannerHost = new VisualElement ();
            scroll.Add (bannerHost);

            // Last messages, newest at the bottom, plus a test line.
            messagesCard = PanelStyle.Card ();
            messagesCard.Add (PanelStyle.SectionTitle ("LAST MESSAGES"));
            noMessages = PanelStyle.MutedText ("No messages yet. Type in the Game view chat box, or send a test line below.");
            messagesCard.Add (noMessages);
            messagesList = new VisualElement ();
            messagesCard.Add (messagesList);
            var sendRow = PanelStyle.HRow ();
            sendRow.style.marginTop = PanelStyle.S2;
            sendField = new TextField { tooltip = "Sends with SyncVerseChat.Send, like the in-game box (commands such as /join work there, not here)." };
            sendField.style.flexGrow = 1;
            sendField.style.marginLeft = 0;
            sendField.RegisterCallback<KeyDownEvent> (e => {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) SendTestLine ();
            });
            sendRow.Add (sendField);
            sendRow.Add (PanelStyle.SecondaryButton ("Send", SendTestLine, "Send this line to the room as the local player."));
            messagesCard.Add (sendRow);
            sendResult = PanelStyle.MutedText (string.Empty);
            messagesCard.Add (sendResult);
            scroll.Add (messagesCard);

            // Send rate limit.
            rateCard = PanelStyle.Card ();
            rateCard.Add (PanelStyle.SectionTitle ("RATE LIMIT"));
            var rateRow = PanelStyle.HRow ();
            rateRow.tooltip = "Lines you may send right now. The bucket holds Send Burst lines and refills at Send Per Second.";
            rateMeter = new PanelStyle.Meter (10);
            rateRow.Add (rateMeter);
            rateCard.Add (rateRow);
            rateStatus = PanelStyle.Text (string.Empty, 12, true);
            rateStatus.style.marginTop = PanelStyle.S1;
            rateCard.Add (rateStatus);
            rateDetail = PanelStyle.MutedText (string.Empty);
            rateDetail.style.whiteSpace = WhiteSpace.Normal;
            rateCard.Add (rateDetail);
            scroll.Add (rateCard);

            statsCard = PanelStyle.Card ();
            statsCard.Add (PanelStyle.SectionTitle ("CHAT"));
            scroll.Add (statsCard);

            var foot = PanelStyle.HRow ();
            foot.style.marginTop = PanelStyle.S1;
            foot.Add (PanelStyle.SecondaryButton ("Chat Setup", ChatPanels.OpenSetup, "Server connection and the Chat Demo scene."));
            foot.Add (PanelStyle.SecondaryButton ("Room Diagnostics", DiagnosticsWindow.Open, "Connection, ping and traffic of the room chat rides on."));
            scroll.Add (foot);

            // CreateGUI runs again on a skin change; the root keeps its scheduler, so start the refresh only once.
            if (ticker == null) ticker = rootVisualElement.schedule.Execute (Tick).Every (RefreshMs);
            Tick ();
        }

        void SendTestLine () {
            var chat = SyncVerseChat.Instance;
            string text = sendField.value;
            if (chat == null || !EditorApplication.isPlaying) {
                sendResult.text = "Press Play first.";
                return;
            }
            var result = chat.Send (text);
            if (result == ChatSendResult.Sent) {
                sendField.SetValueWithoutNotify (string.Empty);
                sendResult.text = string.Empty;
            } else {
                sendResult.text = "Not sent: " + ChatDiagnosticsModel.RejectionLabel (result)
                    + (string.IsNullOrEmpty (chat.LastRejectionReason) ? "." : ". " + chat.LastRejectionReason);
            }
            Tick ();
        }

        void Tick () {
            if (bannerHost == null) return;
            if (builtForDark != PanelStyle.IsDark) {
                CreateGUI ();
                return;
            }
            model.Update (Snapshot ());
            Draw ();
        }

        ChatSnapshot Snapshot () {
            var s = new ChatSnapshot { IsPlaying = EditorApplication.isPlaying };
            if (!s.IsPlaying) {
                if (sceneDirty) {
                    sceneDirty = false;
                    var type = SampleScenes.FindBootstrap (ChatPanels.Sample);
#if UNITY_2023_1_OR_NEWER
                    sceneHasChat = Object.FindFirstObjectByType<SyncVerseChat> (FindObjectsInactive.Include) != null;
                    sceneHasBootstrap = type != null && Object.FindFirstObjectByType (type, FindObjectsInactive.Include) != null;
#else
                    sceneHasChat = Object.FindObjectOfType<SyncVerseChat> (true) != null;
                    sceneHasBootstrap = type != null && Object.FindObjectOfType (type, true) != null;
#endif
                }
                s.HasChat = sceneHasChat;
                s.SceneHasBootstrap = sceneHasBootstrap;
                return s;
            }

            var chat = SyncVerseChat.Instance;
            if (chat == null) {
                // Instance is cleared in OnDisable, so a disabled chat only shows up in a scene search.
                if (sceneDirty) {
                    sceneDirty = false;
#if UNITY_2023_1_OR_NEWER
                    sceneHasChat = Object.FindFirstObjectByType<SyncVerseChat> (FindObjectsInactive.Include) != null;
#else
                    sceneHasChat = Object.FindObjectOfType<SyncVerseChat> (true) != null;
#endif
                }
                s.HasChat = sceneHasChat;
                s.ChatEnabled = false;
                return s;
            }
            sceneDirty = true;
            s.HasChat = true;
            s.ChatEnabled = chat.isActiveAndEnabled;
            var room = chat.Room;
            s.InRoom = room != null && room.IsJoined;
            if (s.InRoom) {
                s.RoomName = room.Info?.Name;
                s.LocalPlayerId = room.LocalPlayer != null ? room.LocalPlayer.Id : 0;
                s.MutedForEveryone = room.LocalPlayer != null && chat.IsMutedForEveryone (room.LocalPlayer.Id);
                s.MyChannels = chat.MyChannels ();
                s.RoomChannels = chat.RoomChannels ();
                s.Typing = new List<string> ();
                foreach (var p in chat.TypingPlayers ()) s.Typing.Add (chat.DisplayName (p));
            }
            var lines = chat.Lines;
            s.StoredLines = lines.Count;
            s.Recent = new List<ChatLineInfo> ();
            for (int i = System.Math.Max (0, lines.Count - ChatDiagnosticsModel.RecentCount); i < lines.Count; i++) {
                var m = lines[i];
                s.Recent.Add (new ChatLineInfo {
                    Kind = m.Kind, Sender = m.SenderName, Channel = m.Channel, Text = m.Text,
                    IsLocal = m.IsLocal, FromHistory = m.FromHistory, WasFiltered = m.WasFiltered,
                });
            }
            s.MaxStoredLines = chat.MaxStoredLines;
            s.MaxLength = chat.MaxLength;
            s.HistoryLines = chat.HistoryPages * chat.HistoryPageSize;
            s.ProfanityFilter = chat.Profanity != null;

            var limiter = chat.SendLimiter;
            double now = SyncVerseChat.Clock;
            s.Burst = limiter != null ? limiter.Burst : chat.SendBurst;
            s.PerSecond = limiter != null ? limiter.PerSecond : chat.SendPerSecond;
            s.Available = limiter != null ? limiter.Peek (now) : s.Burst;
            s.RejectedSends = chat.RejectedSends;
            s.LastRejection = chat.LastRejection;
            s.LastRejectionReason = chat.LastRejectionReason;
            s.SinceRejection = now - chat.LastRejectionAt;
            s.DroppedIncoming = chat.DroppedIncoming;
            return s;
        }

        void Draw () {
            var state = model.State;
            if (state.Kind != shownKind || state.Title != shownTitle || state.Message != shownMessage) {
                shownKind = state.Kind;
                shownTitle = state.Title;
                shownMessage = state.Message;
                bannerHost.Clear ();
                bannerHost.Add (PanelStyle.StateBanner (state, () => Run (state.Action)));
            }

            bool live = model.ShowLive;
            messagesCard.style.display = live ? DisplayStyle.Flex : DisplayStyle.None;
            rateCard.style.display = live ? DisplayStyle.Flex : DisplayStyle.None;
            statsCard.style.display = live ? DisplayStyle.Flex : DisplayStyle.None;
            if (!live) return;

            var rate = model.Rate;
            rateMeter.Set (rate.Fill01, PanelStyle.SeverityColor (rate.Severity));
            rateStatus.text = rate.Status;
            rateStatus.style.color = PanelStyle.SeverityColor (rate.Severity);
            rateDetail.text = rate.Detail;

            var recent = model.Recent;
            noMessages.style.display = recent.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            while (lineRows.Count < recent.Count) {
                var row = new LineRow ();
                lineRows.Add (row);
                messagesList.Add (row);
            }
            for (int i = 0; i < lineRows.Count; i++) {
                bool used = i < recent.Count;
                lineRows[i].style.display = used ? DisplayStyle.Flex : DisplayStyle.None;
                if (used) lineRows[i].Set (recent[i]);
            }

            while (statRows.Count < model.Rows.Count) {
                var row = new PanelStyle.StatRow ();
                statRows.Add (row);
                statsCard.Add (row);
            }
            for (int i = 0; i < statRows.Count; i++) {
                bool used = i < model.Rows.Count;
                statRows[i].style.display = used ? DisplayStyle.Flex : DisplayStyle.None;
                if (used) statRows[i].Set (model.Rows[i]);
            }
        }

        static void Run (PanelAction action) {
            switch (action) {
                case PanelAction.OpenWizard:
                    ChatPanels.OpenSetup ();
                    break;
                case PanelAction.EnterPlayMode:
                    EditorApplication.isPlaying = true;
                    break;
                case PanelAction.AddComponent:
                    ChatPanels.AddChatToScene ();
                    break;
                case PanelAction.OpenSampleScene:
                    SampleScenes.Open (SampleScenes.FindScene (ChatPanels.Sample));
                    break;
            }
        }

        /// <summary>One chat line: a kind tag (ROOM, #channel, WHISPER, SYSTEM) and "sender: text".</summary>
        sealed class LineRow : VisualElement {
            readonly Label tag;
            readonly Label text;

            public LineRow () {
                style.flexDirection = FlexDirection.Row;
                style.alignItems = Align.Center;
                style.minHeight = 20;
                tag = PanelStyle.Pill ("ROOM", PanelStyle.Colors.Muted);
                tag.style.marginRight = PanelStyle.S2;
                tag.style.minWidth = 58;
                tag.style.unityTextAlign = TextAnchor.MiddleCenter;
                Add (tag);
                text = PanelStyle.Text (string.Empty, 12);
                text.style.flexGrow = 1;
                text.style.flexShrink = 1;
                text.style.overflow = Overflow.Hidden;
                text.style.textOverflow = TextOverflow.Ellipsis;
                Add (text);
            }

            public void Set (ChatLineInfo line) {
                var p = PanelStyle.Colors;
                Color color;
                switch (line.Kind) {
                    case ChatKind.Channel: color = p.Accent; break;
                    case ChatKind.Whisper: color = p.Warning; break;
                    case ChatKind.System: color = p.Muted; break;
                    default: color = p.Good; break;
                }
                PanelStyle.SetPill (tag, ChatDiagnosticsModel.Tag (line), color);
                text.text = ChatDiagnosticsModel.LineText (line);
                text.style.color = line.Kind == ChatKind.System || line.FromHistory ? p.Muted : StyleKeyword.Null;
                text.style.unityFontStyleAndWeight = line.IsLocal ? FontStyle.Bold : FontStyle.Normal;
                tooltip = ChatDiagnosticsModel.LineTooltip (line);
            }
        }
    }
}
