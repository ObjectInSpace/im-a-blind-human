# Vendored: prism.net

- Source: https://github.com/qt06/prism.net (MPL-2.0; see `LICENSE` and `NOTICE`)
- Commit: `71b7eb6c791b26e30b7341256ecd766a49a2f7d8` (targets Prism 0.18.4)
- `src/` is upstream's `src/Prism/`, unmodified. Upstream's project file is replaced by `Prism.Net.csproj`.

It is not on NuGet, which is why it is vendored. The native library it calls is `libs/prism.dll`, taken from the
official Prism **1.0.0-rc1** release rather than prism.net's bundled build:

- https://github.com/ethindp/prism/releases/tag/v1.0.0-rc1, `prism-windows-x64.zip`, `dynamic/release/bin/prism.dll`
- SHA-256: `0797bd0ed6bab1ad769e4d5761156b010d3e763f346fcc83ba7f32928671d8ab`

The C API is the same in 0.18.4 and 1.0.0-rc1 apart from one added backend ID (Dolphin). When updating either half,
diff `include/prism.h` between the two versions first.
