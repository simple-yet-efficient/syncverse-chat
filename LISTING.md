# Store listings (draft)

Drafts for the Unity Asset Store and OpenUPM. Not submitted. Screenshots, the store account and the final price are
Mohammed's call. Do not submit before the editor checks in docs/MOHAMMED-CHECKLIST.md pass: as of 2026-12-05 the
package compiles and its logic tests pass, but it has not run in the editor.

## Unity Asset Store

Title: SyncVerse Chat: multiplayer text chat with moderation

Category: Tools / Network (secondary: GUI)

Price: free (drives SyncVerse Cloud sign-ups). The filter and panels are the value; keep them free and open source.

Short description (store card, 160 chars max):
Room chat, channels, whispers and history for SyncVerse multiplayer. English + Arabic profanity filter. uGUI and UI Toolkit panels.

Long description:

Add text chat to a SyncVerse multiplayer game with one menu click. Drop the chat into your scene, join a room, and
players can talk.

What you get:
- Room chat, channels players join and leave, and whispers that only the recipient receives.
- The last 64 lines for players who join late, kept in 8 entries of the room's buffered log.
- "Sara is typing…" indicators that cost one small message every two seconds.
- A profanity filter for English and Arabic that sees through leetspeak ("a55"), Arabizi ("7mar"), look-alike letters,
  stretched letters and spaced-out words, with an allow list for words like "Scunthorpe". Mask or block, your choice.
- A filter interface for your own moderation, plus mute for everyone (room host) and local mute.
- Rate limits on sending and on receiving, so one spammer can't flood the room.
- Two ready panels: uGUI (no TextMesh Pro needed) and UI Toolkit. Or build your own on the events.
- Works on every platform SyncVerse runs on, WebGL included. No server changes: it works on SyncVerse Cloud and on
  your own open-source SyncVerse server.

Requirements: Unity 2021.3 or newer, SyncVerse SDK (com.syncverse.unity) 0.2.0 or newer.

Keywords: chat, text chat, multiplayer chat, in-game chat, profanity filter, moderation, Arabic, whisper, lobby chat,
WebGL, SyncVerse

Screenshots to make (1920×1080):
1. Two game windows side by side, the same conversation in both, the typing line visible.
2. Close-up: masked profanity ("you are an *******") next to the original keystrokes in a caption.
3. Whisper and channel lines in their colours, `/help` output.
4. UI Toolkit panel in a different game style.
5. Inspector of `SyncVerseChat` (limits, history, moderation settings).

## OpenUPM

- Package: `com.syncverse.chat`
- Repo: https://github.com/simple-yet-efficient/syncverse-chat (must be public, with semver tags `v0.1.0`…)
- Dependency: `com.syncverse.unity` must be on OpenUPM first, or installs fail to resolve it.
- `openupm add com.syncverse.chat`
- Topics for the repo: `unity`, `upm`, `multiplayer`, `chat`, `profanity-filter`, `syncverse`.

Submission YAML (openupm/openupm `data/packages/com.syncverse.chat.yml`):

```yaml
name: com.syncverse.chat
repoUrl: 'https://github.com/simple-yet-efficient/syncverse-chat'
displayName: SyncVerse Chat
description: >-
  Text chat for SyncVerse multiplayer rooms: channels, whispers, late-joiner
  history, typing indicators, English/Arabic profanity filter, uGUI and UI
  Toolkit panels.
licenseSpdxId: MIT
licenseName: MIT License
topics:
  - networking
  - ui
hunter: simple-yet-efficient
gitTagPrefix: v
createdAt: 0
```
