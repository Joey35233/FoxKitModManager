# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project overview

FoxKitModManager is a mod-management toolchain for Fox Engine games (Metal Gear Solid V: The Phantom Pain). The repo currently contains a single project, `Unpacker`, which mounts the game's encrypted `.dat` (SQAR) archives and extracts their contents. Future projects (packer, manager UI, etc.) will live alongside it in the same solution.

- TargetFramework: `net10.0`
- `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>`, `Nullable enable`, `ImplicitUsings enable` — pointer-heavy reinterpret-cast code over `StructLayout` types is the norm.

## Build / run

```powershell
dotnet build FoxKitModManager.sln
dotnet run --project Unpacker -- "C:\path\to\MGS_TPP\mgsvtpp.exe"
```

The first arg must be the full path to `mgsvtpp.exe` or `Tpp_main_win64.exe`; anything else exits silently (see `Program.Main`). The program writes extracted blobs as `0x{hash:x8}.dat` into the **current working directory**, so `cd` to a scratch folder before running.

There is no test project.

## Architecture

The unpacker is a port of the engine's own archive-mount path. Understanding the data flow requires three layers stacked on top of each other:

### 1. Mount discovery (`Program.cs`)
1. `FileSystemLocator.ResetMediaRootName` is seeded from the exe's directory; chunk paths are resolved as `<gameDir>/master/<chunkName>`.
2. `chunk0.dat` is mounted as the `fmanifest` chunk and the file with hash `0xac8445ada1c810e4` is read out — this is the XML chunk manifest.
3. The manifest's `<chunk label= qar= textures=>` entries are each mounted as additional `MountPoint`s.
4. `PopulateUniqueFileList` is called in **reverse mount order** so later (lower-priority) chunks lose to earlier ones in the dedup dictionary — but indexing uses `mountId = i` in that reverse loop, so the file is then assigned to the chunk that actually wins. Be careful when changing this loop direction; the priority semantics are load-bearing.
5. `Parallel.For` exports each mount's deduped file list concurrently.

### 2. SQAR archive format (`SecureQarFile.cs`)
- Signature `'SQAR'` = `0x52415153`. Header, file-hash table, and content-hash table are all XOR-obfuscated with `EC1.SEHeader` before use.
- `SQarFlags.Use4kBlockSize` toggles the block-size exponent between 10 (1 KiB) and 12 (4 KiB). All file offsets in the `FHash` table are stored in *blocks*, packed in the upper bits of `FHash.Info` (`Info >> 40 << BlockSizeExp` → byte offset).
- `FHash.Info` layout (little-endian fields packed into one u64): low 32 bits = path-hash high dword, next byte = path-hash low byte, upper 24 bits = block offset. `Search` uses a binary search keyed on `((hash & 0xff) << 32) | (hash >> 32)` to match this layout.
- Each file region starts with a `ContentHeader` (also `EC1.SEHeader`-obfuscated), followed by `CompressedSize` bytes of content that need `EC1.SEContent` to be applied (keyed by `contentHeader.Hash` low 32 bits and the offset within the content region).

### 3. Per-file payload (`Decrypter.cs`, plus inline logic in `SecureQarFile.Export`)
After `EC1.SEContent` is undone, the payload may have a *second* encryption layer keyed on `contentHeader.Hash >> 0x33` (the file-type/extension hash):
- `2629` or `7594` → zlib (`.fpk` / `.fpkd`); decompress via `ZLibStream`.
- `796` → `Decrypter.Decrypt`, which itself handles two sub-formats:
  - `0xA0F8EFE6` — plain XOR stream cipher (`Decrypt(byte*, byte*, ulong, uint seed)`).
  - `0xE3F8EFE6` — same XOR, then zlib over the result.

The XOR stream in `Decrypter.Decrypt(byte*, byte*, ulong, uint)` is a 32-bit LCG (`key = key * 0x2E90EDD + addend`) and tail bytes after the last full u32 block are **copied, not XORed**. Don't "fix" that — it matches engine behavior.

### Engine-fidelity rule
Code in `Fox.FileSystem` (Decrypter / SecureQarFile / EC1 / FileSystemLocator) mirrors the original engine implementation, including quirks (tail-byte memcpy, the reverse-iteration mount priority, the manifest hash `0xac8445ada1c810e4`, the hardcoded `>> 0x33` extension-hash checks). Treat these as wire-format constraints — changing them silently breaks compatibility with shipped game data. If a quirk seems wrong, verify against the engine before "cleaning it up".

## Conventions worth knowing

- Unsafe pointer code interops with managed buffers via `fixed`; always pin before passing to `EC1.SE*` or `Decrypter.Decrypt`.
- `EC1.SEHeader`/`SEContent` are **involutions** (XOR) — calling them a second time un-obfuscates. The same function name is used for "encrypt" and "decrypt".
- File output uses `File.WriteAllBytesAsync` without awaiting; the `Parallel.For` finishes before tasks complete. Don't refactor to async without considering that the program currently relies on process shutdown to flush.
