# ADR 2: Install only updates signed with a private release key

Status: Superseded by [ADR 3](0003-own-installer-and-updater.md)

Date: 2026-12-23

## Context

Friends install the app from GitHub Releases, and the app can update itself from there. Whatever the updater installs runs on every friend's PC.

GitHub serves files over HTTPS and can show their hashes. That protects against damaged downloads, but not against someone who gets into the GitHub account: they could replace a file and its hash together.

A running Windows program can't replace itself. Swapping versions safely needs a helper outside the app.

## Decision

* [Velopack](https://velopack.io) builds the installer and swaps versions. It doesn't choose what to install.
* Each release has a small description with its version and the size and SHA-256 hash of its package. It is signed with ECDSA P-256. The app carries the public key and the address of the releases page, both fixed when it is built.
* The app checks the signature before it offers an update, and the size and hash before the package reaches Velopack. Anything that fails is deleted, and the installed version stays.
* The app only offers versions higher than its own, even when an older one is signed.
* The app looks for updates by itself, but downloads and installs one only when the user clicks.
* The private key stays on the maintainer's PC, protected by their Windows account, and is never in the repository. A passphrase-protected backup lives elsewhere.
* Releases are built, tested and published by a local command. It uploads to a hidden draft and makes it public once every file is there.

## Consequences

* Getting into the GitHub account is not enough to push code to installed copies.
* It is enough to replace the installer that new users download, because nothing on their PC knows the key yet. Windows code signing would cover that.
* Losing both the key and its backup means friends have to install a new version by hand.
* Every update downloads the whole package. Smaller partial updates would have to be verified separately.
