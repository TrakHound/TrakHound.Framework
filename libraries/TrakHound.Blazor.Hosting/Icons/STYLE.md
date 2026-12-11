# TrakHound Icons: style guide

These rules keep every icon looking like part of one set: the ones drawn now for the Admin interface and the industrial ones drawn later.

## Grid

- Every icon is drawn on a **24 × 24** grid (`viewBox="0 0 24 24"`).
- The **live area** is 2 to 22 (20 units). An icon touches at least two opposite edges of it, so icons look the same size. Points of a shape (an arrow's tip, a triangle's corners) may reach 1 to 23.
- Coordinates are whole or half units, so edges land on pixels at 24px and on half pixels at 16px and 20px.

## Weight

- **Lines are 2.5 units wide.** At the size the Admin interface shows icons (about 19px) that's 2px, close to Font Awesome Sharp Solid.
- **Gaps are 1.5 units.** That's the space between two parts of an icon (a head and shoulders), and the width of a line cut into a filled shape. Cut-out shapes (a check in a circle, a keyhole) use the line width, 2.5.
- Nothing finer than 1.5 units: at 16px it's 1px, the least that still shows.

## Corners and ends

- **Sharp.** Lines end square (`butt`), joins are mitered, and rectangles have square corners. This is the main difference from Material and Phosphor, and the reason for the set.
- **Curves only where the object is round:** circles, heads and shoulders, arcs, shackles. A round object stays round, but where its line ends, the end is square.

## Filled and outline

- **Filled is the main style.** Most of the interface uses it. A shape that's filled in the filled style is drawn as a 2.5 line in the outline style, with the same outer edge.
- Icons that are only lines (plus, x, check, arrows, chevrons) are the same in both styles.
- Details inside a filled shape (a check, a clock's hands, a trash can's slots) are **cut out**, not drawn on top, so the icon works in one color.

## Shared parts

Icons that show the same object use the same part, so they read as a family:

| Part | Shape |
| --- | --- |
| Circle badge | Circle r10 at 12,12 (check, info, clock, error) |
| Document | 4,2 to 20,22, corner folded 5.5 units (file, file-lines, file-code) |
| Person | Head r4.75 at 12,6.75; shoulders 3 to 21, 13 to 22, corner radius 5 |
| Folder | 2,4 to 22,20, tab 7.5 wide |
| Arrow head | 7 units back, 90° |

## Sources and build

- A source is a plain SVG: filled shapes, and lines drawn as strokes (`stroke-width="2.5"`).
- An element with `class="cut"` is cut out of everything drawn before it. A cut with a `stroke-width` and `fill` cuts its shape plus a margin (used to separate a front person from the one behind).
- `build/font.py` turns strokes and cuts into one filled outline per icon, which is what fonts need. It writes the font and its stylesheet to `wwwroot/css/trakhound-icons` (in git, so builds don't need Python) and one SVG per icon to `dist/svg`. It needs `pip install picosvg skia-pathops fonttools brotli`.
- `build/sheet.py` writes `dist/sheet.html`: every icon large with its name, and all of them at the size the Admin interface uses. Look at a new icon there before using it.
- Each icon keeps its codepoint in `codepoints.txt` for good, so a page or a saved screen that uses an icon keeps working. A new icon gets the next codepoint.

## Names

- Lowercase words joined by hyphens, naming the object, not the action it's used for: `trash`, not `delete`; `gear`, not `settings`.
- A modifier follows the object: `file-lines`, `circle-check`, `user-plus`.
- Once published, a name never changes.
