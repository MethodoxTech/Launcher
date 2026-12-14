# Launcher & Big White Dot (Unified Versioning)

Think of this as a self-contained version of Rainmeter gadget designed just for launching stuff.
This is way faster and non-intrusive than Rainmeter when added to `PATH`.
You can also think of it as an extended version of "task bar".

* Open exe with arguments
* Open file/folder location
* Open website

Three programs share one configuration file (`%AppData%\Launcher\Configurations.yaml`):

| Program | |
| --- | --- |
| `lc` (Launcher) | The command line: `lc <Name> [<Arguments>...]`. |
| `LauncherGUI` (Launcher GUI) | A window to search, preview, launch and edit the same entries, with thumbnails. See [LauncherGUI/README.md](LauncherGUI/README.md). |
| `BigWhiteDot` | A floating dot whose menu lists the entries. |

On Windows, the Methodox Installer for all three is built by Parcel NExT's `Automation/Launcher/BuildLauncherInstaller.ps1`: it installs them per user, puts `lc` on PATH and adds Start menu shortcuts.

## Setup

You need to make sure you have default text editor for .yaml file, otherwise you might encounter "Application Not Found" error on Windows.
For using with Visual Studio Code, you probably want to expose `%UserProfile%\AppData\Local\Programs\Microsoft VS Code` instead of `%UserProfile%\AppData\Local\Programs\Microsoft VS Code\bin` which is the default (the latter contains cmd scripts instead of actual executables which will be an issue when Launcher tries to launch the process).

## TODO

Setup:

- [ ] Support comments on link items (not urgent).
- [ ] Support in-place arguments on link items (aka. so we don't always need to take from CLI use) (not urgent); This is non-trivial architectural change and may complicate code.
- [ ] (CLI) Add simple `--interactive/-i` mode which allows picking targets interactively. Occassionally useful when we are lazy. It should be a TUI-like interface. (The GUI side is Launcher GUI: type to filter, Enter to launch.)
- [x] Add unit test to test parsing of various file paths

Publication:

- [ ] Platform safeguard: (LC) launch with default, (BWD) Alt+Tab

# Publishing

Use `PowerShell/Publish.ps1` script.

## Version Changelog

The versioning applies to both BWD and Launcher program.

* v0.1.0: Functional release.
* v0.1.1: Add `--print`.
* v0.1.2: Add `--edit` as alias to `--config`; Provides `-` type shortcuts to long `--` type command names.
* v0.1.3: Add `--open`.
* v0.1.4: Surpport verbatim paths.
* v0.1.5: Add `--create` command; Remove `--config`, use `--edit` instead.
* v0.1.6: Fix issue with parsing folder paths with spaces when opening from explorer.
* v0.1.7: Create Big White Dot; Refactor core.
* v0.1.8: (BWD) Hide from Alt+Tab on Windows; Fix background.
* v0.1.9: Use a default working directory when launching exe directly.
* v0.2.0: Upgrade to .Net 10.
* v0.3.0: Add Launcher GUI (search, thumbnails and previews, editing that keeps the file's comments and order, drag and drop); `lc --create` updates an existing entry instead of appending a second one, and `lc --gui` opens Launcher GUI; a line that is not "name: target" or a name defined twice is reported instead of stopping `lc`, and the first definition is used; a quoted target loses only its own pair of quotes, so a command's last quoted argument keeps its closing quote; (BWD) double-click and "Manage shortcuts" open Launcher GUI when it is installed beside it.
* v0.4.0: (GUI) Launcher GUI draws itself with its own theme in place of Avalonia's Fluent theme, in light, dark or the system's choice, with an accent colour of your own; a Settings window (Ctrl+,) for theme, accent, density, zoom, targets under names, thumbnail size, name order, web previews, what happens after launching, asking before deleting and keeping on top; a picture of your own for any shortcut, kept by the GUI rather than in lc's file.
* v0.4.1: (GUI) A website whose icon is written into the page itself is previewed instead of showing an error; a program's preview shows its maker whole, under a slightly smaller icon.
* v0.4.2: Launcher GUI and Big White Dot are native programs, as `lc` already was, so they no longer bring a copy of .NET with them: the installer is smaller and both open sooner.

## Dated Notes

### 20240111

This is an inspirational quick-shot implementation of a specific idea - and it works very well! So far it's been very helpful and I can confirm that this kind of manual configuration based on workload (even though we could, we don't need to sync the configurations cross different work stations) is workload-specific, and easy to use.
