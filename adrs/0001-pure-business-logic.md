# ADR 1: Keep business logic in pure service objects

Status: Accepted

Date: 2026-12-23

## Context

The app decides which device each channel uses, how loud each app is, and when to correct Windows. Those decisions have many cases: devices appear and disappear, headsets switch off, names repeat, and other programs change the same settings.

Windows audio, USB devices and the UI framework are slow, stateful and hard to reproduce in a test. Logic mixed into them can only be checked by hand, on a PC with the right hardware.

## Decision

Business logic lives in a core library of small service objects.

* The core has no dependency on Windows, the UI framework or any vendor. It targets plain .NET, so the compiler enforces this.
* Each service has one job and is as pure as it can be: it takes plain data and returns plain data. Time and other outside inputs are passed in.
* Deciding is separate from doing. The core compares a snapshot of Windows with the user's settings and works out what should change. Adapters carry it out.
* The core defines the interfaces it needs. Windows audio, settings storage and vendor add-ons implement them.
* The UI shows an immutable view of the mixer and sends user actions to the core. It makes no audio decisions.
* Vendor features report generic facts about a device, such as whether it is switched on. The core knows no vendor by name.

## Consequences

* Most behavior is covered by fast, narrow unit tests that need no sound hardware.
* Adapters stay thin. They are checked with separate tests on a real PC.
* Replacing the UI framework, or adding another headset brand, doesn't touch the core.
* Data is copied between layers, which costs a little extra code.
