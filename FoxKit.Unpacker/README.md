# FoxKit.Unpacker

Run the .NET 10 exporter from the solution directory in PowerShell.

```powershell
dotnet run --project FoxKit.Unpacker -c Release --no-launch-profile -- `
  'C:\Program Files (x86)\Steam\steamapps\common\MGS_TPP\mgsvtpp.exe' `
  'E:\Root2' "$HOME\Desktop\TPPPathUnhashing\qar_dictionary.txt"
```

The first argument can also be the game directory. The output directory can be empty. A rerun refreshes files and tables without deleting stale paths, so use a fresh directory for a clean comparison.

## Path lookup

The first dictionary supplies extensionless paths. The exporter also looks for the following files relative to it, in order.

- `MTAR/MGO/combined_gani_paths.txt`
- `CAAR/combined_cani_paths.txt`
- `CAAR/combined_uia_paths.txt`
- `MTAR/search_runs/intermediate/log_gani.txt`

Additional dictionary arguments follow these files. The bundled `PathDictionary.txt` provides a final fallback for standalone movies and other entries. Each lookup combines the stem and extension and checks the complete path code. Source paths display a leading slash in tables. The hash omits that slash for paths outside `/Assets/`.

## Output

- `Z/tpp`, `Z/mgo` and `Z/fox` mirror the corresponding virtual projects under `/Assets/`. Unresolved hashes go directly in `Z`. Non-assets go in `TPP_Source` and `MGO_Source`. Both titles receive their own copy of shared files. On Windows an embedded folder such as `blood.` becomes `blood%2E` on disk.
- TPP patches take priority over DLC updates and base chunks. The exporter selects one entry per title and full hash. Direct SQAR members take precedence over members of packs for the same title. When several packs supply the same path, the first occurrence wins. The parent packs remain available. Assets with conflicting contents between titles go under `Z/_variants/<title>`. Case-only conflicts can add a hash subdirectory.
- Each FPK/FPKD pair gets a single JSON `.fpkl` with `.fpkl` prerequisite paths. FPK members are grouped using the type order in the embedded examples, followed by FPKD members in reverse archive order. Differing embedded originals are kept under `Z/_embedded`.
- Regular MTAR and CAAR members are extracted byte for byte. Mini MTAR tracks are expanded to legacy FoxData GANI with shared layout, unit flags, segment offsets, motion points, slope parameters, skeleton names where available, and embedded events. Missing skeleton lists use the no-skeleton flag. Reconstruction preserves compressed keys. Original authoring strings and padding may be unavailable.
- PFTXS version 2 TEXL members fill in missing FTEX and numbered FTEXS files. Each `.pftxl` contains a JSON array of the pack's FTEX virtual paths in TEXL order. FSOP shader names become paths under the archive stem, with `_vs.vso` and `_ps.pso` for decoded DXBC. These paths and their hashes are generated because FSOP stores names without full virtual paths.
- `Stats` contains one UTF-8 TSV per group, ordered by virtual path. Each full hash has one row with a comma-separated `titles` list. The 16-digit hash includes the extension. The 13-digit base hash uses the low 50 bits. SQAR includes the union with PFTXS per title and full hash. The `PFTXS` tag denotes entries absent from both direct inventories. `pftxs_only_titles` preserves title-specific gaps even for a shared texture.

## Extending and testing

Reference the new module project from the unpacker and call the module's registration method in `Program.cs`. Register an extension, a statistics group and a reader on `ArchiveRegistry`. The reader emits named or hashed members through `IArchiveOutput`. Nested archive dispatch, statistics and destination paths are handled by the unpacker.

To compare the exported animations with the source archives using Python 3.10 or newer, run `python FoxKit.Unpacker/verify_gani.py E:\Root2`. The check follows the FoxData links and compares the compressed track data, motion points and event bytes with each mini record. It also checks regular GANI payloads and identifies loose overrides. This is a binary comparison. Playback in the game requires separate testing.
