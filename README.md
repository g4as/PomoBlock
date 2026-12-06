# PomoBlock

A Pomodoro timer for Windows, for people who forget to take breaks. When the work period ends (**20 minutes** by default), the screen is covered by a black lock screen for **1 minute**. During that minute you only see a countdown: the keyboard and mouse don't work, and the app can't be closed.

## Features

- Adjustable work and lock durations (default 20 min / 60 s)
- Lock screen: full screen, black background, large countdown, on **every monitor**
- During the lock:
  - All keys and mouse input are blocked (including Alt+Tab, Alt+F4, the Windows key, Ctrl+Esc and Ctrl+Shift+Esc)
  - Task Manager is closed and can't be opened
  - The *Lock*, *Sign out*, *Change a password* and *Task Manager* options in the Ctrl+Alt+Del menu are hidden
- A notification 30 seconds before the lock, so you can save your work
- The next round starts automatically after the lock (can be turned off)
- A single `.exe` with no installer and no extra runtime (the .NET Framework 4 that ships with Windows is enough)

## Usage

1. Download `PomoBlock.exe` from the [Releases](../../releases) page, or build it yourself (see below).
2. Run it. Windows asks for administrator permission (UAC). If you allow it, the Task Manager and Ctrl+Alt+Del protections are turned on too. If you don't, the app still works, just without those two protections.
3. Press **Start**.

There is a test mode for trying it out: 5 seconds of work, then a 10-second lock.

```powershell
.\bin\PomoBlock.exe --test
```

## Building

No Visual Studio or .NET SDK needed:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Output: `bin\PomoBlock.exe`

## Safety nets

So that a bug can never leave your computer locked:

- A timer that is independent of the countdown unlocks the screen at most 5 seconds after the lock should end. If the UI is frozen, the process kills itself 10 seconds after that.
- The original values of the registry settings it changes are backed up under `HKCU\Software\PomoBlock\PolicyBackup` and restored exactly when the lock ends.
- If the app crashes during a lock (or the computer shuts down), the settings are restored the next time PomoBlock starts. Until then Task Manager stays disabled; opening and closing PomoBlock once fixes it.

## Limitations (to be honest)

Some things can't be blocked by a regular Windows app:

- **Ctrl+Alt+Del** is handled by Windows itself and no app can block it. PomoBlock hides most options in that menu, but the menu still opens and the **power button** in the bottom-right corner (restart/shut down) remains.
- The computer's physical **power button**.
- Without administrator permission, the Task Manager protection doesn't work.

So the only way out of that minute is to restart the computer, which probably takes longer than a minute. 🙂

## License

[MIT](LICENSE)
