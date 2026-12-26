# ADR 4: Equalize inside Windows' audio engine

Status: Accepted

Date: 2026-12-26

## Context

Each channel has its own equalizer, so the sound of every app has to be changed on its way to the output, before Windows mixes the apps together.

There are three places to do that:

* **A virtual sound device.** Apps play into it, and the mixer passes the sound on. It needs a kernel driver. Windows only loads drivers that Microsoft has signed, which takes a paid certificate and a company account. Existing drivers are closed source or can't be shipped with the app. It also adds delay, and no app has sound while the mixer isn't running.
* **Inside each app.** Loading code into other programs is what cheats do, and games ban players for it.
* **Inside Windows' audio engine.** Windows loads sound effects, called audio processing objects, for each stream that is played. They run in Windows' own process, need no driver and add no delay.

An effect on an output handles every sound that is played there. If it crashes, all sound stops for a moment, and if it is slow, sound crackles. It is native code that must never wait or allocate memory while it handles sound, which rules out .NET.

## Decision

* The equalizer is a stream effect in Windows' audio engine.
* It is written in Rust with only the standard library. This is the only part of the app that isn't .NET. Rust rules out most of the memory mistakes that crash native code.
* The plug-in only does sound. It finds out nothing about apps, channels or settings. The app tells it through a small block of shared memory which stream has which gains.
* Windows doesn't tell an effect whose sound it has. The app compares the level that Windows reports for each app with the level that the plug-in measured on each stream, and matches them. The matching is in the core and follows [ADR 1](0001-pure-business-logic.md).
* When the app isn't running, or anything is unclear, sound passes through unchanged.
* The plug-in is optional and is installed from the equalizer panel. That takes an administrator once, and the app itself still installs and runs without one.
* Installing keeps what each output had before, and removing the plug-in puts it back. Uninstalling the app removes the plug-in.
* An output whose driver or maker has its own effects is left alone, and has no equalizer.
* The core sees the equalizer as an interface, so other ways to equalize an output can be added next to this one.

## Consequences

* No driver, no certificate, no added delay, and no code in any other program.
* The mixer stays fully usable without the plug-in.
* Building the app for release needs Rust as well as .NET.
* Installing and removing the plug-in stops all sound for a few seconds.
* Sound that skips the audio engine's effects isn't equalized. That includes programs that take an output for themselves, and sound that an app asks Windows to leave untouched.
* The app and the plug-in are updated separately, so each checks that the other speaks its version.
* Raising the gains can push loud sound into Windows' own limiter.
