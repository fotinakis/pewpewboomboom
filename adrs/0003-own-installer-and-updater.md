# ADR 3: Install and update with the app's own code

Status: Accepted

Date: 2026-12-23

Supersedes [ADR 2](0002-signed-updates.md).

## Context

Friends install the app from GitHub Releases, and the app can update itself from there. Whatever the updater installs runs on every friend's PC, so it has to be trustworthy, and a failed update must not take the mixer away.

GitHub serves files over HTTPS and can show their hashes. That protects against damaged downloads, but not against someone who gets into the GitHub account: they could replace a file and its hash together.

The ways that come with Windows don't fit. The Microsoft Store reviews every release. MSIX packages outside the Store need a paid certificate that Windows trusts. ClickOnce brings its own prompts and signing. Windows Installer only installs, and building packages for it takes a third-party tool. Third-party installers and updaters are dependencies that the project does without.

## Decision

* The app installs, updates and removes itself, using only .NET and Windows.
* A release is one program that contains .NET. It is the app when it runs from the install folder, and the installer everywhere else. There is no archive to unpack.
* Each release has a small description with its version and the size and SHA-256 hash of the program. It is signed with ECDSA P-256. The app carries the public key and the address of the releases page, both fixed when it is built.
* The app installs for one user, without admin rights, into a folder in the user's profile. It has entries in the Start menu and in Windows' list of installed apps.
* The app looks for updates by itself and when the user asks, but downloads and installs one only when the user clicks. It only offers versions higher than its own, even when an older one is signed.
* The signature, size and hash are checked after the download. Size and hash are checked again through a handle that keeps the file from being changed until the new version is running.
* The old version closes only after the new one has started, has put a verified copy of itself in the install folder and has said that it is ready.
* The new version takes the app's name in a single rename, so that name always belongs to one complete version. The old version is kept under another name until the new one says that it works, and is put back when it doesn't.
* The private key stays on the maintainer's PC, protected by their Windows account, and is never in the repository. A passphrase-protected backup lives elsewhere.
* Releases are built, tested and published by a local command. It uploads to a hidden draft and makes it public once every file is there.

## Consequences

* The project owns this code and has to test it, including what happens when it is interrupted.
* Getting into the GitHub account is not enough to push code to installed copies.
* It is enough to replace the installer that new users download, because nothing on their PC knows the key yet. Windows code signing would cover that, and would also stop the warning that Windows shows for a program it doesn't know.
* Other programs that run as the same user can change the installed app, as they can with any app installed for one user.
* Losing both the key and its backup means friends have to install a new version by hand.
* Every update downloads the whole program.

## Updates

* **2027-01-01:** Newer signed releases found on a scheduled check download and install automatically while showing the progress bar in the window, with no click required. Manual **Check for updates** checks keep offering the clickable **Update** button when a newer release is found. After a failed update rolls back, automatic retrying waits until the next scheduled check while keeping the manual retry button available.
