# ADR 4: Per-channel EQ with a native Rust APO

Status: Accepted

Date: 2027-01-02

## Context

The app needs zero-latency per-channel EQ for render channels (`Master`, `Game`, `Chat` and `Aux`), with simple quick-tilt controls, static game presets (Overwatch, Battlefield, Chat, Warm and Off), and automatic preset switching when a recognized game is running. Microphone EQ is intentionally out of scope.

Two approaches were measured on Windows 11:

* A per-stream Windows Audio Processing Object (SFX APO) added no measurable latency (31.32 ms with or without it), matched requested curves within 0.03 dB across simultaneous apps, recognized new streams in about 0.4 s, and passed audio straight through when the mixer closed or crashed.
* A WASAPI loopback copy engine added 16 to 28 ms (whole spare output) or 61 ms (per-app loopback), suffered clock-drift silence gaps on some headsets, and risked leaving apps nearly muted after a crash.

Because the APO runs inside Windows' real-time `audiodg.exe` process, a crash or lock in it stops system audio until the audio service restarts. It therefore needs native code, strict real-time discipline, and memory safety.

## Decision

* Pure EQ models, biquad math, static presets, quick tilt, auto-headroom preamp calculation, and per-game preset resolution live in `PewPewBoomBoom.Core` with no Windows or UI dependencies ([ADR 1](0001-pure-business-logic.md)).
* EQ curves are strictly static. Coefficients change only when the user edits a control or when a recognized game starts or stops—never dynamically in response to in-game audio.
* Real-time audio processing lives in a small native Rust x64 COM DLL (`PewPewBoomBoom.Apo.dll`) linked with Visual Studio Build Tools. On the audio processing path it allocates no memory, takes no locks, handles multichannel float32 PCM, ramps coefficient changes smoothly, and fails open to untouched pass-through audio if the mixer heartbeat goes stale.
* The main app remains `asInvoker` ([ADR 3](0003-own-installer-and-updater.md)). Enabling EQ shows an in-app confirmation dialog (`Continue` / `Cancel`) before launching a single one-time UAC prompt that registers the APO COM class and chains it alongside existing `FXProperties` on all compatible render endpoints Windows knows about. Original registry values are backed up so disabling EQ or uninstalling restores them cleanly.
* No kernel driver or virtual audio device is added. A WASAPI copy engine remains deferred unless a separate stream mix is needed later.

## Consequences

* Building releases adds Rust and Visual Studio Build Tools alongside .NET.
* An unsigned APO may bypass or fail on DRM-protected media; that requires explicit testing on real hardware.
* Brand-new render devices plugged in after initial setup need an opt-in click (using the same confirmation dialog) to attach EQ rather than keeping a privileged background service running.
* Disabling EQ or uninstalling restores every endpoint's original `FXProperties` state.
* Automatic stream-to-app matching relies on correlating APO stream levels with Core Audio session peaks, which is undocumented Windows behavior and needs regression testing across Windows updates.
