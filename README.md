# I'm a Blind Human

A screen reader accessibility mod for the horror game **[No, I'm not a Human](https://store.steampowered.com/app/3180070/)** (Trioskaz).

The game is a narrative, visually-driven experience with no built-in screen reader support. This mod speaks the game's text — dialogue, menus, prompts, inspection signs, and a status readout — directly to your screen reader, and makes the mouse-and-look interactions (menus, the room photo, the fridge, the radio dial, the phone) navigable from the keyboard.

Blind and low-vision players can play with NVDA, JAWS, or Windows Narrator running. With no screen reader running, speech falls back to a built-in Windows voice.

## Requirements

- **No, I'm not a Human** (Steam, Windows 64-bit)
- **[MelonLoader](https://github.com/LavaGang/MelonLoader/releases/latest)** v0.7+ installed into the game (tested with 0.7.5)
- **[.NET 6 Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/thank-you/runtime-6.0.36-windows-x64-installer)**, which MelonLoader needs and, as of 0.7.5, no longer downloads for you
- A screen reader (NVDA, JAWS, or Narrator) — optional; without one, speech uses a built-in Windows voice

## Installation

1. Install the **.NET 6 Runtime (x64)** if you don't have it, then install **MelonLoader** into the game (run its installer and point it at `NoImNotAHuman.exe`). One-time step; not bundled here.
2. Download the latest release zip from the [Releases page](https://github.com/ObjectInSpace/im-a-blind-human/releases).
3. Extract the zip into your game folder (`...\steamapps\common\No, I'm not a Human\`), keeping the folder structure. This places:
   - `Mods\NoImNotAHumanAccess.dll` and `Mods\Prism.Net.dll`
   - `prism.dll` in the **game root** (next to `NoImNotAHuman.exe`)
4. Launch the game. The main menu should start talking once it appears.

> **`prism.dll` must sit in the game root next to the exe.** Without it there is no speech, and MelonLoader's log says so.

If you're upgrading from 1.0.3 or earlier, you can delete `Mods\UnityAccessibilityLib.dll`, `UniversalSpeech.dll`, `nvdaControllerClient.dll`, and `ZDSRAPI.dll`; the mod no longer uses them.

## Keyboard

| Key | Action |
| --- | --- |
| Arrow keys / Enter | Navigate menus, the room photo, fridge, radio dial, and phone pad |
| `` ` `` (backtick) | Repeat the last spoken line |
| F7 | Read the controls available in the current context ("what can I do here") |
| F8 | Repeat / diagnostic trigger (also used for bug reports) |
| F9 | Status readout — day/phase/energy/items and any corpses present; in a conversation, the last inspection result; on the phone, your known numbers |

The mod claims the arrow keys and Enter **only** in the four contexts where the game itself doesn't use them (room photo, fridge, radio, and 3D scene stepping) — never in the main menu, the pause menu, or dialogue, where the game's own navigation owns those keys.

## Screen readers

- **NVDA** — works out of the box; arrow keys pass through to the game.
- **Narrator / no screen reader** — speech uses a built-in Windows voice, separate from Narrator's own.
- **JAWS** — supported, but not yet tested with this version. If anything doesn't work, please file an issue.

## How it works

The game runs on Unity 6.3 with the **IL2CPP** scripting backend. The mod is a **[MelonLoader](https://github.com/LavaGang/MelonLoader/)** mod (MelonLoader injects it into the IL2CPP process). Speech is emitted through **[Prism](https://github.com/ethindp/prism)** and its **[prism.net](https://github.com/qt06/prism.net)** binding, which talk to NVDA, JAWS, and Windows voices directly rather than through Unity's slower UIA notification channel.

Text is captured by hooking the game's own systems with Harmony:

- **Dialogue** is a Yarn Spinner pipeline with a central subtitle sink; a hook there speaks each rendered line, expanding localization placeholders and reading the resolved localized string so speech follows the game's language setting.
- **Menus** are narrated by tracking uGUI focus and speaking the focused control's label and state.
- **World interactions** (room photo, fridge, radio, phone, inspection signs, corpses, HUD/status) each have a dedicated narrator that reads the relevant localized game strings.

Everything spoken follows the language selected in the game. The mod uses the game's own translated text wherever there is some. The few words the game has no text for (inspection signs, furniture in 2D scenes, a handful of labels) live in `lang/*.txt`, one file per language the game offers; corrections from native speakers are welcome.

## Building from source

Requires the .NET SDK (6 or later; developed with 10) and a MelonLoader-patched copy of the game (running the game once after installing MelonLoader generates the IL2CPP interop assemblies the build references).

```sh
dotnet build -c Release
```

By default the build references the game at `D:\SteamLibrary\steamapps\Common\No, I'm not a Human` and, if a `Mods` folder is present there, **deploys the built DLL straight into the game** so changes can be tested immediately. Override the game location if your install differs:

```sh
dotnet build -c Release -p:GameDir="C:\Path\To\No, I'm not a Human"
```

Speech dependencies are included: `libs\prism.dll` is the official Prism 1.0.0-rc1 x64 build, and `vendor\prism.net\` holds the binding's source, pinned to a commit (see [`VENDORED.md`](vendor/prism.net/VENDORED.md)). See [`NoImNotAHumanAccess.csproj`](NoImNotAHumanAccess.csproj) for the full reference and deploy setup.

## Project layout

| Path | Contents |
| --- | --- |
| `src/` | Mod source — the only code that is compiled |
| `src/Dialogue/` | Yarn Spinner subtitle/dialogue hooks |
| `src/Menus/` | Menu focus tracking and control narration |
| `src/World/` | World interaction narrators (photo, fridge, radio, phone, signs, corpses, status, HUD) |
| `src/Speech/` | Speech output abstraction over Prism |
| `vendor/prism.net/` | Pinned source of the .NET binding for Prism |
| `src/Interop/` | IL2CPP raw-interop helpers |
| `docs/` | Research notes, feasibility findings, and the accessibility roadmap |
| `release/` | Packaging script and staged release zips |

## License

The mod, Prism, and prism.net are separate works. Prism and prism.net are redistributed under the MPL-2.0, along with the third-party licenses Prism carries (included in release zips under `licenses\`).
