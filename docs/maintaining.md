# Maintaining PewPewBoomBoom

Everything for building, running, testing and releasing the app. To only use it, see the [README](../README.md).

## Build and run

You need 64-bit Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src/PewPewBoomBoom.App
```

Only one copy runs at a time, so quit an installed one first. Settings and the error log are in `%APPDATA%\PewPewBoomBoom`. Use `-- --settings <path>` to keep them somewhere else.

## Test

```powershell
dotnet test
```

Tests that use Windows desktops, the registry, hard links or real hardware are tagged with `Category=Integration`. Run only the fast pure unit tests with:

```powershell
dotnet test --filter "Category!=Integration"
```

Some tests use the PC's real sound devices. They play silence. Window tests run out of sight and don't take the keyboard. Tests of a real headset pass without checking anything when none is plugged in.

Set `PEWPEW_SCREENSHOTS` to a folder to keep pictures of the window from the tests. `readme.png` is the one in the README, saved as `docs/mixer.png`. It shows sample devices and apps.

## Layout

* **Core**: decides what to change. Pure and independent of Windows. See the [ADRs](../adrs).
* **Windows**: reads and changes Windows audio.
* **Headset support**: optional, behind a generic interface.
* **Updates**: downloads signed releases and swaps versions.
* **App**: the window, the tray icon and the installer.
* **Release**: the tool behind the scripts.

## Scripts

The scripts need PowerShell 7 and the GitHub CLI.

### Push

```powershell
./scripts/push.ps1
```

This runs the tests and pushes `main`. It stops if a test fails or something isn't committed.

### Release

```powershell
./scripts/release.ps1 0.2.0 --notes "What changed"
```

This pushes, then builds, signs and publishes the release on GitHub, and downloads it again to check it. It needs the GitHub CLI and the release key. While the repository is private, only people with access to it can download a release, and installed copies can't see it. Add `--rehearse` to build and sign without pushing or publishing.

Versions follow [semantic versioning](https://semver.org) and stay on 0.x until the maintainer decides otherwise. A release with new features raises the middle number, such as 0.2.0. A release with only fixes raises the last one, such as 0.2.1.

The release key is in `%USERPROFILE%\.pewpewboomboom`, readable only by your Windows account. Without it, installed copies can't be updated, so keep a backup and its passphrase somewhere else:

```powershell
./scripts/key.ps1 backup D:\release-key-backup.pem
./scripts/key.ps1 restore D:\release-key-backup.pem
```

## Updates

A release is one program that is the app, its installer and its updater. The installed app looks for a new release when it starts and every few hours, downloading and installing newer releases signed with the release key automatically while showing progress in the window. **Check for updates** in Settings checks on demand and offers the **Update** button when a newer release is found. The app goes back to the old version if the new one doesn't start. See [ADR 3](../adrs/0003-own-installer-and-updater.md). A copy built from source doesn't install or update itself.

The app is installed in `%LOCALAPPDATA%\Programs\PewPewBoomBoom`. Uninstalling it from Windows' list of installed apps keeps the settings. Problems with installing and updating are in `%APPDATA%\PewPewBoomBoom\setup.log`.

## Third-party software

The installed app includes [.NET](https://github.com/dotnet/runtime), which is under the MIT license. The license texts are in the app's `licenses` folder.
