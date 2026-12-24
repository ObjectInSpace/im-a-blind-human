# I'm a Blind Human — accessibility mod for *No, I'm not a Human*

A screen reader accessibility mod. Game text (dialogue, menus, prompts, inspection
signs, status) is spoken directly to your screen reader via Prism, with a
built-in Windows voice as fallback if no screen reader is running. Menus, the room photo, fridge,
radio, and phone are navigable with the arrow keys and Enter.

## Requirements

- *No, I'm not a Human* (Steam, 64-bit)
- [MelonLoader](https://github.com/LavaGang/MelonLoader/releases/latest) v0.7+ installed into the game
  (tested with 0.7.5)
- [.NET 6 Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/thank-you/runtime-6.0.36-windows-x64-installer),
  which MelonLoader needs and, as of 0.7.5, no longer downloads for you
- A screen reader (NVDA, JAWS, or Narrator) — or none, and it falls back to a built-in Windows voice

## Installation

This zip is laid out to mirror your game folder, so the simplest install is to extract
it straight into the game directory and let the files land in place.

1. Install the .NET 6 Runtime (x64) if you don't have it, then install MelonLoader into the
   game (run MelonLoader's installer, point it at
   `NoImNotAHuman.exe`). This is a one-time step and is **not** bundled here — get it
   from the link above.
2. Extract this zip into your game folder
   (`...\steamapps\common\No, I'm not a Human\`), keeping the folder structure. That
   places:
   - `Mods\NoImNotAHumanAccess.dll` and `Mods\Prism.Net.dll`
   - `prism.dll` in the game root (next to `NoImNotAHuman.exe`)
3. Launch the game. You should hear "I'm a Blind Human accessibility mod loaded."

If you'd rather copy by hand: put the two DLLs from `Mods\` into the game's `Mods\`
folder, and `prism.dll` from the zip root into the game root next to the exe.

> `prism.dll` **must** sit in the game root next to the exe. Without it there is no speech.

If you're upgrading from 1.0.3 or earlier, you can delete `Mods\UnityAccessibilityLib.dll`, `UniversalSpeech.dll`, `nvdaControllerClient.dll`, and `ZDSRAPI.dll`; the mod no longer uses them.

## Keyboard

| Key | Action |
| --- | --- |
| Arrow keys / Enter | Navigate menus, room photo, fridge, radio dial, phone pad |
| ` (backtick) | Repeat the last spoken line |
| F7 | Repeat the controls for the current context |
| F9 | Status (day/phase/energy/items, plus any corpses present) — or, in a conversation, the last inspection result; on the phone, your known numbers |
| F8 | Repeat / diagnostic trigger (for bug reports) |

## Screen readers

- **NVDA** — works out of the box; arrows pass through to the game.
- **Narrator / no screen reader** — speech uses a built-in Windows voice, separate from
  Narrator's own.
- **JAWS** — speech works via FSAPI. JAWS intercepts the arrow keys, so arrow-key navigation
  may not work, and the mod doesn't currently include a workaround. If you play with JAWS,
  please file an issue to say how it goes.

## Licenses

Prism (https://github.com/ethindp/prism) and prism.net (https://github.com/qt06/prism.net)
are redistributed under the MPL-2.0, and their source is available at those addresses. Their
licenses, and those of the libraries Prism uses, are in `licenses\` in this zip. The mod
itself is a separate work.
