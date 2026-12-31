# Planlayıcı

Your week and your to-do list, side by side, on your own computer. Free and open source, for Windows and Mac, in Turkish and English.

[Website](https://emin-cool.github.io/planlayici/) · [Türkçe](README.tr.md)

![The calendar and task list sitting on the Windows desktop](docs/goruntuler/desktop-en.png)

## Download

| | File | Requires |
|---|---|---|
| Windows | [Planlayici-Windows.exe](https://github.com/emin-cool/planlayici/releases/latest/download/Planlayici-Windows.exe) | Windows 11, 64-bit |
| Mac with Apple chip | [Planlayici-Mac-Apple-Silicon.dmg](https://github.com/emin-cool/planlayici/releases/latest/download/Planlayici-Mac-Apple-Silicon.dmg) | macOS 14 or later |
| Mac with Intel chip | [Planlayici-Mac-Intel.dmg](https://github.com/emin-cool/planlayici/releases/latest/download/Planlayici-Mac-Intel.dmg) | macOS 14 or later |

The files are not signed with a paid developer certificate, so your computer asks before the first launch:

- **Windows:** in the SmartScreen window choose **More info**, then **Run anyway**.
- **Mac:** drag the app to Applications and open it once. Then go to **System Settings → Privacy & Security** and choose **Open Anyway**.

You can check a download against `SHA256SUMS.txt` on the [release page](https://github.com/emin-cool/planlayici/releases/latest), or build it yourself.

The Mac version is new and is marked beta. It has everything below except the desktop panel, which is Windows only.

## What it does

- **On your desktop (Windows).** The week and today's tasks sit on the wallpaper, under your windows. Lock it and clicks pass through; press Ctrl+Alt+C to edit.
- **One line to add.** Type `friday 6pm-8pm dinner` or `yarın 15:00 diş hekimi`. You see what will be added before you save.
- **Tasks that get a time slot.** Give a task an hour in the calendar. The two stay linked. Tasks can repeat.
- **Day, week and month.** Drag to move, pull an edge to change the length, search, repeat events, get reminders. Name the eight colours and see where your week went in the weekly summary.
- **Google Calendar and Google Tasks, if you want them.** Two-way sync, optional, with as many of your calendars as you choose. It currently needs [your own Google client file](docs/GOOGLE-BAGLAMA.md) (guide in Turkish).
- **Your data stays yours.** One file on your computer, a daily backup kept for 14 days, `.ics` import and export.
- Five themes, a see-through glass panel for the desktop, a private mode that hides names, and undo for every change.

![Tasks with subtasks, priority and due date](docs/goruntuler/tasks-en.png)

## Privacy

There is no account, no server and no tracking. The app goes online only when you:

- connect Google: it talks to Google directly from your computer. Permissions are encrypted with Windows DPAPI or a key in the macOS Keychain.
- press **Check for updates**, or turn on the daily check: it reads the latest version number from GitHub. If you choose to update on Windows, it downloads the installer from there.

Unexpected errors are written to a log file on your computer. The file is never sent.

Read the full [privacy policy](https://emin-cool.github.io/planlayici/privacy/).

## Code signing policy

Releases are not signed yet. We plan to use free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

- **Committers and reviewers:** [emin-cool](https://github.com/emin-cool)
- **Approvers:** [emin-cool](https://github.com/emin-cool)
- **Builds:** GitHub Actions builds every release from a version tag, using [release.yml](.github/workflows/release.yml). Pull requests from other people are reviewed before they are merged, and each release needs an approver before it is signed.
- **Privacy:** this program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. See the [privacy policy](https://emin-cool.github.io/planlayici/privacy/) for the Google and GitHub connections you can choose to use.
- **Uninstall:** Windows Settings → Apps → Installed apps → Planlayıcı. On a Mac, move the app to the Bin. Your records stay until you delete them.

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
dotnet run --project src/Planlayici.App -- --demo     # Windows
dotnet run --project src/Planlayici.Mac -- --demo     # Mac
dotnet test                                           # Windows
dotnet test tests/Planlayici.Mac.Tests                # Mac
```

`--demo` opens a sample week in a separate file and leaves your own records alone.

| Folder | Contents |
|---|---|
| `src/Planlayici.Core` | Records, repeats, sync, backup. No interface code. |
| `src/Planlayici.ViewModels` | Screen logic shared by both apps |
| `src/Planlayici.App` | Windows app (WPF) |
| `src/Planlayici.Mac` | Mac app (Avalonia) |

Contributions are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md). Licensed under [MIT](LICENSE).
