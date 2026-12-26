# PewPewBoomBoom

A no-frills, no-advertising, no-junk sound mixer for Windows.

Sane fallbacks when you disconnect your headphones. Meant for gamers who just want it to work.

![The mixer, with devices, volume and apps for each channel](docs/mixer.png)

* **Channels:** Master, Game, Chat, Mic and Aux each have their own volume, mute and devices.
* **Automatic switching:** each channel uses the first available device in its list. Drag devices to reorder them.
* **Apps:** games play in Game, voice apps in Chat and everything else in Master. Drag an app to another channel to keep it there.
* **Equalizer:** Master, Game, Chat and Aux each have ten bands and a few presets. It asks for an administrator once, when you install it.
* **Headsets:** the battery of Bluetooth headsets is shown at the top. For some other wireless headsets, the mixer also shows the battery, notices when they're switched off and follows their game and chat dial.
* **Tray:** closing the window keeps the mixer running.

## Install

1. [Download PewPewBoomBoom-Setup.exe](https://github.com/fotinakis/pewpewboomboom/releases/latest/download/PewPewBoomBoom-Setup.exe) and open it.
2. If Windows says it protected your PC, click **More info**, then **Run anyway**. The app isn't signed for Windows.
3. Click **Install**.

It works on 64-bit Windows and needs nothing else installed. When there's a new version, an **Update** button appears in the app.

---

[For maintainers](docs/maintaining.md) · [MIT license](LICENSE)
