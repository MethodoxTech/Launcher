# Launcher GUI

A window over the same configuration file `lc` and Big White Dot read (`%AppData%\Launcher\Configurations.yaml`), for finding, previewing, launching and editing entries without editing YAML by hand. Nothing it keeps for itself goes into that file: its window size, view, settings and the pictures chosen for shortcuts live in `%LocalAppData%\Launcher\GUI.json`, and fetched web previews in `%LocalAppData%\Launcher\WebPreviews` for a week.

## Using it

- **Find.** Type in the search box: it matches names and targets as `lc --search` does, regular expressions included, and selects the first match. Enter launches it, Down moves into the list, Escape clears the search.
- **Launch.** Launch does what `lc <Name>` does: a program starts (with the arguments typed under the preview), a file or folder is shown in Explorer, a website opens in the browser, a command runs. Open does what `lc --open` does, and Copy target copies what `lc --print` prints. A command saved with "Show output" (`!?` in the file) has its output streamed into the window instead of a console. Double-click or Enter in the list launches too.
- **Preview.** Every entry has a thumbnail in the list and in the thumbnail view (the toggle beside the search box): on Windows the picture Explorer shows - a photo, a video frame, a PDF page, a program's icon - and elsewhere the picture itself for image files. The selected entry's large preview shows a picture whole with its size, a folder's contents as thumbnails, the first lines of a text file, a program's icon, product and version, a website's title, description and preview picture (turn this off in Settings, Web previews), and for a command the program it runs, where it was found on PATH and the file or folder it opens. A target that does not exist is marked "Not found".
- **Edit.** Name and target are edited below the preview; the preview follows the target as it is typed. Path or address / Command chooses between a plain target and a command (`!` in the file). Save writes the entry's line and nothing else; Revert puts the fields back. New (Ctrl+N) appends an entry where `lc --create` would. The buttons at the bottom move an entry up or down (comments and blank lines stay where they are), choose a picture of your own for it, duplicate it and delete it. Dropping files, folders or links on the window adds an entry for each, named after it.
- **Pictures of your own.** The picture button under an entry chooses any picture file to stand for it in the list and the thumbnails, in place of its own; "Use its own picture" goes back. The choice is the GUI's, kept in GUI.json by shortcut name: it follows a rename or a duplicate made in the GUI and is forgotten when the entry is deleted there, while a rename made with `lc` or a text editor leaves it behind.
- **Settings.** More, Settings (Ctrl+,) opens them; each change shows at once and is kept. Appearance: theme (System, Light, Dark), accent colour (nine swatches or any #RRGGBB), density (Comfortable or Compact rows and controls) and zoom (90 to 130%). Shortcuts: whether the list shows targets under names, thumbnail size, order (as in the file, or by name - only the window's order; moving up and down is hidden then), web previews. Behaviour: stay, minimize or close after launching (a command whose output is shown keeps the window open), whether deleting asks first, and keeping the window on top.
- **Problems.** A name lc cannot use - empty, starting with `-` or `#`, containing `:`, or already taken - is refused beside the field. A line in the file that is not "name: target", or a name defined twice, is shown in a bar above the list with a button to open the file in the text editor (as `lc --edit`).
- **Shared file.** Every change re-reads the file first and writes it through a temporary file, so `lc --create` or a text editor saving at the same time is never overwritten or half-read. A change made elsewhere appears in the window by itself; unsaved edits in the window are kept when it does.

`LauncherGUI --configuration <file>` opens another configuration file, for trying it on a copy. `lc --gui` opens it from the command line, and Big White Dot opens it on double-click or from "Manage shortcuts".

## Building and testing

```
dotnet run --project LauncherGUI
dotnet test UnitTests/LauncherUnitTests
dotnet test UnitTests/LauncherGUITests
```

LauncherGUITests drives the real window headlessly over a scratch configuration file and real targets (pictures, a folder, a text file, a command), and saves what it showed to `%TEMP%/launcher-gui-screenshots` (or `LAUNCHER_GUI_SCREENSHOTS`) for review; those pictures are output, not source.

## Theme

The GUI does not use Avalonia's Fluent or Simple theme. `Themes/Controls.axaml` gives every control it shows a control theme of its own, `Themes/Palette.axaml` holds the light and dark colours, and `Services/Appearance.cs` derives the accent's shades (hover, pressed, selection tint, readable text on either background) and the density's sizes at run time, so a change in Settings reaches every open window through dynamic resources. A control not listed there has no template and draws nothing, so a new kind of control needs its theme added first.

## Windows specifics

The shell thumbnails come from `IShellItemImageFactory` on a single-threaded apartment thread of the program's own (`Services/WindowsShellThumbnails.cs`), through source-generated COM interop. On other systems the GUI runs, with decoded pictures instead of shell thumbnails and the desktop's opener in place of Explorer.
