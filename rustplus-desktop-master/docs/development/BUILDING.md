# Building Rust+ Desktop Locally

If you are a developer looking to compile and build **Rust+ Desktop** from the source code, you'll need to set up a few things first. Some sensitive files and proprietary assets are intentionally ignored via `.gitignore`.

## Prerequisites
- **IDE:** Visual Studio 2022 (recommended) or JetBrains Rider
- **Framework:** .NET 8 SDK with the Windows Desktop Development workload
- **Node.js:** Required to build the GeneticsLab frontend; it is not shipped with the app.

---

## 1. Generated Secrets (`ObfuscatedSecrets.cs`)

The build generates `src/RustPlusDesktop/Services/Data/ObfuscatedSecrets.cs`
from the ignored repository-root `.env` using
`tools/build/obfuscate-secrets.ps1`. Do not create a hand-written replacement
or commit the generated file. Obfuscation is not encryption; use development
credentials and keep production credentials out of source control.

## 2. Environment Variables (`.env`)
The app expects an environment file in the root directory.
Copy `.env.example` to `.env` beside `RustPlusDesk.sln` and use development credentials.

## 3. The 3D Map Parser
Rust+ Desktop v7.0.0 introduced an interactive 2D/3D Map engine. **Please note that the 3D Map Parser module is proprietary intellectual property and is NOT open-source.** It is integrated into Rust+ Desktop under a specific license and is therefore entirely excluded from this repository.

**What this means for local builds:**
- You do **not** need the `vendor/MapParser` folder to successfully compile and run the application.
- The build will succeed without it.
- Without it, the 3D button offers a separate basic local terrain preview, including approximate biome colours, unnamed monument points and simplified road, rail, river and powerline paths. Select a current `.map` file manually; the preview does not verify that it belongs to the connected server.
- `ExperimentalSpawnFilter` is an internal generic binary filter evaluator for topology, dominant biome and ground texture (splat) inputs. It accepts explicit caller-provided rules, including alternatives; it ships no resource rule catalog and makes no claims about current Rust server behaviour. It samples cell centres rather than reproducing game interpolation, and outputs eligibility, not live spawns or density. There is no UI for it yet.
- For reproducible offline checks, `tools/map-inspector/experimental_spawn_filter.py MAP RULES.json OUTPUT.pgm` evaluates explicit masks with a separate Python implementation. It requires the Python `lz4` package. `RULES.json` is an array of up to 64 objects with unsigned integer masks `all`, `any`, `not`, `biomes`, and `splats`; omitted fields are zero and rules are ORed. For a synthetic (not a Rust resource) example, `[{"any":32,"biomes":2,"splats":48}]` selects sampled forest topology, temperate biome and majority grass/forest. PGM pixels are binary north-up, not density; this tool does not supply or validate game rules. It rejects an output path that resolves to an input.
- `ExperimentalOreCandidates` is an internal prototype only, not enabled in the UI. It samples 512×512 cell centres using topology and biome layers, applying an old temperate/tundra ore eligibility filter documented by [RustEdit (2018)](https://www.rustedit.io/threads/preparing-your-map-for-auto-spawned-prefabs-trees-nodes-animals-etc.14/); topology meanings are documented by the [Facepunch Rust.World SDK](https://github.com/Facepunch/Rust.World). It omits other biomes, spawning populations, collisions, monument radii and server modifications. It cannot be treated as observed ore, density, or a verified game filter. Server-side validation is required before exposing it as an experimental candidate layer.
- When the private parser is absent and no prepared map data exists, the main 2D heatmap menu can import a pre-existing JSON file containing `heatmaps` 512×512 grids or deflated `cellHeatmapsB64` fine grids up to 2048×2048 (up to 64 categories). Fine layers are decompressed on demand with an output limit, falling back to a valid coarse grid if damaged. It is kept in memory for the selected server session; it checks world size when available but cannot verify the map identity. Missing categories are reported, not generated.
- The local preview can import pre-existing `map_data.json` 512×512 `heatmaps` grids (all available categories, up to 128) and overlay them on its terrain in 2D or 3D. The 512×512 layer is applied as a texture rather than sampled at terrain vertices, with an adjustable relative density threshold; layers found only in `cellHeatmapsB64` are not supported. The selected JSON is read locally, and its correspondence to the map is not verified. It does not generate resource heatmaps from a `.map` file.
- The local preview can also be switched to an orthographic top view (east right, north up); the same approximate layers and team markers are visible there. Mouse wheel changes zoom; dragging rotates only the 3D view.
- The preview is not a replacement for the full viewer: it shows monument positions only as unnamed points and connected online team members as anonymous points, but has no monument models, buildings, in-game textures, generated heatmaps, or other advanced features. Team positions are shown only when the selected server is fully connected and its map size matches; equal size does not prove the chosen `.map` file is correct. The full licensed parser and viewer are still needed for those.

---

## Building

For everyday builds, double-click `tools\build.cmd` or run it from the
repository root. It installs Genetics Lab dependencies when missing, builds
the frontend and Windows solution, and keeps the window open with the result.
It uses Debug configuration and does not run tests or publish anything.

The finished executable is
`src/RustPlusDesktop/bin/Debug/net8.0-windows10.0.17763.0/RustPlusDesk.exe`.
Files under `obj`, including `apphost.exe`, are generated build intermediates;
do not launch or distribute them. They are recreated after a clean build.

### Manual setup and verification

From the repository root:

```powershell
git submodule update --init --recursive
npm --prefix src/RustPlusDesktop/Features/GeneticsLab ci
npm --prefix src/RustPlusDesktop/Features/GeneticsLab run build
dotnet restore RustPlusDesk.sln
dotnet build RustPlusDesk.sln
dotnet test tests/RustPlusDesktop.Tests/RustPlusDesktop.Tests.csproj
```

The authentication submodule requires access to its private repository. If you
have access to MapParser, place its private checkout at `vendor/MapParser/`.
Its source stays ignored; the release workflow checks it out separately.

For Hot Reload, run `tools\dev.cmd`. Alternatively, open `RustPlusDesk.sln`
in Visual Studio and run the app project. See [repository layout](../README.md)
for folder responsibilities and [release automation](RELEASING.md) for packaging.
