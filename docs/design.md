# SyncVerse Chat: design notes

Goal: room text chat that drops into any SyncVerse game and needs nothing from the server beyond what protocol 2
already does. This file explains the choices, the bytes, the limits, and what a server feature would add later.

## Constraints from the protocol

All from `CONTRACT.md` (protocol 2):

- Any player may call an RPC on any known view, scene views included. The server checks that the header `ownerId` is
  the sender, so `SyncVerseMessageInfo.Sender` is trustworthy. Chat takes the sender's id and name from there, never
  from the payload.
- `ReliableRPC` with target `Player` reaches one player only: real whispers.
- `BufferedRPC` / `LastBufferedRPC` go into one per-room log that is replayed to every new connection, capped at
  `BUFFER_LOG_LIMIT` (1000 entries) shared with every spawn and every other buffered RPC in the game.
- A player's buffered RPCs leave the log when that player leaves.
- `LastBufferedRPC` replaces the entry with the same (view, method) in place.
- Frames above `MAX_PAYLOAD` (64 KiB) kill the socket. Hosted nodes also drop frames above `MAX_FRAMES_PER_SEC` (120
  per socket).

## The view

Chat needs one view every client agrees on. A scene view fits: id `(0 << 16) | sceneId`, always "owned" by the
master client, never instantiated or destroyed, accepted by the server without registration.

- In the editor, GameObject > SyncVerse > Chat adds a `SyncVerseView`, and its `OnValidate` gives it a scene id.
- From code, there is no editor to assign the id. `SyncVerseChat` writes `FallbackSceneViewId` (65000) into the view's
  private `sceneViewId` field with reflection and toggles the component so `OnEnable` registers it. It works, but it
  depends on a private field name. Proposed SDK change (additive, client-only): a public
  `SyncVerseView.SetSceneViewId (ushort)` usable before the view is attached. Then the reflection goes.

An instantiated view would not work: it belongs to its creator and is destroyed, with its buffered RPCs, when the
creator leaves.

## Lines

`SvChatMsg(byte[] payload)`, `ReliableRPC`, target Others (or one Player for a whisper). The sender adds its own line
locally right away. Payload, little-endian, strings are u16 byte length + UTF-8:

```
u8  version (1)
u8  kind        0 Room, 1 Channel, 2 Whisper (3 System is local only)
u32 seq         per-sender counter; (senderId, seq) is unique in a room
u32 sentAtMs    sender's SyncVerseRoom.ServerTimeMs estimate, 0 if unknown
str channel     only meaningful for kind 1
str text        capped at 1000 chars by the codec, MaxLength (300) by default
```

One `byte[]` argument instead of several RPC arguments: the format is versioned (a newer kind or version decodes to
null and is ignored), and the codec is testable without a room. Overhead per line is about 8 (view header) + 3
(targets, method length) + 9 ("SvChatMsg") + 4 (arg count, tag, length) + 11 bytes.

## Channels

Room prop `svchat.channels` (comma list, master only) says which channels exist; empty means any valid name
(`[a-z0-9_-]{1,24}`). Player prop `svchat.ch` is the player's membership. A channel line goes to the whole room, and
receivers drop it unless they are members (or `ReceiveAllChannels` is on).

Why not per-member delivery (one `Player`-targeted RPC per member)? It would hide channel lines from non-members, but
cost N frames per line, and the membership list in props is visible to everyone anyway. For v0.1 channels are an
organising tool and whispers are the privacy tool. If private channels matter, the server proposal below fixes it in
one frame.

Why props and not a "join channel" RPC? Props are already synced to late joiners and cleaned up when a player leaves.
An RPC would need its own buffering.

## History for late joiners

The obvious approach, buffering every line, fails twice: the log fills up (1000 entries shared with the game), and
lines vanish when their sender leaves.

Instead, the master client is the historian:

- It keeps a ring of the last `HistoryPages × HistoryPageSize` room and channel lines (default 8 × 8 = 64).
- Line `i` lives in page slot `(i / PageSize) % Pages`. Each slot is one `LastBufferedRPC` with its own method name,
  `SvChatH0` … `SvChatH7`. `LastBufferedRPC` replaces per (view, method), so chat never holds more than 8 log entries.
- Dirty pages are re-sent at most once per `HistoryFlushInterval` (1 s). A page is about 8 × (40 + text) bytes, so
  roughly 0.5–2 KB per flush while people talk, relayed to every client (the server has no "buffer without relaying").
- Page payload: `u8 version, u32 firstIndex, u8 count, count × (u16 senderId, str senderName, u8 kind, u32 seq,
  u32 sentAtMs, str channel, str text)`. Names travel because the sender may be gone by the time someone reads the
  page. Pages over 24 KiB drop their oldest lines.
- A joiner receives the pages on open, before it has an id, and ignores them once joined. Because `LastBufferedRPC`
  keeps the original log position, pages arrive out of order after the ring wraps. `ChatHistoryReplay` keys lines by
  `firstIndex + i` and sorts.
- When the master leaves, the server removes their pages. The new master gets `MasterClientChanged`, rebuilds the ring
  from its own archive (every room and channel line it has seen, including channels it is not in) and republishes.
  Lines the new master never saw are lost. A player who connects between the leave and the republish gets no history.
- Whispers are never paged.

A modified master could publish fake history. The page carries sender ids and names that the joiner cannot verify.
Incoming filters still run on history lines. The server proposal fixes this too.

## Typing

`SvChatTyping(bool typing, string channel)`, target Others. `TypingSender` sends "typing" on the first keystroke and
then at most every `TypingRepeatInterval` (2 s) while the input has text, and "stopped" once when it empties or the
line is sent. Receivers expire an entry after `TypingTimeout` (4 s) without a repeat, so a crashed client stops
typing. Worst case one small frame per 2 s per typist.

## Moderation

`IChatFilter.Filter (text, context)` returns Allow, Mask (with new text) or Block (with a reason for the sender).
Filters run in order on outgoing lines before sending and on incoming lines before display, so a client that skips
its own filters is still masked for everyone else. A filter that throws is logged and treated as Allow.

`ProfanityFilter` is a port of the live-island name filter (`syncverse-cloud/packages/web/src/site/live/moderation.ts`),
adapted from names to sentences:

| Step | Name filter (TS) | Chat filter (C#) |
|---|---|---|
| Folding | NFKC, lower case, accents, tashkeel, tatweel, alef/ta marbuta/ya variants, zero-width, Cyrillic/Greek look-alikes | same, plus ƒ ı ł ø đ; falls back to full-width folding if the runtime lacks normalisation data |
| Maps | leetspeak; Arabizi (3 7 5 2 8 9) | same |
| "Anywhere" list | substring of the whole name with spaces removed | substring of each word; across words only when 2–3 neighbouring words spell an entry exactly ("kill your self", "كس امك") |
| "Word" list | whole word or whole name | whole word; plural "s"; stretched spelling only counts when letters really repeat, so "as" is not "ass" |
| Spaced letters | runs of single letters joined | same ("f u c k" masks all four) |
| Punctuation | all non-letters are separators or leet | sentence punctuation around a word is trimmed first ("ass!" is not "assi") |
| Result | reject the name / show "Visitor" | mask the offending words with `*`, or block the line |
| Extras | none | allow list (Scunthorpe, therapist, shiitake, cocktail…), per-instance `AddWords` / `AddAnywhere` / `AddArabizi`, mild insults optional |

Nicknames go through `IsBlockedName`, which keeps the stricter whole-name check, and show as "Player N" when caught.

The master client can mute a player for everyone: room prop `svchat.muted` holds their ids. The muted client refuses
to send, and every other client drops their lines and typing. A modified client can ignore its own mute but not
anyone else's. Local mutes (`/mute`) stay on one client.

## Rate limits

Token buckets with an injected clock (`RateLimiter`): send allows a burst of 5 and then 1 line/s; receive allows 8 and
then 2/s per sender, so a client that ignores the send limit is dropped on everyone else's screen after its burst.
The server's `MAX_FRAMES_PER_SEC` (120/s per socket on hosted nodes) is the hard backstop.

## What is not covered

- Persistence across rooms or sessions, search, reporting, server-side moderation. See below.
- Right-to-left shaping in the drop-in panels (Unity limitation for legacy Text and UI Toolkit).
- Read receipts, reactions, rich messages.

## Server proposal: chat channel in the room server (not implemented)

Client-only chat is good enough for most games. A server feature would fix the five things it can't:

1. History survives the master leaving and can't be forged.
2. History doesn't spend the game's buffered-log budget or rebroadcast pages.
3. Private channels: deliver channel lines only to members.
4. Moderation the client can't bypass (server-side filter, mutes, kicks for spam).
5. Persistence beyond the room's life (cloud).

Sketch, additive to protocol 2 (new types only, so `PROTOCOL_VERSION` stays 2 and old clients are unaffected):

| Name | Id | Dir | Body |
|---|---|---|---|
| ChatSend | 0x40 | C→S | `u8 kind, u16 targetId, string channel, string text` |
| ChatEvent | 0x41 | S→C | `u8 kind, u32 serverSeq, u32 serverTimeMs, u16 targetId, string senderName, string channel, string text` (header `ownerId` = sender) |
| ChatHistory | 0x42 | S→C (on open, after the buffered log) | `u16 count, count × ChatEvent body` |
| ChatChannels | 0x43 | C→S | `StringDictionary` delta of memberships (server keeps per-player sets) |

Server side, per room: a ring of the last N lines (env `CHAT_HISTORY`, default 100), ordered by `serverSeq`; channel
membership sets; an optional filter hook (the same word lists ported back to TypeScript, they started there); a
per-player token bucket returning `ErrorEvent(RateLimited)`; master/operator mute via the existing kick machinery.
Memory: 100 lines × ~200 B = 20 KB per room.

Cloud: an optional per-project setting to persist room history to the database (or object storage) with a retention
period, exposed in the dashboard and through the server SDK for moderation tooling (export, delete by player for
privacy requests). That makes chat a paid-plan feature with storage cost, so it belongs in the pricing discussion.

The client package would detect the server feature (a `features` field in the master Welcome, or a capability bit in
`JoinAsPlayerResponse`) and switch transport, keeping the same `SyncVerseChat` API.
