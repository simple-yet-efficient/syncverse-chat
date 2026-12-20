using SyncVerse.Chat.UI;
using SyncVerse.Editor;
using UnityEditor;
using UnityEngine;

namespace SyncVerse.Chat.Editor {
    /// <summary>
    /// Registers the Chat page of the shared SyncVerse setup wizard (same steps as the SDK, with the Chat Demo sample and
    /// the Chat Diagnostics window) and the Window > SyncVerse > Chat Setup menu.
    /// </summary>
    [InitializeOnLoad]
    static class ChatPanels {
        internal const string ProfileId = "chat";
        internal const string BootstrapType = "SyncVerse.Chat.Samples.ChatDemoBootstrap";

        internal static readonly SampleScenes.Spec Sample = new SampleScenes.Spec {
            PackageName = "com.syncverse.chat",
            SampleName = "Chat Demo",
            BootstrapType = BootstrapType,
            SceneName = "SyncVerse Chat Demo",
            // Use the server the wizard set up (Resources/SyncVerseSettings) instead of the sample's ws://localhost default.
            Configure = go => {
                var bootstrap = go.GetComponent (SampleScenes.FindBootstrap (Sample));
                if (bootstrap == null) return;
                var so = new SerializedObject (bootstrap);
                var url = so.FindProperty ("ServerUrl");
                if (url != null) {
                    url.stringValue = string.Empty;
                    so.ApplyModifiedPropertiesWithoutUndo ();
                }
            },
        };

        internal static readonly WizardProfile Profile = new WizardProfile {
            Id = ProfileId,
            WindowTitle = "Chat Setup",
            Heading = "Chat Setup",
            Subtitle = "Chat rides the room connection: set up the server, then type",
            Sample = Sample,
            SampleName = "Chat Demo",
            SampleBlurb = "room chat with channels, whispers and history for late joiners.",
            DoneText = "Open the Chat Demo scene and press Play, then join from a second editor or a build. Window > SyncVerse > Chat Diagnostics shows the channels, the last messages and the rate limit.",
            DiagnosticsLabel = "Open Chat Diagnostics",
            DiagnosticsTooltip = "Channel, last messages and rate-limit state live in Play Mode.",
            OpenDiagnostics = ChatDiagnosticsWindow.Open,
            DocsUrl = "https://github.com/simple-yet-efficient/syncverse-chat#readme",
            VersionOf = typeof (ChatPanels),
            Priority = 10,
            WantsFirstRun = () => SampleScenes.FindScene (Sample) == null,
        };

        static ChatPanels () {
            WizardProfile.Register (Profile);
        }

        [MenuItem ("Window/SyncVerse/Chat Setup", false, 2020)]
        internal static void OpenSetup () => SetupWizardWindow.Open (ProfileId);

        /// <summary>Adds a ready chat (scene view + SyncVerseChat + uGUI panel) to the open scene, or selects the one there.</summary>
        internal static void AddChatToScene () {
#if UNITY_2023_1_OR_NEWER
            var existing = Object.FindFirstObjectByType<SyncVerseChat> (FindObjectsInactive.Include);
#else
            var existing = Object.FindObjectOfType<SyncVerseChat> (true);
#endif
            if (existing != null) {
                Selection.activeObject = existing.gameObject;
                EditorGUIUtility.PingObject (existing.gameObject);
                return;
            }
            var go = new GameObject ("SyncVerse Chat");
            // The view first: its OnValidate gives it a scene view id unique in this scene.
            var view = go.AddComponent<SyncVerseView> ();
            view.Sync = SyncVerseView.Synchronization.Off;
            go.AddComponent<SyncVerseChat> ();
            go.AddComponent<ChatPanelUGUI> ();
            Undo.RegisterCreatedObjectUndo (go, "Add SyncVerse Chat");
            Selection.activeObject = go;
        }
    }
}
