# Writes dist/sheet.html: every built icon large with its name, and all of them at the Admin interface's size
from pathlib import Path
root = Path(__file__).resolve().parent.parent
icons = sorted((root / "dist" / "svg").glob("*.svg"))
big = "".join(f'<figure><span class="i" style="width:44px;height:44px">{p.read_text()}</span><figcaption>{p.stem}</figcaption></figure>' for p in icons)
small = "".join(f'<span class="i" style="width:19px;height:19px" title="{p.stem}">{p.read_text()}</span>' for p in icons)
html = f"""<!DOCTYPE html><meta charset="utf-8"><title>TrakHound Icons</title>
<style>body{{background:#1b2330;color:#e6e9ee;font:11px system-ui,sans-serif;margin:12px}}
.grid{{display:grid;grid-template-columns:repeat(auto-fill,88px);gap:6px}} figure{{margin:0;text-align:center}}
figcaption{{color:#8b95a3;margin-top:3px;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}}
.i{{display:inline-block}} .i svg{{width:100%;height:100%;fill:currentColor}} .small{{display:flex;flex-wrap:wrap;gap:8px;margin:14px 0;max-width:1000px}}
</style><div class="small">{small}</div><div class="grid">{big}</div>"""
(root / "dist" / "sheet.html").write_text(html, encoding="utf-8")
print(len(icons))
