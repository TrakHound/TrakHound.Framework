# App styles

Plain CSS layouts, classes and themes for TrakHound Apps. They don't depend on Blazor, so the same files work in a React or plain HTML App.

| Path | What it is |
| --- | --- |
| `th-app.css` | The layouts (`th-dashboard`, `th-sidebar-layout`, `th-kiosk`, `th-operator`), the classes (`th-tile`, `th-value`, `th-table`, `th-button` and the others) and the shop-floor classes (`th-state-tile`, `th-count-target`, `th-timer`, `th-reason-picker`, `th-steps`). Colors come from the `--th-*` variables |
| `themes/<name>/theme.css` | A theme: sets the `--th-*` colors for Light and Dark. `standard` (the Admin interface's colors), `hmi` (mostly gray, color for abnormal states) and `kiosk` (dark and high contrast for wall displays) |

An App gets copies of `th-app.css` and one theme in its `wwwroot/th` folder (ex. `examples/TrakHound.Example.App`). The App template (`dotnet new trakhound.app --layout ... --theme ...`) has its own copies, and copies the chosen theme. On an Instance, every `.css` file in an App's `wwwroot` is linked into its pages, and the debug host does the same. The copies aren't edited: the App's own changes go in its own CSS file (`wwwroot/app.css` in the template). A test checks that the copies in this repository match these files, and that the template's `--theme` choices are the folders in `themes/`.

After changing a file here, copy it to `examples/TrakHound.Example.App/wwwroot/th` and `templates/TrakHound.DotNet.Templates/content/TrakHound.App.Template/wwwroot/th`. A new theme is a new folder in `themes/`, copied into the template's `wwwroot/th/themes` and added to the `theme` choices in its `.template.config/template.json`.

## Rules

- Put `class="th-app"` on the App's root element.
- Variables are set inside `:where()` (no specificity), so the App's own rules win whichever file loads last. A theme sets them on `:where(.th-app)` and `:where([data-th-mode="dark"] .th-app)`, never on `:root`.
- Every class starts with `th-`.
- `--th-*` names are the contract in `libraries/TrakHound.Blazor.Hosting/Styles/contract.css`. Don't add a variable here without adding it there.
- Change the version in a file's header when the file changes.
