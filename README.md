# SyncVerse Chat

Text chat for [SyncVerse](https://github.com/simple-yet-efficient/syncverse-unity) rooms in Unity. Players get room
chat, channels, whispers, the recent history when they join late, and "Sara is typing…". A profanity filter covers
English and Arabic (including leetspeak and Arabizi), and rate limits apply on both ends. Pick one of the two drop-in
panels (uGUI or UI Toolkit) or build your own UI on the events.

It is client-only. Everything travels as ordinary SyncVerse RPCs on one shared view, so it works with SyncVerse Cloud
and with any self-hosted server, today, without server changes.

Version 0.1.0 is a draft: it compiles on Unity 2021.3 and 6000.3 and its 93 logic tests pass, but nobody has chatted
with it in the editor yet. See the status table.

## Install

Unity 2021.3 or newer. Add both packages to `Packages/manifest.json` (UPM cannot resolve git dependencies of git
packages, so the SDK line is needed even though this package declares it):

```json
"com.syncverse.unity": "https://github.com/simple-yet-efficient/syncverse-unity.git#v0.3.0",
"com.syncverse.chat": "https://github.com/simple-yet-efficient/syncverse-chat.git"
```

## Use

1. GameObject > SyncVerse > Chat (uGUI) or Chat (UI Toolkit). This adds a GameObject with a scene `SyncVerseView`,
   `SyncVerseChat` and a panel. One per scene.
2. Connect and join a room as usual with `SyncVerseMaster` / `SyncVerseRoom`. The chat binds to
   `SyncVerseRoom.Current` by itself.
3. Click the input field, type, press Enter. `/help` lists the commands: `/w name text`, `/c channel text`, `/join channel`,
   `/leave channel`, `/mute name`, `/unmute name`.

From code:

```csharp
var chat = SyncVerseChat.Instance;
chat.Send ("gg");                               // whole room
chat.Send ("push mid", "team-red");             // a channel
chat.Whisper (player, "meet at the bridge");    // server delivers to that player only
chat.OnLine += line => Debug.Log (line);        // every new line (also your own)
chat.OnTypingChanged += (player, typing) => nameplates[player.Id].ShowTyping (typing);
chat.NotifyInput (inputField.text);             // from your own input field: drives the typing indicator

// Master client
chat.SetRoomChannels ("general", "team-red", "team-blue");
chat.MuteForEveryone (troll, true);

// Moderation hook
chat.Filters.Add (new MyServerSideReportFilter ());
chat.Profanity.AddWords ("noob");
chat.Profanity.AddAllowed ("Cockburn");
```

A chat created from code (no editor-assigned view) still works: `SyncVerseChat` adds a view and gives it the scene view
id `FallbackSceneViewId` (65000). Keep that id free in your scenes.

### Editor panels

- **Window > SyncVerse > Chat Setup**: the SyncVerse setup wizard (server, connection test) with the Chat Demo scene.
- **Window > SyncVerse > Chat Diagnostics**: room and channels, the last messages, typing players and the send rate
  limit (lines left, refused sends), live in Play Mode, plus a box to send a test line.

## How it works

| Feature | Mechanism |
|---|---|
| Room and channel lines | RPC `SvChatMsg(byte[])`, target Others; the sender shows its own line at once |
| Whispers | the same RPC targeted at one player; the server routes it to that player only |
| Channels | room prop `svchat.channels` (master defines), player prop `svchat.ch` (membership); lines go to the room and are filtered on receipt |
| History for late joiners | the master client keeps the last 64 lines (8 pages × 8) as 8 `LastBufferedRPC` entries; a joiner gets them on open and sorts them |
| Typing | RPC `SvChatTyping(bool, string)`, at most one every 2 s while typing; expires after 4 s of silence |
| Moderation | `IChatFilter` chain on every outgoing and incoming line; `ProfanityFilter` by default; master mute in room prop `svchat.muted` |
| Rate limits | token bucket on send (5 lines, then 1/s) and per sender on receive (8, then 2/s) |

The design notes, the byte layout and a proposal for server-side persistent history are in
[docs/design.md](docs/design.md).

Things to know:

- Channels organise chat, they don't hide it. Every client receives channel lines. Use whispers for anything private.
- History needs a master client. When the master leaves, the server drops their pages from the log, and the new
  master republishes from its own copy. A player who connects in that gap gets no history.
- Filters run on every client, so a modified client that skips its own filter is still masked on everyone else's
  screen. The filter is a word list; it will miss things. Pair it with reporting and the master mute.
- The uGUI panel uses legacy `Text` so it works without TextMesh Pro on 2021.3 and Unity 6. Neither legacy Text nor
  UI Toolkit shapes Arabic right-to-left. For Arabic display, render `Lines` in your own RTL-capable UI.

## Status

| | |
|---|---|
| Implemented | yes: room/channel/whisper lines, history, typing, filters, mutes, rate limits, uGUI and UI Toolkit panels, editor menu, sample |
| Compiles | yes: Unity 6000.3.30f1 and 2021.3.41f1, WebGL / Standalone players and the editor (licence-free check, below) |
| Tested (local server) | logic only: 93 EditMode tests outside the editor. No chat line has gone through a server yet |
| Tested (hosted) | no |
| Needs PC | yes: two players in the editor + a build, WebGL in two tabs. See [docs/MOHAMMED-CHECKLIST.md](docs/MOHAMMED-CHECKLIST.md) |

Per part:

| Part | Implemented | Compiles (2021.3 + 6000.3, WebGL/Standalone/Editor) | Tested | Needs the editor |
|---|---|---|---|---|
| `ChatCodec` (messages, history pages) | yes | yes | 9 tests, incl. pinned bytes | no |
| `ChatHistoryRing` / `ChatHistoryReplay` | yes | yes | 8 tests (wrap, dedupe, size caps) | no |
| `ProfanityFilter` + `TextFold` (EN, AR, leet, Arabizi) | yes | yes | 60 test cases | no |
| `RateLimiter`, `TypingTracker`/`TypingSender`, `ChatChannels`, `ChatFormat` | yes | yes | 16 tests | no |
| `SyncVerseChat` (network glue, RPCs, mutes, channels) | yes | yes | no | yes: two clients in a room |
| Runtime scene view id (reflection fallback) | yes | yes | no | yes |
| `ChatPanelUGUI` | yes | yes | no | yes: layout, Enter key, scrolling |
| `ChatPanelToolkit` | yes | yes | no | yes: layout, theme-less PanelSettings |
| Editor menu (GameObject > SyncVerse > Chat) | yes | yes | no | yes |
| Sample `ChatDemo` | yes | yes | no | yes |
| WebGL build | n/a | yes (UNITY_WEBGL defines) | no | yes |

"Tested" means the EditMode tests in `Tests/Editor`, run headless by `Tools~/compile-check.sh` (below). Run them in
the Test Runner too. Last run 2026-12-05: 93 passed on the 6000.3 image; the 2021.3 image compiles only (no NUnit).

## Develop

Licence-free compile check and test run, using the GameCI editor image (no Unity licence, no project):

```bash
docker run --rm -v "$PWD:/pkg" -v "/path/to/syncverse-unity:/sdk:ro" -w /pkg \
    unityci/editor:ubuntu-6000.3.30f1-webgl-4 bash "Tools~/compile-check.sh"
```

It builds the SDK, uGUI and every assembly of this package for WebGL, Standalone and the editor, then runs
`Tests/Editor` with a small NUnit-attribute runner (`Tools~/TestRunner`). The 2021.3 image has no NUnit; mount one and
pass `-e NUNIT=/path/nunit.framework.dll`. It can't catch Unity-only problems (serialization, lifecycle, layout).

Every file and folder needs a committed `.meta`: run `python3 "Tools~/gen-meta.py"` after adding files.

Conventions follow syncverse-unity: namespace `SyncVerse.Chat`, a space before call parentheses, K&R braces, 4 spaces,
C# 9 without `record`/`init`. Keep the logic in `Runtime/Core` and `Runtime/Moderation` free of engine calls so the
tests run outside Unity.

## Docs and help

- [Text chat](https://syncverse.online/docs/chat)
- [Voice: Simple vs Pro](https://syncverse.online/docs/voice)
- [Unity SDK guide](https://syncverse.online/docs/sdk-unity)
- [Choose your SDK](https://syncverse.online/docs/choose-sdk): every engine SDK side by side, with its status
- [Troubleshooting and FAQ](https://syncverse.online/docs/troubleshooting): connection refusals, tickets, CORS and allowed origins, WebGL frames, microphone permissions, iOS and Android
- [Report a bug](https://syncverse.online/docs/report-a-bug): where issues go and what to include
- Product page: [ChatVerse](https://sendverse.online)

## Licence

MIT. See [LICENSE.md](LICENSE.md).
