# Release tools

## Link into a Unity project

Close the target Unity Editor, then run this script from the package checkout. It links the shared `Runtime`,
`Foundation` and `Editor` sources into `Assets/RD/DependencyInjection`, preserves their Unity metadata, and ignores
linked source contents in the consumer repository:

```powershell
.\Tools\Link-DependencyInjection.ps1 -Project 'C:\path\to\UnityProject'
```

The command is idempotent and refuses to replace existing non-junction content or links to another source.

## Release

Version source: `Tools/product.json`. A bump keeps `AssetStore/Listing.md` and the package `CHANGELOG.md` in sync.

```powershell
.\Tools\Release.ps1 -Show
.\Tools\Release.ps1 -Check                  # validate only
.\Tools\Release.ps1 -Bump patch             # or minor / major / -Version 1.2.0
.\Tools\Release.ps1 -Bump minor -NoBuild
.\Tools\Release.ps1 -Test                   # Edit Mode tests, then rebuild the current version
```

1. Bump. The script adds a `## <version>` stub to `CHANGELOG.md`; replace the `TODO` line (validation fails until you do).
2. Validation checks version consistency, `.meta` files and GUIDs, forbidden files, path length, assembly references,
   required files and media sizes (icon 160x160, card 420x280, cover 1950x1300, 3+ screenshots at 1200px or wider).
3. The package is exported to `Build/RD.DependencyInjection-<version>.unitypackage`.
4. In Unity: `Tools > Asset Store > Uploader` (Pre-exported .unitypackage), then submit in the Publisher Portal.
5. Commit and tag `v<version>`. Tools never commit, tag or upload.

The same steps are in the editor under `Tools/RD/Release`. From the editor the export runs in-process, so the
project can stay open. The command-line build starts Unity in batch mode and needs the project closed.
