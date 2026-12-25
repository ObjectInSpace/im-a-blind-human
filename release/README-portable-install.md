## Requirements

- *No, I'm not a Human* (Steam, 64-bit). The game itself is not included.
- An internet connection the first time you start the game with the mod.
- A screen reader (NVDA, JAWS, or Narrator), or none, and it falls back to a built-in Windows voice

This portable zip includes the mod, Prism, MelonLoader 0.7.5 and the .NET 6 runtime. You don't
need to install anything else.

## Installation

1. Close the game.
2. Extract this zip straight into your game folder
   (`...\steamapps\common\No, I'm not a Human\`). Choose to replace files if Windows asks.
   To find the game folder in Steam: open the game's Properties, then Installed Files, then Browse.
   `winhttp.dll` and `prism.dll` must end up next to `NoImNotAHuman.exe`.
3. Start the game from Steam. **The first start takes longer than usual, with no speech while you
   wait.** MelonLoader downloads a few files it needs and prepares the game for mods. This only
   happens again after a game update.
4. The main menu should start talking once it appears.

If you already have MelonLoader, this replaces it with 0.7.5. Your saves and other mods are not touched.

To remove the mod, delete `winhttp.dll`, `prism.dll`, and the `MelonLoader` and `Mods` folders from
the game folder. If you use other mods, only delete `NoImNotAHumanAccess.dll` and `Prism.Net.dll` in
`Mods`, and `prism.dll`.

