# PewPewBoomBoom

A sound mixer for Windows. It decides which device every app plays through and how loud it is, all from one screen. It works with any sound device that Windows supports.

* **Channels:** Master, Game, Chat, Mic and Aux each have their own volume, mute and devices.
* **Automatic switching:** each channel uses the first available device in its list. When a device goes away, sound moves to the next one, and moves back when it returns. Drag devices to reorder them.
* **Apps:** drag an app to a channel to pin it there. Apps that aren't pinned use Master.
* **Tray:** closing the window keeps the mixer running.

Some wireless headsets stay connected to Windows while they are switched off. Headset support notices that, and follows the headset's game and chat balance dial.

Headset support is optional and covers selected wireless headsets.

## Install and update

Run the `Setup.exe` from the [latest release](https://github.com/fotinakis/pewpewboomboom/releases/latest). It needs nothing installed and no admin rights. It isn't signed for Windows, so Windows warns the first time.

The installed app looks for a new release when it starts and every few hours. When there is one, an **Update** button appears. Settings are kept. The app only installs releases signed with the release key. See [ADR 2](adrs/0002-signed-updates.md).

Only installed copies update themselves. A copy built from source doesn't.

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

Some tests use the PC's real sound devices. They play silence. Window tests run out of sight and don't take the keyboard. Tests of a real headset pass without checking anything when none is plugged in.

## Layout

* **Core**: decides what to change. Pure and independent of Windows. See the [ADRs](adrs).
* **Windows**: reads and changes Windows audio.
* **Headset support**: optional, behind a generic interface.
* **Updates**: finds and installs signed releases.
* **App**: the window and tray icon.
* **Release**: the tool behind the scripts.

## For maintainers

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

## Third-party software

The installed app includes [.NET](https://github.com/dotnet/runtime) and [Velopack](https://github.com/velopack/velopack), both under the MIT license. Their license texts are in the app's `licenses` folder.

## License

[MIT](LICENSE)
