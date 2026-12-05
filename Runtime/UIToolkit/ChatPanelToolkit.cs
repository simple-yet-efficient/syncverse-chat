using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SyncVerse.Chat.UI {
    /// <summary>
    /// Drop-in chat window for UI Toolkit. Needs a <see cref="UIDocument"/> (added automatically); builds its elements
    /// in code with inline styles, so no UXML/USS assets are required. If the UIDocument has no PanelSettings, one is
    /// created at runtime; assign your own (with a theme) for proper TextField styling. Enter sends; "/help" lists the
    /// commands. Style it from your USS through the class names "svchat-panel", "svchat-list", "svchat-line",
    /// "svchat-typing", "svchat-input".
    /// </summary>
    [RequireComponent (typeof (UIDocument))]
    [AddComponentMenu ("SyncVerse/Chat Panel (UI Toolkit)")]
    public sealed class ChatPanelToolkit : MonoBehaviour {
        [Tooltip ("Chat to show. Empty: the SyncVerseChat on this GameObject, else SyncVerseChat.Instance.")]
        public SyncVerseChat Chat;
        [Range (10, 40)] public int FontSize = 15;
        public Vector2 Size = new Vector2 (440, 280);
        public Vector2 Margin = new Vector2 (16, 16);
        public Color Background = new Color (0f, 0f, 0f, 0.55f);
        [Tooltip ("Channel plain lines go to. Empty: the whole room.")]
        public string Channel = "";
        [Range (10, 500)] public int MaxRows = 100;

        UIDocument document;
        VisualElement panel;
        ScrollView list;
        Label typingLabel;
        TextField input;
        SyncVerseChat subscribed;
        readonly List<string> typingNames = new List<string> ();

        public TextField Input => input;

        void OnEnable () {
            document = GetComponent<UIDocument> ();
            if (document.panelSettings == null) {
                var settings = ScriptableObject.CreateInstance<PanelSettings> ();
                settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                settings.referenceResolution = new Vector2Int (1280, 720);
                document.panelSettings = settings;
            }
            Build (document.rootVisualElement);
            Resubscribe ();
            Redraw ();
        }

        void OnDisable () {
            Unsubscribe ();
            panel?.RemoveFromHierarchy ();
            panel = null;
        }

        void Update () {
            if (ResolveChat () != subscribed) { Resubscribe (); Redraw (); }
        }

        SyncVerseChat ResolveChat () {
            if (Chat == null) Chat = GetComponent<SyncVerseChat> ();
            return Chat != null ? Chat : SyncVerseChat.Instance;
        }

        void Resubscribe () {
            Unsubscribe ();
            subscribed = ResolveChat ();
            if (subscribed == null) return;
            subscribed.OnLine += AddRow;
            subscribed.OnLinesReset += Redraw;
            subscribed.OnTypingChanged += HandleTyping;
            subscribed.OnSendRejected += HandleRejected;
        }

        void Unsubscribe () {
            if (subscribed == null) return;
            subscribed.OnLine -= AddRow;
            subscribed.OnLinesReset -= Redraw;
            subscribed.OnTypingChanged -= HandleTyping;
            subscribed.OnSendRejected -= HandleRejected;
            subscribed = null;
        }

        void HandleTyping (Player player, bool isTyping) {
            RefreshTyping ();
        }

        void HandleRejected (ChatSendResult result, string reason) {
            if (!string.IsNullOrEmpty (reason)) subscribed?.AddSystem (reason);
        }

        void Redraw () {
            if (list == null) return;
            list.Clear ();
            if (subscribed != null) {
                var lines = subscribed.Lines;
                for (int i = Mathf.Max (0, lines.Count - MaxRows); i < lines.Count; i++) AddRow (lines[i]);
            }
            RefreshTyping ();
        }

        void RefreshTyping () {
            if (typingLabel == null) return;
            typingNames.Clear ();
            if (subscribed != null) foreach (var p in subscribed.TypingPlayers ()) typingNames.Add (subscribed.DisplayName (p));
            typingLabel.text = ChatFormat.Typing (typingNames);
        }

        void AddRow (ChatMessage m) {
            if (list == null) return;
            var label = new Label (ChatFormat.Line (m, NameOf));
            label.AddToClassList ("svchat-line");
            label.enableRichText = true;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.color = Color.white;
            label.style.fontSize = FontSize;
            label.style.marginBottom = 2;
            list.Add (label);
            while (list.contentContainer.childCount > MaxRows) list.contentContainer.RemoveAt (0);
            // Scroll after layout, when the new row has a height.
            list.schedule.Execute (() => list.verticalScroller.value = list.verticalScroller.highValue);
        }

        string NameOf (ushort id) {
            var room = subscribed?.Room;
            return room != null && room.Players.TryGetValue (id, out var p) ? subscribed.DisplayName (p) : "Player " + id;
        }

        void Submit () {
            var chat = ResolveChat ();
            var value = input.value;
            if (chat != null && !string.IsNullOrWhiteSpace (value)) {
                var result = ChatInput.Submit (chat, value, string.IsNullOrEmpty (Channel) ? null : Channel);
                if (result != ChatSendResult.RateLimited) input.value = string.Empty;
            }
            input.schedule.Execute (() => input.Focus ());
        }

        void Build (VisualElement root) {
            panel = new VisualElement { name = "svchat-panel" };
            panel.AddToClassList ("svchat-panel");
            panel.pickingMode = PickingMode.Position;
            var s = panel.style;
            s.position = Position.Absolute;
            s.left = Margin.x;
            s.bottom = Margin.y;
            s.width = Size.x;
            s.height = Size.y;
            s.backgroundColor = Background;
            s.paddingLeft = s.paddingRight = s.paddingTop = s.paddingBottom = 8;
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = 6;
            s.flexDirection = FlexDirection.Column;
            // Without a theme (e.g. the PanelSettings created in OnEnable) nothing provides a font, and text does not
            // render in a player. Give the panel Unity's built-in font; it is inherited by every child.
            if (document != null && document.panelSettings != null && document.panelSettings.themeStyleSheet == null) {
                var font = DefaultFont ();
                if (font != null) s.unityFontDefinition = FontDefinition.FromFont (font);
            }

            list = new ScrollView (ScrollViewMode.Vertical);
            list.AddToClassList ("svchat-list");
            list.style.flexGrow = 1;
            panel.Add (list);

            typingLabel = new Label ();
            typingLabel.AddToClassList ("svchat-typing");
            typingLabel.style.fontSize = Mathf.Max (10, FontSize - 3);
            typingLabel.style.color = new Color (1, 1, 1, 0.6f);
            typingLabel.style.unityFontStyleAndWeight = FontStyle.Italic;
            typingLabel.style.minHeight = FontSize + 2;
            panel.Add (typingLabel);

            input = new TextField ();
            input.AddToClassList ("svchat-input");
            var chat = ResolveChat ();
            input.maxLength = chat != null ? chat.MaxLength : 300;
            input.isDelayed = false;
            input.style.fontSize = FontSize;
            input.style.marginLeft = input.style.marginRight = 0;
            input.style.color = Color.white;
            input.style.backgroundColor = new Color (1, 1, 1, 0.12f);
            input.RegisterValueChangedCallback (e => ResolveChat ()?.NotifyInput (e.newValue, Channel));
            input.RegisterCallback<KeyDownEvent> (e => {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.character == '\n') {
                    // Both the KeyCode event and the character event arrive for Enter; act once.
                    if (e.keyCode != KeyCode.None) Submit ();
#if UNITY_2023_2_OR_NEWER
                    e.StopPropagation ();
#else
                    e.PreventDefault ();
                    e.StopPropagation ();
#endif
                }
            }, TrickleDown.TrickleDown);
            panel.Add (input);

            root.Add (panel);
        }

        static Font DefaultFont () {
#if UNITY_2022_2_OR_NEWER
            return Resources.GetBuiltinResource<Font> ("LegacyRuntime.ttf");
#else
            return Resources.GetBuiltinResource<Font> ("Arial.ttf");
#endif
        }
    }
}
