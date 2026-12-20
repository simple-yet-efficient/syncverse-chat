using System.Collections.Generic;
using NUnit.Framework;
using SyncVerse.Chat.Editor;
using SyncVerse.Editor;

namespace SyncVerse.Chat.Tests {
    public class ChatPanelTests {
        static ChatSnapshot Live (int lines = 0) {
            var recent = new List<ChatLineInfo> ();
            for (int i = 0; i < lines; i++) recent.Add (new ChatLineInfo { Kind = ChatKind.Room, Sender = "P" + i, Text = "hi " + i });
            return new ChatSnapshot {
                IsPlaying = true, HasChat = true, ChatEnabled = true, InRoom = true, RoomName = "chat-demo", LocalPlayerId = 1,
                MyChannels = new List<string> { "general" }, RoomChannels = new List<string> { "general", "team-red" },
                Typing = new List<string> (), Recent = recent, StoredLines = lines, MaxStoredLines = 200, MaxLength = 300,
                HistoryLines = 64, ProfanityFilter = true, Burst = 5, PerSecond = 1, Available = 5,
                SinceRejection = double.PositiveInfinity,
            };
        }

        [Test]
        public void EditModeStates () {
            var none = ChatDiagnosticsModel.Select (new ChatSnapshot ());
            Assert.AreEqual (PanelKind.Empty, none.Kind);
            Assert.AreEqual (PanelAction.AddComponent, none.Action);
            Assert.AreEqual ("Add Chat", none.ActionLabel);

            // The Chat Demo bootstrap creates the chat on Play, so the scene counts as ready.
            Assert.AreEqual (PanelAction.EnterPlayMode, ChatDiagnosticsModel.Select (new ChatSnapshot { SceneHasBootstrap = true }).Action);
            Assert.AreEqual (PanelAction.EnterPlayMode, ChatDiagnosticsModel.Select (new ChatSnapshot { HasChat = true }).Action);
        }

        [Test]
        public void PlayModeStatesInOrder () {
            var s = Live ();
            s.HasChat = false;
            Assert.AreEqual (PanelAction.OpenWizard, ChatDiagnosticsModel.Select (s).Action);

            s = Live ();
            s.ChatEnabled = false;
            Assert.AreEqual ("Chat is disabled", ChatDiagnosticsModel.Select (s).Title);

            s = Live ();
            s.InRoom = false;
            Assert.AreEqual (PanelKind.Waiting, ChatDiagnosticsModel.Select (s).Kind);

            s = Live ();
            s.MutedForEveryone = true;
            var muted = ChatDiagnosticsModel.Select (s);
            Assert.AreEqual (PanelKind.Error, muted.Kind);
            StringAssert.Contains ("MuteForEveryone", muted.Message);
        }

        [Test]
        public void LiveStateNamesRoomChannelsAndLines () {
            var empty = ChatDiagnosticsModel.Select (Live ());
            Assert.AreEqual (PanelKind.Live, empty.Kind);
            Assert.AreEqual ("Chat on in \"chat-demo\"", empty.Title);
            Assert.AreEqual ("Channels: #general. No messages yet: type in the Game view or send a test line below.", empty.Message);
            Assert.AreEqual ("Channels: #general. 3 lines.", ChatDiagnosticsModel.Select (Live (3)).Message);
        }

        [Test]
        public void RateLimitStates () {
            var s = Live ();
            var full = ChatDiagnosticsModel.DescribeRate (s);
            Assert.AreEqual ("Ready: 5 of 5 lines", full.Status);
            Assert.AreEqual (Severity.Good, full.Severity);
            Assert.AreEqual (1f, full.Fill01, 1e-5f);
            Assert.AreEqual ("Burst 5, then 1 per second.", full.Detail);

            s.Available = 1.4;
            var low = ChatDiagnosticsModel.DescribeRate (s);
            Assert.AreEqual ("1 of 5 lines left, refilling", low.Status);
            Assert.AreEqual (Severity.Warning, low.Severity);

            s.Available = 0.25;
            s.RejectedSends = 2;
            s.LastRejection = ChatSendResult.RateLimited;
            s.SinceRejection = 1.2;
            s.DroppedIncoming = 4;
            var limited = ChatDiagnosticsModel.DescribeRate (s);
            Assert.AreEqual ("Limited: next line in 0.8 s", limited.Status);
            Assert.AreEqual (Severity.Bad, limited.Severity);
            Assert.AreEqual ("Burst 5, then 1 per second. Refused sends: 2 (last too fast, 1 s ago). Dropped from flooding players: 4.", limited.Detail);

            s.SinceRejection = 60;
            StringAssert.DoesNotContain ("last", ChatDiagnosticsModel.DescribeRate (s).Detail);
        }

        [Test]
        public void RateLimiterPeekDoesNotTakeTokens () {
            var limiter = new RateLimiter (3, 1);
            Assert.AreEqual (3, limiter.Peek (0), 1e-9);
            Assert.IsTrue (limiter.TryTake (0));
            Assert.IsTrue (limiter.TryTake (0));
            Assert.AreEqual (1, limiter.Peek (0), 1e-9);
            Assert.AreEqual (1.5, limiter.Peek (0.5), 1e-9);
            Assert.AreEqual (1.5, limiter.Peek (0.5), 1e-9);
            Assert.AreEqual (3, limiter.Peek (10), 1e-9);
            Assert.IsTrue (limiter.TryTake (0.5));
            Assert.AreEqual (0.5, limiter.Peek (0.5), 1e-9);
        }

        [Test]
        public void RowsWhileLive () {
            var model = new ChatDiagnosticsModel ();
            var s = Live (2);
            s.Typing.Add ("Guest123");
            model.Update (s);
            Assert.IsTrue (model.ShowLive);
            var labels = new List<string> ();
            foreach (var r in model.Rows) labels.Add (r.Label);
            CollectionAssert.AreEqual (new[] { "Room", "Your channels", "Room channels", "Typing", "Lines", "History", "Max length", "Profanity filter" }, labels);
            Assert.AreEqual ("#general, #team-red", model.Rows[2].Value);
            Assert.AreEqual ("Guest123", model.Rows[3].Value);
            Assert.AreEqual (2, model.Recent.Count);

            s.IsPlaying = false;
            model.Update (s);
            Assert.IsFalse (model.ShowLive);
            Assert.AreEqual (0, model.Rows.Count);
            Assert.AreEqual (0, model.Recent.Count);
        }

        [Test]
        public void LineFormatting () {
            var room = new ChatLineInfo { Kind = ChatKind.Room, Sender = "Ana", Text = "hi\nthere", IsLocal = true };
            Assert.AreEqual ("ROOM", ChatDiagnosticsModel.Tag (room));
            Assert.AreEqual ("Ana (you): hi there", ChatDiagnosticsModel.LineText (room));
            var channel = new ChatLineInfo { Kind = ChatKind.Channel, Channel = "team-red", Sender = "Bo", Text = "go" };
            Assert.AreEqual ("#team-red", ChatDiagnosticsModel.Tag (channel));
            var system = new ChatLineInfo { Kind = ChatKind.System, Text = "Bo joined" };
            Assert.AreEqual ("SYSTEM", ChatDiagnosticsModel.Tag (system));
            Assert.AreEqual ("Bo joined", ChatDiagnosticsModel.LineText (system));
            Assert.AreEqual (10, ChatDiagnosticsModel.LineText (new ChatLineInfo { Kind = ChatKind.System, Text = new string ('x', 50) }, 10).Length);
            StringAssert.Contains ("history", ChatDiagnosticsModel.LineTooltip (new ChatLineInfo { FromHistory = true, WasFiltered = true }));
            StringAssert.Contains ("filter", ChatDiagnosticsModel.LineTooltip (new ChatLineInfo { FromHistory = true, WasFiltered = true }));
        }
    }
}
