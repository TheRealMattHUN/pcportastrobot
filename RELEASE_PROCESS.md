# Release process

## 1. Build the launcher

```powershell
msbuild AstroHybrid.App/AstroHybrid.App.csproj /t:Restore,Rebuild /p:Configuration=Release
```

Rebuild, so updated package dependencies replace the old DLLs in `AstroHybrid.App/bin/Release/`.

## 2. Create the Windows package

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\release\make_release.ps1 -Version 1.2.41 -Out <folder>
```

The script needs a finished `Build\RunHybrid`. Without a game dump, create it with:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\build.ps1 -LibrariesOnly
python Tools\prepare_sources.py kyty
Tools\hybrid\build-kyty-pgo.cmd
python -I Tools\hybrid\make_run_hybrid.py --without-game
```

Get the fonts with `Tools\release\get_fonts.ps1 -Out <parent of the output folder>\fonts\noto`. [Source/README.md](Source/README.md) lists the tools these builds need.

`make_release.ps1` writes `AstroBotPC-AstroHybrid-<version>-Windows-x64.zip`. It stops when:

- a bundled managed DLL does not match the binding redirects. `Tests/test_managed_dependencies.ps1 -AppDir AstroHybrid.App/bin/Release` runs the same check separately.
- `kyty_gpu.dll` was not built from the patch series in `Source/kyty-hybrid`.
- a pipeline list or the fonts are missing.
- a game file, a save or a cache ended up in the package.

The `Build Windows x64 Release` workflow does steps 1 and 2 on GitHub. With `release_tag` set, it attaches the zip to that release.

## 3. Create the Linux package

Run the `Build Native Linux x64 Release` workflow. It builds and packs everything for Linux. With `release_tag` set, it attaches the archive to that release.

## 4. Publish

Create a GitHub release tagged `v<version>`, attach the zip and list the changes. The launcher does not check for updates. RecompLauncher reads `recomplauncher.json` from the root of the zip.
