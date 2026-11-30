# App styles

Plain CSS layouts, classes and themes for TrakHound Apps. They don't depend on Blazor, so the same files work in a React or plain HTML App.

| Path | What it is |
| --- | --- |
| `th-app.css` | The layouts (`th-dashboard`, `th-sidebar-layout`) and classes (`th-tile`, `th-value`, `th-table`, `th-button` and the others). Colors come from the `--th-*` variables |
| `themes/<name>/theme.css` | A theme: sets the `--th-*` colors for Light and Dark |

An App gets copies of `th-app.css` and one theme in its `wwwroot/th` folder (ex. `examples/TrakHound.Example.App`). On an Instance, every `.css` file in an App's `wwwroot` is linked into its pages, and the debug host does the same. The copies aren't edited: the App's own changes go in its own CSS file. A test checks that the copies in this repository match these files.

## Rules

- Put `class="th-app"` on the App's root element.
- Variables are set inside `:where()` (no specificity), so the App's own rules win whichever file loads last. A theme sets them on `:where(.th-app)` and `:where([data-th-mode="dark"] .th-app)`, never on `:root`.
- Every class starts with `th-`.
- `--th-*` names are the contract in `libraries/TrakHound.Blazor.Hosting/Styles/contract.css`. Don't add a variable here without adding it there.
- Change the version in a file's header when the file changes.
