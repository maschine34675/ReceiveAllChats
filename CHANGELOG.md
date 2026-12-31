# Changelog

All notable changes to ReceiveAllChats are documented here.

## [3.0.0] - 2026-12-31

### Forge version notes

- This version is for SPT 5.0. It does not run on older SPT versions; on SPT 4.1 stay on 2.0.3.
- The mod works as before: "Receive All" collects the attachments from all chats instead of only the selected one.
- The setting names are unchanged. SPT 5.0 is a new install, so to keep your settings copy `BepInEx/config/com.maschine.ReceiveAllChats.cfg` from your SPT 4.1 folder.
- The server mod is still optional. If you use it, install the one from this zip on your SPT 5.0 server. The one from 2.0.3 is for SPT 4.1 only.
- Not tested on SPT 5.0 yet: co-op with Fika.

### Changed

- Ported to SPT 5.0 (EFT on IL2CPP). The SPT 4.1 build was removed.
- On SPT 5.0 the mod asks the server whether the server mod is installed before
  it uses its route. SPT 5.0 answers an unknown route with an HTTP error, and
  the game then shows an error window that only lets you quit.
- The F12 settings have readable names and a sensible order.
- Log messages no longer repeat the mod name.

## [2.0.3] - 2026-12-23

The "Receive All" button now appears right away when mail with items arrives
while the messenger is open. The optional server mod is unchanged apart from its
version number.

### Fixed

- Without UI Fixes, the "Receive All" button stayed hidden when mail with items
  arrived in the very chat that was open in the messenger. Switching to
  another chat did not bring it back either.
- Mail with items for a chat that was already in the list but not selected did
  not bring the "Receive All" button back while the messenger was open, with or
  without UI Fixes. It only appeared after clicking on a chat.

## [2.0.2] - 2026-12-23

SPT 4.1.7 changed how the server sends the chat list: in pages of 30, newest
first, instead of everything at once. The game never asks for the second page,
so with more than 30 chats the older ones were missing. Works on every SPT 4.1
version.

### Fixed

- The "Receive All" button stayed off when only a chat beyond the newest 30
  still held attachments. The mod now loads the complete chat list once when the
  messenger is opened, so the older chats are back in the messenger as well.
- Without the optional server mod, "Receive All" collected from the newest 60
  chats at most and left the rest out.
- Without the server mod, "Receive All" no longer jumps to another chat while it
  is collecting.

## [2.0.1] - 2026-08-21

### Fixed

- After a collect that found rewards in exactly one dialogue, that dialogue's
  attachment badge (and the lit "Receive All" button) stayed on until the
  dialogue was selected or the button pressed again when UI Fixes was not
  installed. The mod now recognises its own transfers and finalises the
  counters of every collected dialogue itself, including the single-dialogue
  case; transfers started elsewhere (e.g. the per-message "receive" button)
  are left to vanilla/UI Fixes as before.

### Changed

- Counter updates after the transfer window are now written strictly after
  UI Fixes' own update (extra yield after the operation-queue flush), so the
  two mods can no longer race on the same dialogue counters.
- Declares a soft dependency on UI Fixes (`com.tyfon.uifixes`).

## [2.0.0] - 2026-08-09

Port to SPT 4.1. The 2.x line requires SPT 4.1; 1.1.0 remains the final
release for SPT 4.0.

### Changed

- Client plugin and server mod rebuilt against SPT 4.1 (updated game
  assemblies and SPT server packages). Collecting behavior is unchanged.
- Install layout follows SPT 4.1: the server mod extracts to
  `SPT_Runtime/user/mods/ReceiveAllChats/` (SPT 4.1 renamed the server
  folder from `SPT` to `SPT_Runtime`).

## [1.1.0] - 2026-07-30

First release with an optional server component. Installing the client alone
keeps everything working; adding the server mod makes collecting instant.

### Added

- **Optional server mod** (`SPT/user/mods/ReceiveAllChats/maschine-ReceiveAllChats.Server.dll`):
  serves a single aggregated route that returns the reward mail of *all*
  dialogues in one response. With it installed, "Receive All" costs one
  request regardless of how many dialogues exist — instead of paging the
  dialogue list and querying every dialogue individually (which took roughly
  1.7 s at 43 dialogues, growing with every additional dialogue).
- Advanced config entry `UseServerAggregationRequest` (default on) to disable
  the aggregated request if ever needed.

### Fixed

- **Messenger selection loop:** with 30 or more dialogues, opening the
  messenger caused the dialogue list to be re-requested continuously; the
  selection kept jumping to the first dialogue of every response (with a
  click sound) and other dialogues were barely clickable, while the server
  log was spammed with `/client/mail/dialog/list`. Root cause was the mod
  clearing an internal "list updating" flag unconditionally; it now only
  does so while its own collection is running. All 1.0.x versions are
  affected — updating the client alone fixes it, no server mod required.
- Stale attachment counters (e.g. from expired mail) are now also cleared
  when the aggregated fast path is used.

### Changed

- Without the server mod, the client now refreshes the dialogue list with a
  single request instead of a multi-page loading loop (SPT returns the full
  list in one response), making the fallback path faster as well.
- Config entry `DialogueListIdleGraceMilliseconds` was removed; leftover
  entries in existing configs are ignored.
- Internal restructuring: client/server/shared project layout with a common
  mod GUID (`com.maschine.ReceiveAllChats`) for both components.

### Compatibility

- Verified against Fika 2.3.4 (client, server, headless) and UIFixes at
  source level; no conflicts. On Fika setups the server mod belongs on the
  shared SPT server, and if client mod checking is enabled, add
  `com.maschine.ReceiveAllChats` to the allowed client mods.

## [1.0.4]

- Last client-only release: reliability fixes for collecting across many
  dialogues (dialogue-list paging tuning, request timeouts, stale-counter
  cleanup) and quieter default logging (debug logging off by default,
  tuning entries marked as advanced).

## [1.0.3] and earlier

- Initial client-only releases: "Receive All" collects attachments from all
  loaded chats instead of only the selected one.
