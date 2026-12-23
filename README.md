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

## Share

```powershell
dotnet publish src/PewPewBoomBoom.App -p:PublishProfile=Standalone
```

This makes one file, `artifacts/standalone/PewPewBoomBoom.exe`, for 64-bit Windows. It needs nothing installed. It isn't signed, so Windows warns the first time it is opened.

## Test

```powershell
dotnet test
```

Some tests use the PC's real sound devices. They play silence.

## Layout

* **Core**: decides what to change. Pure and independent of Windows. See the [ADRs](adrs).
* **Windows**: reads and changes Windows audio.
* **Headset support**: optional, behind a generic interface.
* **App**: the window and tray icon.

## License

[MIT](LICENSE)
