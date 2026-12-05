using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SyncVerse.Chat.UI {
    /// <summary>
    /// Drop-in chat window for uGUI. Builds its own widgets at runtime (no prefab to keep in sync): a scrolling list, a
    /// typing line and an input field. Enter sends; "/help" lists the commands. Creates a screen-space Canvas and an
    /// EventSystem if the scene has none. Uses legacy uGUI Text so it works on 2021.3 and Unity 6 without TextMesh Pro
    /// (note: legacy Text does not shape Arabic; for right-to-left text use your own UI on top of SyncVerseChat).
    /// </summary>
    [AddComponentMenu ("SyncVerse/Chat Panel (uGUI)")]
    public sealed class ChatPanelUGUI : MonoBehaviour {
        [Tooltip ("Chat to show. Empty: the SyncVerseChat on this GameObject, else SyncVerseChat.Instance.")]
        public SyncVerseChat Chat;
        [Tooltip ("Canvas to build into. Empty: a screen-space overlay canvas is created.")]
        public Canvas Canvas;
        [Tooltip ("Empty: Unity's built-in font.")]
        public Font Font;
        [Range (10, 40)] public int FontSize = 16;
        public Vector2 Size = new Vector2 (440, 280);
        [Tooltip ("Distance from the bottom-left corner of the canvas.")]
        public Vector2 Margin = new Vector2 (16, 16);
        public Color Background = new Color (0f, 0f, 0f, 0.55f);
        [Tooltip ("Channel plain lines go to. Empty: the whole room.")]
        public string Channel = "";
        [Tooltip ("Rows kept in the list.")]
        [Range (10, 500)] public int MaxRows = 100;

        RectTransform content;
        ScrollRect scroll;
        InputField input;
        Text typingLabel;
        readonly Queue<GameObject> rows = new Queue<GameObject> ();
        readonly List<string> typingNames = new List<string> ();
        SyncVerseChat subscribed;
        bool built;
        bool scrollPending;

        public InputField Input => input;

        void Start () {
            Build ();
            Resubscribe ();
            Redraw ();
        }

        void OnDestroy () {
            Unsubscribe ();
        }

        void Update () {
            var chat = ResolveChat ();
            if (chat != subscribed) { Resubscribe (); Redraw (); }
            if (scrollPending && scroll != null) {
                Canvas.ForceUpdateCanvases ();
                scroll.verticalNormalizedPosition = 0f;
                scrollPending = false;
            }
        }

        SyncVerseChat ResolveChat () {
            if (Chat == null) Chat = GetComponent<SyncVerseChat> ();
            return Chat != null ? Chat : SyncVerseChat.Instance;
        }

        void Resubscribe () {
            Unsubscribe ();
            subscribed = ResolveChat ();
            if (subscribed == null) return;
            subscribed.OnLine += HandleLine;
            subscribed.OnLinesReset += Redraw;
            subscribed.OnTypingChanged += HandleTyping;
            subscribed.OnSendRejected += HandleRejected;
        }

        void Unsubscribe () {
            if (subscribed == null) return;
            subscribed.OnLine -= HandleLine;
            subscribed.OnLinesReset -= Redraw;
            subscribed.OnTypingChanged -= HandleTyping;
            subscribed.OnSendRejected -= HandleRejected;
            subscribed = null;
        }

        // ---- events ----------------------------------------------------------------

        void HandleLine (ChatMessage m) {
            AddRow (m);
        }

        void HandleTyping (Player player, bool isTyping) {
            RefreshTyping ();
        }

        void HandleRejected (ChatSendResult result, string reason) {
            if (!string.IsNullOrEmpty (reason)) subscribed?.AddSystem (reason);
        }

        void Redraw () {
            if (!built) return;
            while (rows.Count > 0) Destroy (rows.Dequeue ());
            if (subscribed != null) {
                var lines = subscribed.Lines;
                for (int i = Math.Max (0, lines.Count - MaxRows); i < lines.Count; i++) AddRow (lines[i]);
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
            if (!built) return;
            var text = NewText ("Line", content, FontSize, TextAnchor.UpperLeft);
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.text = ChatFormat.Line (m, NameOf);
            rows.Enqueue (text.gameObject);
            while (rows.Count > MaxRows) Destroy (rows.Dequeue ());
            scrollPending = true;
        }

        string NameOf (ushort id) {
            var room = subscribed?.Room;
            return room != null && room.Players.TryGetValue (id, out var p) ? subscribed.DisplayName (p) : "Player " + id;
        }

        void Submit (string value) {
            var chat = ResolveChat ();
            if (chat != null && !string.IsNullOrWhiteSpace (value)) {
                var result = ChatInput.Submit (chat, value, string.IsNullOrEmpty (Channel) ? null : Channel);
                if (result != ChatSendResult.RateLimited) input.text = string.Empty;
            }
            input.ActivateInputField ();
        }

        // ---- building --------------------------------------------------------------

        void Build () {
            if (built) return;
            if (Font == null) Font = DefaultFont ();
            EnsureEventSystem ();
            if (Canvas == null) {
                var canvasGo = new GameObject ("SyncVerse Chat Canvas", typeof (RectTransform), typeof (Canvas), typeof (CanvasScaler), typeof (GraphicRaycaster));
                canvasGo.transform.SetParent (transform, false);
                Canvas = canvasGo.GetComponent<Canvas> ();
                Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                Canvas.sortingOrder = 100;
                var scaler = canvasGo.GetComponent<CanvasScaler> ();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2 (1280, 720);
                scaler.matchWidthOrHeight = 0.5f;
            }

            var panel = NewRect ("Chat Panel", Canvas.transform);
            panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.zero;
            panel.anchoredPosition = Margin;
            panel.sizeDelta = Size;
            panel.gameObject.AddComponent<Image> ().color = Background;

            const float pad = 8f;
            float inputHeight = FontSize + 16f;
            float typingHeight = FontSize + 4f;

            // Scroll list.
            var scrollRect = NewRect ("Scroll", panel);
            Stretch (scrollRect, pad, pad + inputHeight + typingHeight + 4f, pad, pad);
            scroll = scrollRect.gameObject.AddComponent<ScrollRect> ();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 20f;
            var viewport = NewRect ("Viewport", scrollRect);
            Stretch (viewport, 0, 0, 0, 0);
            viewport.gameObject.AddComponent<RectMask2D> ();
            content = NewRect ("Content", viewport);
            content.anchorMin = new Vector2 (0, 0);
            content.anchorMax = new Vector2 (1, 0);
            content.pivot = new Vector2 (0, 0);
            content.sizeDelta = Vector2.zero;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup> ();
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.spacing = 2f;
            content.gameObject.AddComponent<ContentSizeFitter> ().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = viewport;
            scroll.content = content;

            // Typing line.
            typingLabel = NewText ("Typing", panel, Mathf.Max (10, FontSize - 3), TextAnchor.MiddleLeft);
            typingLabel.fontStyle = FontStyle.Italic;
            typingLabel.color = new Color (1, 1, 1, 0.6f);
            var typingRect = typingLabel.rectTransform;
            typingRect.anchorMin = new Vector2 (0, 0);
            typingRect.anchorMax = new Vector2 (1, 0);
            typingRect.pivot = new Vector2 (0, 0);
            typingRect.offsetMin = new Vector2 (pad, pad + inputHeight + 2f);
            typingRect.offsetMax = new Vector2 (-pad, pad + inputHeight + 2f + typingHeight);

            // Input.
            var inputRect = NewRect ("Input", panel);
            inputRect.anchorMin = new Vector2 (0, 0);
            inputRect.anchorMax = new Vector2 (1, 0);
            inputRect.pivot = new Vector2 (0, 0);
            inputRect.offsetMin = new Vector2 (pad, pad);
            inputRect.offsetMax = new Vector2 (-pad, pad + inputHeight);
            var inputBg = inputRect.gameObject.AddComponent<Image> ();
            inputBg.color = new Color (1, 1, 1, 0.12f);
            input = inputRect.gameObject.AddComponent<InputField> ();
            var inputText = NewText ("Text", inputRect, FontSize, TextAnchor.MiddleLeft);
            inputText.supportRichText = false;
            Stretch (inputText.rectTransform, 8, 2, 8, 2);
            var placeholder = NewText ("Placeholder", inputRect, FontSize, TextAnchor.MiddleLeft);
            placeholder.text = "Press Enter to chat  ·  /help";
            placeholder.fontStyle = FontStyle.Italic;
            placeholder.color = new Color (1, 1, 1, 0.4f);
            Stretch (placeholder.rectTransform, 8, 2, 8, 2);
            input.textComponent = inputText;
            input.placeholder = placeholder;
            input.targetGraphic = inputBg;
            input.lineType = InputField.LineType.SingleLine;
            var chat = ResolveChat ();
            input.characterLimit = chat != null ? chat.MaxLength : 300;
            input.onValueChanged.AddListener (v => ResolveChat ()?.NotifyInput (v, Channel));
            input.onSubmit.AddListener (Submit);

            built = true;
        }

        RectTransform NewRect (string name, Transform parent) {
            var go = new GameObject (name, typeof (RectTransform));
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform) go.transform;
            rect.SetParent (parent, false);
            return rect;
        }

        Text NewText (string name, Transform parent, int size, TextAnchor anchor) {
            var rect = NewRect (name, parent);
            var text = rect.gameObject.AddComponent<Text> ();
            text.font = Font;
            text.fontSize = size;
            text.alignment = anchor;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }

        static void Stretch (RectTransform rect, float left, float bottom, float right, float top) {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2 (left, bottom);
            rect.offsetMax = new Vector2 (-right, -top);
        }

        static Font DefaultFont () {
            // Unity 2022.2+ ships LegacyRuntime.ttf; older versions Arial.ttf. Asking for the wrong one logs an error, so try in order.
#if UNITY_2022_2_OR_NEWER
            return Resources.GetBuiltinResource<Font> ("LegacyRuntime.ttf");
#else
            return Resources.GetBuiltinResource<Font> ("Arial.ttf");
#endif
        }

        static void EnsureEventSystem () {
#if UNITY_2023_1_OR_NEWER
            if (EventSystem.current != null || FindFirstObjectByType<EventSystem> () != null) return;
#else
            if (EventSystem.current != null || FindObjectOfType<EventSystem> () != null) return;
#endif
            var go = new GameObject ("EventSystem", typeof (EventSystem));
            // Projects on the new Input System only need its UI module; the legacy StandaloneInputModule would throw there.
            var inputSystemModule = Type.GetType ("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            if (inputSystemModule != null) { go.AddComponent (inputSystemModule); return; }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
            go.AddComponent<StandaloneInputModule> ();
#else
            if (inputSystemModule != null) go.AddComponent (inputSystemModule);
#endif
        }
    }
}
