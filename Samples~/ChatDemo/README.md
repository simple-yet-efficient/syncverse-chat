# Chat Demo

One script builds the whole demo, so the scene is empty apart from it.

## Scene

1. New empty scene. Keep the Main Camera; nothing else is needed.
2. Add an empty GameObject "Demo" with `ChatDemoBootstrap`.
3. Fill in either `AppId` (SyncVerse Cloud; free test plan at https://syncverse.aqaddoura.com/login?plan=free) or
   `ServerUrl` (a self-hosted server, default `ws://localhost:9000`). Pick `Ui`: uGUI or UI Toolkit.
4. Press Play in two editors (or the editor and a build).

## What happens

- The script creates "SyncVerse Chat" with `SyncVerseChat` and the chosen panel. Because it is created from code, the
  chat gives its view the fallback scene id 65000. In your own scenes use GameObject > SyncVerse > Chat instead.
- It connects, finds the room "chat-demo" or creates it, and joins with a random "GuestNNN" name.
- The first player (master client) defines the channels general, team-red and team-blue. Everyone auto-joins general.
- The chat panel sits bottom-left. Click the input field, type, press Enter to send.

## Things to try

| Try | Expect |
|---|---|
| Type "hello" in one window | it shows in both, with the typing line appearing in the other window while you type |
| `/w Guest123 psst` | only that player sees it (purple) |
| `/join team-red`, then `/c team-red hi` in one window | the other window shows it only after it also joins team-red |
| Type "you are an a55hole" | it arrives as "you are an *******" |
| Send 6 lines very fast | the 6th is refused with "Slow down" |
| Chat a bit, then start a third client | it shows the earlier lines (history) before new ones |
| Quit the first client (master), start a fourth | history still arrives (republished by the new master) |
