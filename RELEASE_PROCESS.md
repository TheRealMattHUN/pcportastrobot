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

The script needs a finished `Build\RunHybrid` and writes `AstroBotPC-AstroHybrid-<version>-Windows-x64.zip`. It stops when:

- a bundled managed DLL does not match the binding redirects. `Tests/test_managed_dependencies.ps1 -AppDir AstroHybrid.App/bin/Release` runs the same check separately.
- `kyty_gpu.dll` was not built from the patch series in `Source/kyty-hybrid`.
- the recorded pipeline list or the fonts are missing.
- a game file, a save or a cache ended up in the package.

## 3. Create the Linux package

Run the `Build Native Linux x64 Release` workflow. It builds and packs everything for Linux. With `release_tag` set, it attaches the archive to that release.

## 4. Publish

Create a GitHub release tagged `v<version>`, attach the zip and list the changes. The launcher does not check for updates. RecompLauncher reads `recomplauncher.json` from the root of the zip.
