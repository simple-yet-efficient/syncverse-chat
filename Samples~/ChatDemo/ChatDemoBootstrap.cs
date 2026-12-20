using SyncVerse.Chat.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace SyncVerse.Chat.Samples {
    /// <summary>
    /// Chat demo in one component: connects (SyncVerse Cloud with an App ID, or a self-hosted server URL), joins or
    /// creates the room "chat-demo", defines two channels and shows the chat. Put it on an empty GameObject in an empty
    /// scene and press Play in two editors or builds. See README.md in this folder.
    /// </summary>
    public sealed class ChatDemoBootstrap : MonoBehaviour {
        public enum UiKind { UGUI, UIToolkit }

        [Tooltip ("SyncVerse Cloud App ID. Empty: use ServerUrl (self-hosted) or Resources/SyncVerseSettings.")]
        public string AppId = "";
        [Tooltip ("Self-hosted server, e.g. ws://localhost:9000. Used when AppId is empty.")]
        public string ServerUrl = "ws://localhost:9000";
        public string RoomName = "chat-demo";
        public string NickName = "";
        public UiKind Ui = UiKind.UGUI;

        SyncVerseMaster master;
        SyncVerseRoom room;

        void Start () {
            if (string.IsNullOrEmpty (NickName)) NickName = "Guest" + Random.Range (100, 999);

            // The chat object. Created from code here, so SyncVerseChat gives its view the fallback scene id (65000).
            // In your own scenes prefer GameObject > SyncVerse > Chat, which assigns a scene id in the editor.
            var chatGo = new GameObject ("SyncVerse Chat");
            var chat = chatGo.AddComponent<SyncVerseChat> ();
            chat.AutoJoinChannels = "general";
            if (Ui == UiKind.UGUI) {
                chatGo.AddComponent<ChatPanelUGUI> ().Channel = "";
            } else {
                chatGo.AddComponent<UIDocument> ();
                chatGo.AddComponent<ChatPanelToolkit> ();
            }

            master = new SyncVerseMaster ();
            master.OnConnectFailed += reason => Debug.LogError ("Chat demo: connect failed: " + reason);
            // Join the room if it exists, else create it. (Two players starting at once may both try to create; the
            // loser gets DuplicatedNameError and looks it up again.)
            master.OnConnected += FindOrCreate;
            if (!string.IsNullOrEmpty (AppId)) master.ConnectCloud (AppId);
            else if (!string.IsNullOrEmpty (ServerUrl)) master.Connect (ServerUrl);
            else master.Connect ();
        }

        // Another player can create the room between our lookup and our create; look again, but not forever.
        int createAttempts;

        void FindOrCreate () {
            master.GetRoomByName (RoomName, found => {
                if (found.Success && found.Room != null) { Enter (found.Room); return; }
                master.CreateRoom (RoomName, new RoomOptions { MaxPlayers = 16 }, created => {
                    if (created.Success) Enter (created.Room);
                    else if (created.Status == CreateRoomResponseStatus.DuplicatedNameError && ++createAttempts < 3) FindOrCreate ();
                    else Debug.LogError ("Chat demo: could not create the room: " + created.Status);
                });
            });
        }

        void Enter (RoomInfo info) {
            if (info == null) { Debug.LogError ("Chat demo: could not create or find the room"); return; }
            room = master.ConnectToRoom (info);
            room.OnConnected += () => room.Join (NickName);
            room.OnJoined += () => {
                var chat = SyncVerseChat.Instance;
                if (room.IsMasterClient && chat != null && chat.RoomChannels ().Count == 0) chat.SetRoomChannels ("general", "team-red", "team-blue");
                chat?.AddSystem ($"You are {NickName}. Try /help, /w <name> hi, /join team-red, /c team-red hello");
            };
        }

        void OnDestroy () {
            room?.Leave ();
        }
    }
}
