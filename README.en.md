# AirSlip · 浮笺

[简体中文](README.md) | English

A lightweight, quiet, zero-install desktop sticky notes app for Windows (single `.exe` around 400 KB) featuring **Quick Capture (`Ctrl + Alt + N`)**, **Pin Clipboard Images (`Ctrl + Alt + V`)**, **transparent click-through mode with iOS-style depth micro-scale hover fade**, **built-in countdown / Pomodoro / stopwatch timers**, **recurring reminders**, **history snapshots & cloud-sync support**, and **live Simplified Chinese / English switching**.

> **Data & Privacy**: Data is stored locally by default. If you choose a cloud-sync folder, notes and archives are synced by your cloud client. The app itself performs no network uploads.

---

## Screenshots

![Desktop Sticky Notes & Reminder Cards Preview](docs/screenshots/preview-main.png)

![Transparent Click-Through Mode & Light/Dark Adaptation](docs/screenshots/preview-overlay.png)

---

## Download

Grab the latest `StickyNotes-Windows.zip` (containing `StickyNotes.exe` and both English / Chinese manuals) from **[GitHub Releases](https://github.com/Zedone666/AirSlip/releases)**, unzip anywhere, and double-click to run—no installation required.

- **`v3.0.0-beta.1`** (Latest Beta Release, [Releases](https://github.com/Zedone666/AirSlip/releases) / Tag `v3.0.0-beta.1`)
  Rebranded as **AirSlip**, adding **`Ctrl + Alt + N` Quick Capture** (live local time parsing + focus return) and **`Ctrl + Alt + V` Pin Clipboard Image** (borderless rounded image float with wheel zoom, click-through 96% depth fade, history restore, and external `images/` storage); also adds instant foreground surfacing on relaunch (auto-restoring the most recently closed note if all were closed, with a Settings toggle for exiting transparent mode on reopen) and left-click tray access to History.
- **`v2.11b`** (Latest Stable, [Releases](https://github.com/Zedone666/AirSlip/releases) / Tag `v2.11b`)
  Builds on `v2.11` with iOS-style critically damped spring motion: hovering over a click-through note softly scales it to `96%` depth and fades it out, then floats back to `100%` over `420ms` when your cursor leaves; reminder toast cards enter and dismiss with a gentle vertical slide + fade.
- **`v2.11.0.0`** (Tag `v2.11.0.0`)
  Full Simplified Chinese / English bilingual edition without depth micro-scale motion.

---

## Key Features

- **Zero-Install Single Executable**: Runs directly on Windows built-in .NET Framework 4.8.1—unzip and launch `StickyNotes.exe`.
- **Clean Task Management**:
  - 6 pastel note colors (Yellow, Peach, Green, Mint, Lavender, Pink), custom fonts, draggable width resizing;
  - Notes **auto-grow** as you add tasks and automatically switch to smooth scrolling once reaching your screen's work-area height limit;
  - Drag handle & `Alt + Up / Down` reordering, optional note titles, double-click header collapse strip, "Move Completed to Bottom", "Clear Completed Tasks" with 6-second Undo + `Ctrl + Z`, and "Copy as Markdown Checklist".
- **Transparent Click-Through & Adaptive Contrast**:
  - **The note body is click-through** (clicks and scrolling pass to the window underneath), while **the top-right exit arrow (`→`) remains clickable**. Exit transparent mode first before opening a note's right-click menu (including opacity adjustment).
  - Stays crisp in its original pastel color while idle (`34%` / `55%` / `75%` Default / `88%`—**higher percentage means more opaque**); fades smoothly to `96%` depth on mouse hover and dynamically adapts between light backgrounds and dark apps (soft light text + silver rounded border).
- **Built-In Timer Bar**:
  - Provides **Start / Pause** and **Reset** buttons for Countdown, Pomodoro (25+5 min cycle), and Stopwatch;
  - Selecting a countdown preset (`5 / 15 / 25 / 45 min`) only sets the duration—click **Start** to begin; remaining time mirrors to the transparent note every second.
- **Scheduled Reminders & Focus-Free Toast**:
  - Once, Daily, Weekdays (Mon–Fri), or Weekly schedules; rounded notification card follows Windows Light/Dark theme without stealing focus, with **Got it**, **Snooze 5m**, and **Mark Done**.
  - **Tasks do not trigger reminders while checked/completed**, while their reminder schedule stays saved; unchecking a task allows eligible reminders to trigger again.
  - Clicking **Snooze 5m** on a repeating reminder applies only during the current app session—exiting the app does not replay that one-off snooze later, while the regular repeat schedule stays intact. Regular reminders missed within the past 24 hours are caught up once on next launch.

---

## Note Lifecycle, Tray Controls & Backups

### Minimize vs. Close ("×") vs. Delete Note

| Action | Visibility | Built-In Timer | Task Reminders | How to Restore |
| :--- | :--- | :--- | :--- | :--- |
| **Minimize (`—`)** | Hidden | Keeps running | Keeps running | Relaunch `StickyNotes.exe` or Tray -> **Show All** |
| **Close (`×`)** | Moved to Closed Notes | Paused | Keeps running | Left-click tray icon (**History & Snapshots -> Closed Notes**) or Tray -> **Reopen Closed Notes** (also auto-restores the last closed note on relaunch when all are closed) |
| **Right-click -> Delete Note** | Removed from list | Stopped | Removed | Auto-archived before deletion; recover from **History & Snapshots -> Snapshots** |

> **Tray & Relaunch Tips**: Left-click the tray icon to open **History & Snapshots** directly; right-click for **Show All**, **Hide All**, **Reopen Closed Notes**, **Archive Now**, and **Import Notes...**. Relaunching `StickyNotes.exe` immediately pops active notes to the front (or restores the most recently closed note if all were closed, exiting transparent mode by default—configurable in Settings).

### Archives, Backups & Import

- **Instant Archive**: Both the tray menu and the bottom bar of **History & Snapshots** include **Archive Now**, alongside **Open Folder** and **Refresh** in History.
- **Snapshot Restore Prompt**: **Restore as New Note / Overwrite Current** only prompts when a note with the same ID already exists in your current list (choosing Overwrite archives current data first).
- **Default Data Folder & Backup**: `%LOCALAPPDATA%\DesktopStickyNotes`. Open it via **Settings -> Open Folder** to back up `notes.json` and the `history` directory.
- **Import Legacy Notes**: Use **Tray menu -> Import Notes...** to import `.json` note backups or cloud-sync conflict copies. Identical notes are skipped, while edited notes with the same ID are imported as a separate copy.

---

## Shortcuts & Troubleshooting

- **`Ctrl + Alt + N`**: Pop the **Quick Capture** bar anywhere; supports live natural-time parsing (`tomorrow 9am send email`, `in 20m check build`, `daily 08:30 review`), writes directly to your selected note, and restores focus to your previous window.
- **`Ctrl + Alt + V`**: Pin your clipboard screenshot (`Pin Image`), or press `Ctrl + V` over a note; scroll wheel zooms cleanly, double-click resets to `100%`, and transparent mode applies 96% depth fade.
- **`Ctrl + Alt + P`**: Toggle transparent mode across all notes. Each global hotkey can be customized, disabled, or reset to default in **Settings** (custom shortcuts must include at least one of `Ctrl`, `Alt`, or `Shift`).
- **`Enter` / `Shift + Enter`**: Finish editing a task / insert a newline inside a task.
- **`Alt + Up / Down`**: Move the active task up or down.
- **`Ctrl + Z`**: Undo the last task deletion or batch cleanup.
- **Troubleshooting**: Open diagnostic logs anytime via **Settings -> Crash Logs**.

Full manuals in repo: [UserGuide.txt](UserGuide.txt) | [使用说明.txt](使用说明.txt)

---

## Building from Source & Verification

Requires Windows 10/11 with built-in .NET Framework 4.x `csc.exe` (strictly C# 5.0 syntax).

```powershell
# Build StickyNotes.exe and StickyNotes-Windows.zip
powershell -NoProfile -ExecutionPolicy Bypass -File ".\build.ps1" -Package

# Run end-to-end automated self-verification
Start-Process -FilePath ".\StickyNotes.exe" -ArgumentList "--verify","verify_report.txt" -Wait -PassThru
Get-Content ".\verify_report.txt"
```

---

## License

Licensed under the [MIT License](LICENSE).
