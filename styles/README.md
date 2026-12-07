# App styles

Plain CSS layouts, classes and themes for TrakHound Apps. They don't depend on Blazor, so the same files work in a React or plain HTML App.

| Path | What it is |
| --- | --- |
| `th-app.css` | The layouts (`th-dashboard`, `th-sidebar-layout`, `th-kiosk`, `th-operator`), the classes (`th-tile`, `th-value`, `th-table`, `th-button` and the others) and the shop-floor classes (`th-state-tile`, `th-count-target`, `th-timer`, `th-reason-picker`, `th-steps`). Colors come from the `--th-*` variables |
| `themes/<name>/theme.css` | A theme: sets the `--th-*` colors for Light and Dark. `standard` (the Admin interface's colors), `hmi` (mostly gray, color for abnormal states) and `kiosk` (dark and high contrast for wall displays) |

An App gets copies of `th-app.css` and one theme in its `wwwroot/th` folder (ex. `examples/TrakHound.Example.App`). The App template (`dotnet new trakhound.app --layout ... --theme ...`) has its own copies, and copies the chosen theme. On an Instance, every `.css` file in an App's `wwwroot` is linked into its pages, and the debug host does the same. The copies aren't edited: the App's own changes go in its own CSS file (`wwwroot/app.css` in the template). A test checks that the copies in this repository match these files, and that the template's `--theme` choices are the folders in `themes/`.

After changing a file here, copy it to `examples/TrakHound.Example.App/wwwroot/th`, `modules/TrakHound.Agents.App/wwwroot/th` and `templates/TrakHound.DotNet.Templates/content/TrakHound.App.Template/wwwroot/th`. A new theme is a new folder in `themes/`, copied into the template's `wwwroot/th/themes` and added to the `theme` choices in its `.template.config/template.json`.

## Rules

- Put `class="th-app"` on the App's root element.
- Variables are set inside `:where()` (no specificity), so the App's own rules win whichever file loads last. A theme sets them on `:where(.th-app)` and `:where([data-th-mode="dark"] .th-app)`, never on `:root`.
- Every class starts with `th-`.
- `--th-*` names are the contract in `libraries/TrakHound.Blazor.Hosting/Styles/contract.css`. Don't add a variable here without adding it there.
- Change the version in a file's header when the file changes (`TrakHound App styles 0.2.0`, `TrakHound App theme: HMI 0.1.0`). `th theme update` reads it: an App's copy with the same version but different content counts as changed in the App, and isn't replaced.
- A theme's `README.md` starts with its title and a one-paragraph description; the description goes in `index.json`.

## Publishing

The release build runs `th theme pack ./styles --output <dir>` and hosts that folder at `https://www.trakhound.com/app-styles`, where `th theme add`, `list` and `update` read it (the release Builder is in its own repository). The folder has:

| File | What it is |
| --- | --- |
| `index.json` | `styles` (`th-app.css`: `version`, `path`, `sha256`), `themes` (each with `name`, `title`, `description`, `version`, `path`, `sha256`) and `bundle` (the zip's file name) |
| `th-app.css`, `themes/<name>/theme.css` | The files, at the `path` in `index.json` |
| `app-styles-<version>.zip` | Everything, laid out as an App's `wwwroot/th`, for an App that isn't a .NET project |

The class gallery and theme catalog on trakhound.com are built in the website's repository. They read `index.json` and the files next to it, so a new theme or class shows up there when it's published.
