# PewPewBoomBoom

A sound mixer for Windows. It works with any sound device.

* Five channels: Master, Game, Chat, Mic and Aux.
* Each channel plays through the first available device in its list. Drag devices to reorder them.
* Drag an app to a channel to pin it there. Apps that aren't pinned use Master.
* Closing the window keeps the mixer running in the tray.

Headset support is optional and covers selected wireless headsets.

## Run

Requires the .NET 10 SDK.

```powershell
dotnet run --project src/PewPewBoomBoom.App
```

Settings and the error log are in `%APPDATA%\PewPewBoomBoom`. Use `--settings <path>` to keep them somewhere else.

## Install and update

Friends run the `Setup.exe` from the [latest release](https://github.com/fotinakis/pewpewboomboom/releases/latest). It needs nothing installed and no admin rights. It isn't signed for Windows, so Windows warns the first time.

The installed app looks for a new release when it starts and every few hours. When there is one, an **Update** button appears. Settings are kept. The app only installs releases signed with the release key. See [ADR 2](adrs/0002-signed-updates.md).

Only installed copies update themselves. A copy built from source doesn't.

## Push

```powershell
./scripts/push.ps1
```

This runs the tests and pushes `main`. It stops if a test fails or something isn't committed.

## Release

```powershell
./scripts/release.ps1 1.2.3 --notes "What changed"
```

This pushes, then builds, signs and publishes the release on GitHub, and downloads it again to check it. It needs the GitHub CLI, the release key and a public repository. Add `--rehearse` to build and sign without pushing or publishing.

The release key is in `%USERPROFILE%\.pewpewboomboom`, readable only by your Windows account. Without it, installed copies can't be updated, so keep a backup and its passphrase somewhere else:

```powershell
./scripts/key.ps1 backup D:\release-key-backup.pem
./scripts/key.ps1 restore D:\release-key-backup.pem
```

## Test

```powershell
dotnet test
```

Some tests use the PC's real sound devices. They play silence.

## Layout

* **Core**: decides what to change. Pure and independent of Windows. See the [ADRs](adrs).
* **Windows**: reads and changes Windows audio.
* **Headset support**: optional, behind a generic interface.
* **Updates**: finds and installs signed releases.
* **App**: the window and tray icon.
* **Release**: the tool behind the scripts.

## Third-party software

The installed app includes [.NET](https://github.com/dotnet/runtime) and [Velopack](https://github.com/velopack/velopack), both under the MIT license. Their license texts are in the app's `licenses` folder.

## License

[MIT](LICENSE)
