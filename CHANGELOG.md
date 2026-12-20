# Changelog

## 0.1.1: editor panels

Editor panels; chat API and RPCs unchanged. **Requires `com.syncverse.unity` 0.5.1** (its editor kit), so release and
install the SDK 0.5.1 first.

- **Chat Setup** (Window > SyncVerse > Chat Setup): the SyncVerse setup wizard with the Chat Demo sample; opens by
  itself once per project while the Chat Demo scene is missing. The scene it makes uses the wizard's server.
- **Chat Diagnostics** (Window > SyncVerse > Chat Diagnostics): room and channels, the last 8 messages, typing players,
  the send rate limit (lines left, time to the next line, refused sends, lines dropped from flooding players) and a
  test line box. Empty and error states say what to do.
- Read-only internal hooks for the panel: `SyncVerseChat.SendLimiter`, refusal and drop counters, `RateLimiter.Peek`.
- EditMode tests for the diagnostics view-model, the rate-limit view and the empty/error state selection.
- Docs link to https://syncverse.online (was syncverse.aqaddoura.com, which now 301s there). The package itself has no
  baked URL: the server comes from the SyncVerse Unity SDK's settings.

## 0.1.0 (unreleased draft)

Compiles against com.syncverse.unity 0.2.0 on Unity 6000.3.30f1 and 2021.3.41f1 and passes its 93 EditMode tests
outside the editor (re-checked 2026-12-05). Not yet run in the editor; see docs/MOHAMMED-CHECKLIST.md.

- `ChatPanelToolkit`: when the UIDocument has no theme (the PanelSettings it creates itself), the panel now sets
  Unity's built-in font, so text renders in player builds.

- `SyncVerseChat`: room lines, channels (room/player props), whispers, typing indicators, local and master mutes, rate
  limits on send and receive, history for late joiners (master-published pages, 8 buffered-log entries at most).
- `IChatFilter` moderation hook and `ProfanityFilter` (English, Arabic, leetspeak, Arabizi, look-alikes), ported from
  the SyncVerse live-island name filter.
- Drop-in panels: `ChatPanelUGUI` and `ChatPanelToolkit`, with `/w`, `/c`, `/join`, `/leave`, `/mute`, `/help`.
- Editor menu GameObject > SyncVerse > Chat (uGUI / UI Toolkit).
- Sample: Chat Demo.
- EditMode tests for the codec, history, filter, rate limiter, typing, channels and formatting (93).
- `Tools~/compile-check.sh`: licence-free compile check and test run in the GameCI image.
