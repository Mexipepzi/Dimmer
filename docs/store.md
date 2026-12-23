# Microsoft Store package

The Store gets its own build of the same source code. `dotnet build src -c Release -p:Store=true -o build-store` sets the constant `STORE`, and [Pack-Store.ps1](../installer/Store/Pack-Store.ps1) turns the result into an MSIX package (needs the Windows SDK).

What is different from the version on GitHub:

- No setup and no update check, the Store installs and updates. The setting only covers the list of community presets.
- No help for true stretch, because it needs administrator rights, which the Store does not allow.
- *Start with Windows* is off until the user turns it on.
- Settings are stored in the folder of the package. On the first start, the settings of an installed version from GitHub are copied.

## Set up once

Reserve the name in Partner Center and copy the three values under *Product identity* into [identity.json](../installer/Store/identity.json). The ones in there now are placeholders, and the Store rejects a package with the wrong values.

## Every version

1. Raise `Version` in [ScreenMoon.csproj](../src/ScreenMoon.csproj), as for every release.
2. Take the artifact *ScreenMoon-Store* from the Build workflow on `main`. It contains the `.msix` and the report of the Windows App Certification Kit. The package is not signed, Microsoft signs it.
3. Upload the `.msix` in Partner Center.
