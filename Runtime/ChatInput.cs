using System;

namespace SyncVerse.Chat {
    /// <summary>
    /// What the drop-in panels do with a submitted line. Plain text goes to <paramref name="channel"/> (or the room);
    /// commands: <c>/w name text</c> whisper, <c>/c channel text</c> one line to a channel, <c>/join channel</c>,
    /// <c>/leave channel</c>, <c>/mute name</c> and <c>/unmute name</c> (local), <c>/help</c>.
    /// </summary>
    public static class ChatInput {
        public static ChatSendResult Submit (SyncVerseChat chat, string input, string channel = null) {
            if (chat == null) return ChatSendResult.NotInRoom;
            if (!ChatFormat.TryParseCommand (input, out var command, out var arg, out var rest)) return chat.Send (input, channel);
            switch (command) {
                case "w":
                case "whisper":
                case "msg": {
                    var target = FindPlayer (chat, arg);
                    if (target == null) { chat.AddSystem ($"No player called '{arg}'."); return ChatSendResult.UnknownPlayer; }
                    return chat.Whisper (target, rest);
                }
                case "c":
                case "ch":
                    return chat.Send (rest, arg);
                case "join":
                    if (chat.JoinChannel (arg)) { chat.AddSystem ($"Joined #{ChatChannels.Normalize (arg)}"); return ChatSendResult.Sent; }
                    chat.AddSystem ($"No channel '{arg}'.");
                    return ChatSendResult.InvalidChannel;
                case "leave":
                    chat.LeaveChannel (arg);
                    chat.AddSystem ($"Left #{ChatChannels.Normalize (arg) ?? arg}");
                    return ChatSendResult.Sent;
                case "mute":
                case "unmute": {
                    var target = FindPlayer (chat, arg);
                    if (target == null) { chat.AddSystem ($"No player called '{arg}'."); return ChatSendResult.UnknownPlayer; }
                    chat.SetLocalMute (target, command == "mute");
                    chat.AddSystem ($"{(command == "mute" ? "Muted" : "Unmuted")} {chat.DisplayName (target)} (only for you)");
                    return ChatSendResult.Sent;
                }
                case "help":
                    chat.AddSystem ("/w name text · /c channel text · /join channel · /leave channel · /mute name · /unmute name");
                    return ChatSendResult.Sent;
            }
            chat.AddSystem ($"Unknown command /{command}. Try /help.");
            return ChatSendResult.Empty;
        }

        /// <summary>Finds a player by display name or nickname (case-insensitive), or by "#id".</summary>
        public static Player FindPlayer (SyncVerseChat chat, string name) {
            if (chat?.Room == null || string.IsNullOrEmpty (name)) return null;
            if (name[0] == '#' && ushort.TryParse (name.Substring (1), out var id)) {
                return chat.Room.Players.TryGetValue (id, out var byId) ? byId : null;
            }
            foreach (var p in chat.Room.Players.Values) {
                if (string.Equals (p.NickName, name, StringComparison.OrdinalIgnoreCase)) return p;
            }
            foreach (var p in chat.Room.Players.Values) {
                if (string.Equals (chat.DisplayName (p), name, StringComparison.OrdinalIgnoreCase)) return p;
            }
            return null;
        }
    }
}
