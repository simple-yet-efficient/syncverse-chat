# SyncVerse Chat: editor checklist

Everything that can be checked without a Unity licence is done: the package compiles for WebGL, Standalone and the
editor on Unity 6000.3.30f1 and 2021.3.41f1, and the 93 logic tests pass. Nobody has run it in the editor yet. This
list is what's left, in order. It should take one sitting (about 1.5 hours).

## 1. Install

- Unity Hub with **Unity 6000.3.30f1** (the version Hot Potato uses), modules: WebGL Build Support and Windows Build
  Support (IL2CPP). Optional second pass: **2021.3 LTS** (the oldest version the package claims).
- Git on PATH.
- A SyncVerse Cloud App ID: sign in at https://syncverse.aqaddoura.com/login?plan=free, create a project, copy its
  App ID. (Or run a local server: `git clone git@github.com:simple-yet-efficient/syncverse-server.git`,
  `npm install && npm run build && PORT=9000 npm start`.)

## 2. Project

The repos are private, so clone them next to each other and reference them by path (this also lets you fix things in
place):

```bash
mkdir syncverse-test && cd syncverse-test
git clone git@github.com:simple-yet-efficient/syncverse-unity.git && (cd syncverse-unity && git checkout v0.3.0)
git clone git@github.com:simple-yet-efficient/syncverse-chat.git
```

1. Unity Hub > New project > Universal 3D (or 3D Core), Unity 6000.3.30f1, name `ChatTest`, inside `syncverse-test`.
2. Close Unity. Edit `ChatTest/Packages/manifest.json`, add to `"dependencies"`:

   ```json
   "com.syncverse.unity": "file:../../syncverse-unity",
   "com.syncverse.chat": "file:../../syncverse-chat",
   "com.unity.test-framework": "1.4.5"
   ```

   (Keep the test-framework line if the template already has one.)
3. Open the project. **Expect:** no red errors in the Console. If there are, copy the full Console text (step 7).
4. Window > Package Manager > In Project > SyncVerse Chat > Samples > Chat Demo > Import.
5. Window > General > Test Runner > EditMode > Run All. **Expect:** 93 passed.

## 3. Two players in the editor

Unity 6 has Multiplayer Play Mode: Window > Package Manager > Unity Registry > **Multiplayer Play Mode** > Install,
then Window > Multiplayer > Multiplayer Play Mode, tick Player 2. (On 2021.3 use ParrelSync, or the editor plus a
Windows build from step 4.)

1. File > New Scene (Basic). Create an empty GameObject `Demo`, add `ChatDemoBootstrap`
   (Assets/Samples/SyncVerse Chat/0.1.0/Chat Demo).
2. Set `AppId` to your App ID (or leave it empty with `ServerUrl` = `ws://localhost:9000` for a local server).
   `Ui` = UGUI. Save the scene as `Assets/ChatDemo.unity`.
3. Press Play. Both the editor and Player 2 join `chat-demo`.

Check each line; note any that fail:

| # | Do | Expect |
|---|---|---|
| 1 | Type "hello" in window A, Enter | shows in both; B shows "GuestNNN is typing…" while A types |
| 2 | `/help` | the command list |
| 3 | `/w GuestNNN psst` (B's name) | only B sees it, in purple |
| 4 | `/join team-red` in A, then `/c team-red hi` | B does not see it; after `/join team-red` in B, new lines show |
| 5 | Type "you are an a55hole" | arrives as "you are an *******" |
| 6 | Paste 6 lines quickly | the 6th is refused with "Slow down" |
| 7 | Chat 5 lines, stop Play in B only, Play again | B shows the earlier lines first (history) |
| 8 | Stop A (the master), restart it | history still there; no errors |
| 9 | Stop, set `Ui` = UIToolkit, Play | same checks 1 and 3 with the UI Toolkit panel |
| 10 | New scene, GameObject > SyncVerse > Chat (uGUI), add the bootstrap too, Play | works; the chat view has a scene id (not 65000) |

## 4. Build

1. File > Build Profiles > Windows: Build to `Builds/Win`. Run it next to the editor in Play mode; repeat checks 1, 3
   and 7.
2. Build Profiles > Web (WebGL): Build And Run. Open the same URL in a second browser tab. **Expect:** checks 1 and 3
   work between the two tabs; typing in the input field does not move the game. Look at the browser console (F12)
   for errors.

## 5. Optional: 2021.3

Repeat steps 2.1 to 2.5 and check 1 of section 3 on 2021.3 LTS. Only Console errors matter here.

## 6. Store screenshots (1920×1080, PNG)

Use the Chat Demo with some real conversation. Mohammed owns the look; restyle the panel colours if wanted.

1. Two windows side by side (editor + build), the same conversation in both, the typing line visible.
2. Close-up of a masked line ("you are an *******").
3. Whisper (purple) and channel lines plus the `/help` output.
4. The UI Toolkit panel.
5. The `SyncVerseChat` inspector (limits, history, moderation).

Asset Store key images (Publisher Portal): icon 160×160, card 420×280, cover 1950×1300, social 1200×630.

## 7. Send back to Ahmed

- The table from section 3 with pass/fail per line, and the Unity version used.
- Any Console errors or warnings as text (right-click > Copy, or `%LOCALAPPDATA%\Unity\Editor\Editor.log`).
- Browser console errors from the WebGL tabs, if any.
- The screenshots from section 6 and a 20-second screen recording of two windows chatting.
- If you fixed something in `syncverse-chat`, push a branch (`git push -u origin fix/...`); we will review and merge.
- Decisions: Asset Store price (draft says free), whether to publish under the SyE publisher account, and when the
  repos can go public (OpenUPM needs a public repo and `com.syncverse.unity` on OpenUPM first).

No secrets are needed for this package. Do not send the Asset Store password; add Ahmed to the publisher organisation
instead if he should upload.
