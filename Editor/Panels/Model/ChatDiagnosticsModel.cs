using System;
using System.Collections.Generic;
using System.Globalization;
using SyncVerse.Editor;

namespace SyncVerse.Chat.Editor {
    /// <summary>One chat line as the panel shows it.</summary>
    internal struct ChatLineInfo {
        public ChatKind Kind;
        public string Sender;
        public string Channel;
        public string Text;
        public bool IsLocal;
        public bool FromHistory;
        public bool WasFiltered;
    }

    /// <summary>What the Chat Diagnostics window reads each tick. Pure data, so the model is testable without Unity.</summary>
    internal struct ChatSnapshot {
        public bool IsPlaying;
        /// <summary>A SyncVerseChat exists (Play Mode: running; Edit Mode: in the open scene).</summary>
        public bool HasChat;
        /// <summary>Edit Mode: the Chat Demo bootstrap is in the scene (it creates the chat on Play).</summary>
        public bool SceneHasBootstrap;
        public bool ChatEnabled;
        public bool InRoom;
        public string RoomName;
        public int LocalPlayerId;
        public List<string> MyChannels;
        public List<string> RoomChannels;
        public List<string> Typing;
        /// <summary>The newest lines, oldest first.</summary>
        public List<ChatLineInfo> Recent;
        public int StoredLines;
        public int MaxStoredLines;
        public int MaxLength;
        public int HistoryLines;
        public bool ProfanityFilter;
        public bool MutedForEveryone;

        // Send rate limit (token bucket).
        public int Burst;
        public double PerSecond;
        public double Available;
        public int RejectedSends;
        public ChatSendResult LastRejection;
        public string LastRejectionReason;
        /// <summary>Seconds since the last refused send; infinity when none.</summary>
        public double SinceRejection;
        public int DroppedIncoming;
    }

    /// <summary>The rate-limit card: tokens left, a one-line status and its colour.</summary>
    internal struct RateLimitView {
        public float Fill01;
        public string Status;
        public string Detail;
        public Severity Severity;
    }

    /// <summary>Turns <see cref="ChatSnapshot"/>s into the banner, rows, recent lines and rate-limit view.</summary>
    internal sealed class ChatDiagnosticsModel {
        public const int RecentCount = 8;
        /// <summary>A refused send stays highlighted this long.</summary>
        public const double RecentRejectionSeconds = 10;

        public PanelState State { get; private set; }
        public List<DiagnosticsRow> Rows { get; } = new List<DiagnosticsRow> ();
        public List<ChatLineInfo> Recent { get; } = new List<ChatLineInfo> ();
        public RateLimitView Rate { get; private set; }
        public bool ShowLive { get; private set; }

        public void Update (ChatSnapshot s) {
            State = Select (s);
            Rows.Clear ();
            Recent.Clear ();
            ShowLive = s.IsPlaying && s.HasChat && s.ChatEnabled;
            if (!ShowLive) {
                Rate = default;
                return;
            }
            Rate = DescribeRate (s);
            Add ("Room", s.InRoom ? (string.IsNullOrEmpty (s.RoomName) ? "-" : s.RoomName) + "   you are #" + s.LocalPlayerId : "not joined",
                "Chat follows SyncVerseRoom.Current.", s.InRoom ? Severity.Good : Severity.Warning);
            Add ("Your channels", ListOrNone (s.MyChannels, "room only"),
                "Channels you joined (SyncVerseChat.JoinChannel, or Auto Join Channels in the inspector). Room lines reach everyone.", Severity.Neutral);
            Add ("Room channels", ListOrNone (s.RoomChannels, "none defined"),
                "Channels the master client defined for this room (SyncVerseChat.SetRoomChannels).", Severity.Neutral);
            Add ("Typing", s.Typing == null || s.Typing.Count == 0 ? "nobody" : string.Join (", ", s.Typing.ToArray ()), "Players typing right now (SyncVerseChat.NotifyInput).", Severity.Neutral);
            Add ("Lines", s.StoredLines + " / " + s.MaxStoredLines, "Lines kept for the UI (Max Stored Lines). Older ones scroll out.", Severity.Neutral);
            Add ("History", s.HistoryLines > 0 ? s.HistoryLines + " lines for late joiners" : "off",
                "History Pages x Page Size: lines the master client keeps in the server's buffered log for players who join later.", Severity.Neutral);
            Add ("Max length", s.MaxLength + " characters", "Longer input is cut.", Severity.Neutral);
            Add ("Profanity filter", s.ProfanityFilter ? "on (English, Arabic)" : "off", "Masks or blocks matching words. Add your own IChatFilter to Filters.", Severity.Neutral);
            if (s.MutedForEveryone) Add ("Muted", "you are muted in this room", "The master client muted you; your lines are refused.", Severity.Bad);
            if (s.Recent != null) Recent.AddRange (s.Recent);
        }

        public static PanelState Select (ChatSnapshot s) {
            if (!s.IsPlaying) {
                if (!s.HasChat && !s.SceneHasBootstrap) {
                    return Make (PanelKind.Empty, "No chat in this scene",
                        "Add one with GameObject > SyncVerse > Chat (uGUI or UI Toolkit), or open the Chat Demo scene from the setup wizard.",
                        PanelAction.AddComponent, "Add Chat");
                }
                return Make (PanelKind.Empty, "Ready", "Press Play to see the channel, the last messages and the rate limit.", PanelAction.EnterPlayMode, "Enter Play Mode");
            }
            if (!s.HasChat) {
                return Make (PanelKind.Empty, "Playing, but no chat",
                    "No SyncVerseChat is running in this scene. Stop Play, then add one (GameObject > SyncVerse > Chat (uGUI) or Chat (UI Toolkit)) or open the Chat Demo scene.",
                    PanelAction.OpenWizard, "Open chat setup");
            }
            if (!s.ChatEnabled) {
                return Make (PanelKind.Empty, "Chat is disabled", "The SyncVerseChat component (or its GameObject) is disabled. Enable it in the Inspector to send and receive lines.", PanelAction.None, null);
            }
            if (!s.InRoom) {
                return Make (PanelKind.Waiting, "Waiting for a room",
                    "Chat starts once this player joins a SyncVerse room. Window > SyncVerse > Diagnostics shows the connection.", PanelAction.None, null);
            }
            if (s.MutedForEveryone) {
                return Make (PanelKind.Error, "You are muted in this room",
                    "The master client muted you, so your lines are refused. The master can unmute you with SyncVerseChat.MuteForEveryone.", PanelAction.None, null);
            }
            string where = string.IsNullOrEmpty (s.RoomName) ? "the room" : "\"" + s.RoomName + "\"";
            string channels = s.MyChannels != null && s.MyChannels.Count > 0 ? "Channels: #" + string.Join (", #", s.MyChannels.ToArray ()) + ". " : string.Empty;
            string lines = s.StoredLines == 0 ? "No messages yet: type in the Game view or send a test line below." : s.StoredLines + (s.StoredLines == 1 ? " line." : " lines.");
            return Make (PanelKind.Live, "Chat on in " + where, channels + lines, PanelAction.None, null);
        }

        /// <summary>Tokens left as a bar, and the state in words: ready, nearly out, or limited with the wait.</summary>
        public static RateLimitView DescribeRate (ChatSnapshot s) {
            int burst = Math.Max (1, s.Burst);
            double available = Math.Max (0, Math.Min (burst, s.Available));
            int whole = (int) Math.Floor (available + 1e-9);
            var v = new RateLimitView { Fill01 = (float) (available / burst) };
            if (whole < 1) {
                double wait = s.PerSecond > 0 ? (1 - available) / s.PerSecond : 0;
                v.Status = "Limited: next line in " + wait.ToString ("0.0", CultureInfo.InvariantCulture) + " s";
                v.Severity = Severity.Bad;
            } else if (whole < burst) {
                v.Status = whole + " of " + burst + " lines left, refilling";
                v.Severity = whole == 1 ? Severity.Warning : Severity.Good;
            } else {
                v.Status = "Ready: " + burst + " of " + burst + " lines";
                v.Severity = Severity.Good;
            }
            string refill = s.PerSecond.ToString (s.PerSecond < 1 ? "0.##" : "0.#", CultureInfo.InvariantCulture);
            string detail = "Burst " + burst + ", then " + refill + " per second.";
            if (s.RejectedSends > 0) {
                detail += " Refused sends: " + s.RejectedSends;
                if (!double.IsInfinity (s.SinceRejection) && s.SinceRejection <= RecentRejectionSeconds) {
                    detail += " (last " + RejectionLabel (s.LastRejection) + ", " + Math.Max (0, Math.Round (s.SinceRejection)).ToString ("0", CultureInfo.InvariantCulture) + " s ago)";
                }
                detail += ".";
            }
            if (s.DroppedIncoming > 0) detail += " Dropped from flooding players: " + s.DroppedIncoming + ".";
            v.Detail = detail;
            return v;
        }

        public static string RejectionLabel (ChatSendResult result) {
            switch (result) {
                case ChatSendResult.RateLimited: return "too fast";
                case ChatSendResult.Blocked: return "blocked by a filter";
                case ChatSendResult.Muted: return "muted";
                case ChatSendResult.NotInRoom: return "not in a room";
                case ChatSendResult.InvalidChannel: return "unknown channel";
                case ChatSendResult.UnknownPlayer: return "unknown player";
                case ChatSendResult.Empty: return "empty line";
                default: return result.ToString ();
            }
        }

        /// <summary>"ROOM", "#general", "WHISPER" or "SYSTEM" for a line's tag.</summary>
        public static string Tag (ChatLineInfo line) {
            switch (line.Kind) {
                case ChatKind.Channel: return "#" + line.Channel;
                case ChatKind.Whisper: return "WHISPER";
                case ChatKind.System: return "SYSTEM";
                default: return "ROOM";
            }
        }

        /// <summary>"Sender: text" (system lines have no sender), cut to one row.</summary>
        public static string LineText (ChatLineInfo line, int maxChars = 120) {
            string text = (line.Text ?? string.Empty).Replace ('\n', ' ').Replace ('\r', ' ');
            if (line.Kind != ChatKind.System) text = (string.IsNullOrEmpty (line.Sender) ? "?" : line.Sender) + (line.IsLocal ? " (you)" : string.Empty) + ": " + text;
            if (text.Length > maxChars) text = text.Substring (0, maxChars - 1) + "…";
            return text;
        }

        /// <summary>Hover text for a line: where it came from and whether a filter changed it.</summary>
        public static string LineTooltip (ChatLineInfo line) {
            var parts = new List<string> ();
            parts.Add (line.FromHistory ? "From history (sent before you joined)." : "Live.");
            if (line.WasFiltered) parts.Add ("A filter changed this line.");
            return string.Join (" ", parts.ToArray ());
        }

        static string ListOrNone (List<string> items, string none) {
            if (items == null || items.Count == 0) return none;
            return "#" + string.Join (", #", items.ToArray ());
        }

        void Add (string label, string value, string tooltip, Severity severity) {
            Rows.Add (new DiagnosticsRow { Label = label, Value = value, Tooltip = tooltip, Severity = severity });
        }

        static PanelState Make (PanelKind kind, string title, string message, PanelAction action, string actionLabel) {
            return new PanelState { Kind = kind, Title = title, Message = message, Action = action, ActionLabel = actionLabel ?? string.Empty };
        }
    }
}
