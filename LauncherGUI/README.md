# Launcher GUI

A window over the same configuration file `lc` and Big White Dot read (`%AppData%\Launcher\Configurations.yaml`), for finding, previewing, launching and editing entries without editing YAML by hand. Nothing it keeps for itself goes into that file: its window size, view and the web preview setting live in `%LocalAppData%\Launcher\GUI.json`, and fetched web previews in `%LocalAppData%\Launcher\WebPreviews` for a week.

## Using it

- **Find.** Type in the search box: it matches names and targets as `lc --search` does, regular expressions included, and selects the first match. Enter launches it, Down moves into the list, Escape clears the search.
- **Launch.** Launch does what `lc <Name>` does: a program starts (with the arguments typed under the preview), a file or folder is shown in Explorer, a website opens in the browser, a command runs. Open does what `lc --open` does, and Copy target copies what `lc --print` prints. A command saved with "Show output" (`!?` in the file) has its output streamed into the window instead of a console. Double-click or Enter in the list launches too.
- **Preview.** Every entry has a thumbnail in the list and in the thumbnail view (the toggle beside the search box): on Windows the picture Explorer shows - a photo, a video frame, a PDF page, a program's icon - and elsewhere the picture itself for image files. The selected entry's large preview shows a picture whole with its size, a folder's contents as thumbnails, the first lines of a text file, a program's icon, product and version, a website's title, description and preview picture (turn this off under More, Web previews), and for a command the program it runs, where it was found on PATH and the file or folder it opens. A target that does not exist is marked "Not found".
- **Edit.** Name and target are edited below the preview; the preview follows the target as it is typed. Path or address / Command chooses between a plain target and a command (`!` in the file). Save writes the entry's line and nothing else; Revert puts the fields back. New (Ctrl+N) appends an entry where `lc --create` would. The buttons at the bottom move an entry up or down (comments and blank lines stay where they are), duplicate it and delete it. Dropping files, folders or links on the window adds an entry for each, named after it.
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

## Windows specifics

The shell thumbnails come from `IShellItemImageFactory` on a single-threaded apartment thread of the program's own (`Services/WindowsShellThumbnails.cs`), through source-generated COM interop. On other systems the GUI runs, with decoded pictures instead of shell thumbnails and the desktop's opener in place of Explorer.
