# RDP Locker

A secure lock screen for Remote Desktop and local Windows sessions.

<p align="center"><img src="docs/screenshot.png" alt="RDP Locker" width="640"></p>

## Features

- Locks on start and whenever the RDP connection drops.
- Covers all monitors; disables Task Manager and system shortcuts while locked.
- Separate **unlock** and **panic** (exit) passwords, stored as salted PBKDF2 hashes.
- Brute-force delay after repeated wrong passwords.
- Starts at sign-in through Task Scheduler; restarts itself after a crash.

## Download

Get the latest version from **[Releases](https://github.com/mostakim99m/RDP-Locker/releases/latest)**:

| File | Description |
|---|---|
| `RDPLocker-Setup-x.y.z.exe` | Installer — per-user, no admin rights needed |
| `RDPLocker-Portable-x.y.z.zip` | Portable — unzip anywhere and run `RDPLocker.exe` |

Requires Windows 10 or 11 (uses the built-in .NET Framework 4.8). Settings are stored in `%APPDATA%\RDPLocker`.

> Windows SmartScreen may warn on first run because the app is not code-signed: choose **More info › Run anyway**.

## Getting started

1. On first start, create an unlock password and a different panic password.
2. Enable **Start with Windows** from the tray menu.
3. Run once as administrator so the Task Manager lock is applied at every sign-in.

## Building

Run **Actions › Build Windows › Run workflow** to build the installer and portable zip and publish a release (version from `RDPLocker/RDPLocker.csproj`). To build locally, install the .NET SDK and run `build.bat`.

You can also upload a `.zip` of the updated source to the repo root (**Add file › Upload files**): it is unpacked into the repo, built and released automatically. Bump the version first.

---

Developed by **Mostakim Alam**
