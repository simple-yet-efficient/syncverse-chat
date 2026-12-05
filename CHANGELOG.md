# Changelog

## 0.1.0 (draft)

- `SyncVerseChat`: room lines, channels (room/player props), whispers, typing indicators, local and master mutes, rate
  limits on send and receive, history for late joiners (master-published pages, 8 buffered-log entries at most).
- `IChatFilter` moderation hook and `ProfanityFilter` (English, Arabic, leetspeak, Arabizi, look-alikes), ported from
  the SyncVerse live-island name filter.
- Drop-in panels: `ChatPanelUGUI` and `ChatPanelToolkit`, with `/w`, `/c`, `/join`, `/leave`, `/mute`, `/help`.
- Editor menu GameObject > SyncVerse > Chat (uGUI / UI Toolkit).
- Sample: Chat Demo.
- EditMode tests for the codec, history, filter, rate limiter, typing, channels and formatting (93).
- `Tools~/compile-check.sh`: licence-free compile check and test run in the GameCI image.
