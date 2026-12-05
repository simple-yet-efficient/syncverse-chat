using SyncVerse.Chat.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SyncVerse.Chat.Editor {
    /// <summary>GameObject &gt; SyncVerse &gt; Chat: adds a ready chat (scene SyncVerseView + SyncVerseChat + a panel) to the open scene.</summary>
    static class ChatMenu {
        [MenuItem ("GameObject/SyncVerse/Chat (uGUI)", false, 20)]
        static void CreateUGUI (MenuCommand command) {
            var go = Create (command);
            go.AddComponent<ChatPanelUGUI> ();
            Finish (go);
        }

        [MenuItem ("GameObject/SyncVerse/Chat (UI Toolkit)", false, 21)]
        static void CreateToolkit (MenuCommand command) {
            var go = Create (command);
            var doc = go.AddComponent<UIDocument> ();
            var guids = AssetDatabase.FindAssets ("t:PanelSettings");
            if (guids.Length > 0) doc.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings> (AssetDatabase.GUIDToAssetPath (guids[0]));
            go.AddComponent<ChatPanelToolkit> ();
            Finish (go);
        }

        static GameObject Create (MenuCommand command) {
            var go = new GameObject ("SyncVerse Chat");
            GameObjectUtility.SetParentAndAlign (go, command.context as GameObject);
            // The view first: its OnValidate gives it a scene view id unique in this scene.
            var view = go.AddComponent<SyncVerseView> ();
            view.Sync = SyncVerseView.Synchronization.Off;
            go.AddComponent<SyncVerseChat> ();
            return go;
        }

        static void Finish (GameObject go) {
            Undo.RegisterCreatedObjectUndo (go, "Create SyncVerse Chat");
            Selection.activeObject = go;
        }
    }
}
