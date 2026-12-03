# RDP Locker

A secure lock screen for Windows, made for Remote Desktop (RDP) sessions but just as useful on a local PC. It locks as soon as it starts and whenever the RDP connection drops.

**Download:** https://github.com/mostakim99m/RDP-Locker/releases

## Features

- **Locks at start and on disconnect:** the session is locked when RDP Locker starts, and again the moment the RDP connection is lost (or the session state can't be read).
- **Covers every monitor** and keeps itself on top.
- **Task Manager disabled while locked**, and Win, Alt+Tab, Alt+F4 and Ctrl+Esc are blocked.
- **Two passwords:** the *unlock* password opens the screen; the *panic* password closes RDP Locker completely and restores Task Manager and the keyboard.
- **Brute-force protection:** after 5 wrong passwords it waits 15 seconds.
- **Starts with Windows** at sign-in through a Task Scheduler "At log on" task (falls back to the registry Run key).
- **Tray menu:** Lock Now, Start with Windows, Change Unlock Password, About, Exit (needs the panic password).
- Restarts itself after a crash, and writes a log (`%APPDATA%\RDPLocker\rdplocker.log`).

## How to use

1. Download **RDPLocker-Setup-x.y.z.exe** from Releases and run it (no admin rights needed).
   It runs on the .NET Framework 4.8 that is built into Windows 10/11, so there is nothing else to install.
   Windows SmartScreen may warn because the app is not code-signed: **More info › Run anyway**.
2. On first start, create an **unlock** password and a different **panic** password (at least 6 characters each).
3. Turn on **Start with Windows** from the tray menu.
4. For the Task Manager lock to work, run RDP Locker **as administrator** once (right-click › Run as administrator). The "At log on" startup task then starts it with full rights every time.

**Portable:** unzip **RDPLocker-Portable-x.y.z.zip** anywhere, e.g. `E:\`, and run `E:\RDPLocker\RDPLocker.exe`. Passwords stay in `%APPDATA%\RDPLocker`, so the installed and portable versions share them.

Note: like any app, RDP Locker can't block Ctrl+Alt+Del. If it is force-closed while locked, Task Manager may stay disabled until the next unlock (the uninstaller also restores it).

## Building

- **On GitHub:** Actions › **Build Windows** › **Run workflow**. The Setup .exe and portable zip appear under the run's Artifacts and, with *Publish a Release* ticked, as a Release. Pushing a tag like `v4.0.1` does the same.
  The version comes from `<Version>` in `RDPLocker/RDPLocker.csproj`.
- **On your PC:** install the .NET SDK (`winget install Microsoft.DotNet.SDK.8`) and double-click `build.bat`. It runs the core tests and builds `dist\RDPLocker\RDPLocker.exe`.

Built with C# / .NET Framework 4.8 (WinForms).

## Privacy

- Passwords are stored as salted PBKDF2 hashes in `%APPDATA%\RDPLocker\config.json`, never as plain text. The file is readable only by your account.
- No internet, no account.

## বাংলায় সংক্ষেপে

Remote Desktop বা নিজের পিসির জন্য নিরাপদ লক স্ক্রিন। চালু হলেই আর RDP সংযোগ বিচ্ছিন্ন হলেই লক করে, লক অবস্থায় Task Manager আর শর্টকাট বন্ধ রাখে। **Unlock** পাসওয়ার্ডে খোলে, **Panic** পাসওয়ার্ডে অ্যাপটা পুরো বন্ধ হয়। Task Manager বন্ধ করার জন্য একবার "Run as administrator" দিয়ে চালান। Releases থেকে Setup .exe বা পোর্টেবল zip নামান।

---

Made by **Mostakim Alam**
