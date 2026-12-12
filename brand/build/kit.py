"""Builds the Keycaps logo kits: one key per tool (SVG masters, one-colour and small cuts) plus the suite key.

Run:  python kit.py
Wordmark lockups (Shutdown Timer only, so far) need fontTools and Selawik Semibold (see GUIDELINES.md); without
them the lockups are left as they are. All geometry is exact filled outlines: no strokes, text, filters or masks.
"""
import math, os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.abspath(os.path.join(HERE, ".."))
FONT = os.environ.get("SELAWIK_SB", os.path.join(HERE, "selawksb.ttf"))

# ---- palettes, one hue per key (face colours are contrast-checked below: 3:1 on #202020 and #F3F3F3) ----
# face_hi/face_lo: key face, 120-degree gradient, light at top-left. body_*: the key body (the lip).
PALETTES = {
    "indigo": dict(face_hi="#7377E8", face_lo="#5A5ED0", face="#6468DC", body_hi="#3A3DA6", body_lo="#2A2C82", body="#32349A"),
    "amber": dict(face_hi="#B37E30", face_lo="#976621", face="#A57127", body_hi="#6E4C18", body_lo="#523710", body="#5E3F12"),
    "blue": dict(face_hi="#4689DA", face_lo="#2B70C2", face="#357DD0", body_hi="#255790", body_lo="#183D6C", body="#1E4A80"),
}
GLYPH = "#FFFFFF"
INK_LIGHT, INK_DARK = "#1B1B1F", "#FFFFFF"  # wordmark on light / dark backgrounds

# ---- geometry, 256 canvas (48-grid unit = 5.333) ----
BODY = dict(x=20, y=20, w=216, h=216, r=32)   # 6/48 radius
FACE = dict(x=38, y=30, w=180, h=170, r=22)   # 4/48 radius; lip = 36 below, 18 sides, 10 top
CX, CY, R, W, GAP = 128, 117, 54, 20, 35      # power-hour glyph on the face


def f(v):
    return f"{round(v, 2):g}"


def rrect(x, y, w, h, r):
    """Rounded rectangle as a closed path (clockwise)."""
    return (f"M{f(x + r)} {f(y)}H{f(x + w - r)}A{f(r)} {f(r)} 0 0 1 {f(x + w)} {f(y + r)}"
            f"V{f(y + h - r)}A{f(r)} {f(r)} 0 0 1 {f(x + w - r)} {f(y + h)}"
            f"H{f(x + r)}A{f(r)} {f(r)} 0 0 1 {f(x)} {f(y + h - r)}"
            f"V{f(y + r)}A{f(r)} {f(r)} 0 0 1 {f(x + r)} {f(y)}Z")


def rrect_ccw(x, y, w, h, r):
    """Same rectangle wound counter-clockwise (a hole under the nonzero rule)."""
    return (f"M{f(x + r)} {f(y)}A{f(r)} {f(r)} 0 0 0 {f(x)} {f(y + r)}V{f(y + h - r)}"
            f"A{f(r)} {f(r)} 0 0 0 {f(x + r)} {f(y + h)}H{f(x + w - r)}"
            f"A{f(r)} {f(r)} 0 0 0 {f(x + w)} {f(y + h - r)}V{f(y + r)}"
            f"A{f(r)} {f(r)} 0 0 0 {f(x + w - r)} {f(y)}Z")


def pt(cx, cy, r, deg):
    a = math.radians(deg)
    return cx + r * math.sin(a), cy - r * math.cos(a)


def ring(cx, cy, r, w, gap):
    """Open ring (power symbol body) as an outline with round ends; opening centred at 12 o'clock."""
    ro, ri, h = r + w / 2, r - w / 2, w / 2
    o0, o1 = pt(cx, cy, ro, gap), pt(cx, cy, ro, 360 - gap)
    i0, i1 = pt(cx, cy, ri, gap), pt(cx, cy, ri, 360 - gap)
    return (f"M{f(o0[0])} {f(o0[1])}A{f(ro)} {f(ro)} 0 1 1 {f(o1[0])} {f(o1[1])}"
            f"A{f(h)} {f(h)} 0 0 1 {f(i1[0])} {f(i1[1])}"
            f"A{f(ri)} {f(ri)} 0 1 0 {f(i0[0])} {f(i0[1])}"
            f"A{f(h)} {f(h)} 0 0 1 {f(o0[0])} {f(o0[1])}Z")


def hands(cx, cy, r, w, overshoot=6, hand_ratio=0.55):
    """Minute hand at 12 (the power stem) + hour hand at 3, round caps and a round outer join."""
    h = w / 2
    top = cy - r - h - overshoot + h        # stem centreline top; the round cap adds h above it
    hx = cx + r * hand_ratio                 # hour-hand tip centre
    return (f"M{f(cx - h)} {f(top)}A{f(h)} {f(h)} 0 0 1 {f(cx + h)} {f(top)}"
            f"V{f(cy - h)}H{f(hx)}A{f(h)} {f(h)} 0 0 1 {f(hx)} {f(cy + h)}"
            f"H{f(cx)}A{f(h)} {f(h)} 0 0 1 {f(cx - h)} {f(cy)}Z")


def power_hour(cx=CX, cy=CY, r=R, w=W, gap=GAP):
    """Shutdown Timer: a power symbol read as a clock at 3:00."""
    return ring(cx, cy, r, w, gap) + hands(cx, cy, r, w)


def circle(cx, cy, r, ccw=False):
    s = 0 if ccw else 1
    return (f"M{f(cx)} {f(cy - r)}A{f(r)} {f(r)} 0 1 {s} {f(cx)} {f(cy + r)}"
            f"A{f(r)} {f(r)} 0 1 {s} {f(cx)} {f(cy - r)}Z")


def split_circle(cx=CX, cy=CY, r=R, w=W):
    """Theme Switch: a closed ring whose right half is filled, light and dark in one shape.
    The inner circle winds the other way (a hole under nonzero); the half disk exactly fills its right half."""
    ri = r - w / 2
    return (circle(cx, cy, r + w / 2) + circle(cx, cy, ri, ccw=True)
            + f"M{f(cx)} {f(cy - ri)}A{f(ri)} {f(ri)} 0 0 1 {f(cx)} {f(cy + ri)}Z")


def stacked_keys(bx, by, bs, br, w, fx, fy, fs, fr, gap):
    """Suite key: an outlined key behind a solid one. The outline stops `gap` short of the front key
    (straight cuts) so the two read apart without a mask. One closed contour, then the front key."""
    ri = br - w
    cx, cy = fx - gap, fy - gap          # where the back outline's bottom and right bands are cut
    back = (f"M{f(cx)} {f(by + bs)}H{f(bx + br)}A{f(br)} {f(br)} 0 0 1 {f(bx)} {f(by + bs - br)}"
            f"V{f(by + br)}A{f(br)} {f(br)} 0 0 1 {f(bx + br)} {f(by)}"
            f"H{f(bx + bs - br)}A{f(br)} {f(br)} 0 0 1 {f(bx + bs)} {f(by + br)}V{f(cy)}"
            f"H{f(bx + bs - w)}V{f(by + w + ri)}A{f(ri)} {f(ri)} 0 0 0 {f(bx + bs - w - ri)} {f(by + w)}"
            f"H{f(bx + w + ri)}A{f(ri)} {f(ri)} 0 0 0 {f(bx + w)} {f(by + w + ri)}"
            f"V{f(by + bs - w - ri)}A{f(ri)} {f(ri)} 0 0 0 {f(bx + w + ri)} {f(by + bs - w)}H{f(cx)}Z")
    return back + rrect(fx, fy, fs, fs, fr)


def suite_glyph():
    # 136 x 132 overall, centred on the face's glyph centre; 20 strokes like every key.
    return stacked_keys(bx=60, by=48, bs=100, br=26, w=20, fx=108, fy=92, fs=88, fr=18, gap=10)


def gradients(p, prefix=""):
    # 120 degrees, light at top-left (Microsoft app-icon guidance); userSpaceOnUse for identical rendering.
    return (f'<defs>'
            f'<linearGradient id="{prefix}face" gradientUnits="userSpaceOnUse" x1="60" y1="30" x2="196" y2="200">'
            f'<stop offset="0" stop-color="{p["face_hi"]}"/><stop offset="1" stop-color="{p["face_lo"]}"/></linearGradient>'
            f'<linearGradient id="{prefix}body" gradientUnits="userSpaceOnUse" x1="40" y1="20" x2="216" y2="236">'
            f'<stop offset="0" stop-color="{p["body_hi"]}"/><stop offset="1" stop-color="{p["body_lo"]}"/></linearGradient>'
            f'</defs>')


def symbol_layers(tool, flat=False, prefix=""):
    p = PALETTES[tool["hue"]]
    body = p["body"] if flat else f"url(#{prefix}body)"
    face = p["face"] if flat else f"url(#{prefix}face)"
    return (("" if flat else gradients(p, prefix))
            + f'<path fill="{body}" d="{rrect(**BODY)}"/>'
            + f'<path fill="{face}" d="{rrect(**FACE)}"/>'
            + f'<path fill="{GLYPH}" d="{tool["glyph"]()}"/>')


def symbol_mono(tool):
    """One-colour: body, an 8-unit knockout gap around the face, the face, the glyph knocked out."""
    # The colour face sits 10 below the body top; a knockout gap there would leave a hairline, so the
    # one-colour face is lowered 6 and trimmed to keep every band at least 9 units thick.
    g = 7
    face = dict(x=FACE["x"] + 2, y=FACE["y"] + 6, w=FACE["w"] - 4, h=FACE["h"] - 6, r=FACE["r"] - 2)
    gap_hole = rrect_ccw(face["x"] - g, face["y"] - g, face["w"] + 2 * g, face["h"] + 2 * g, face["r"] + g)
    return (f'<path fill="#000000" fill-rule="evenodd" d="{rrect(**BODY)}{gap_hole}{rrect(**face)}{tool["glyph"]()}"/>')


def doc(title, body, w=256, h=256):
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}" '
            f'role="img" aria-labelledby="t"><title id="t">{title}</title>{body}</svg>\n')


# ---- small-size cuts, drawn on a 16-unit grid (used for 16/20/24 px) ----
def small_power_hour():
    # 2-unit strokes centred on whole pixels: the stem covers columns 7-9, the hour hand rows 6-8.
    cx, cy, r, w = 8, 7, 3.5, 2
    return ring(cx, cy, r, w, 40) + hands(cx, cy, r, w, overshoot=0.5, hand_ratio=0.72)


def small_split_circle():
    # Ring from 3.5 to 12.5 across, 2 to 11 down: 1.5-unit stroke, half disk of radius 3.
    return split_circle(cx=8, cy=6.5, r=3.75, w=1.5)


def small_suite():
    # 1.5-unit strokes; a one-unit gap between the outline and the front key.
    return stacked_keys(bx=3, by=2, bs=6, br=2, w=1.5, fx=8, fy=6, fs=5, fr=1.25, gap=1)


def small_symbol(tool):
    p = PALETTES[tool["hue"]]
    body = rrect(0, 0.5, 16, 15, 3)
    face = rrect(1, 1, 14, 11, 2.5)
    return (f'<path fill="{p["body"]}" d="{body}"/><path fill="{p["face"]}" d="{face}"/>'
            f'<path fill="{GLYPH}" d="{tool["small"]()}"/>')


def gpos_pairs(font, pairs):
    """X-advance adjustments for the given glyph pairs from GPOS PairPos lookups (formats 1 and 2)."""
    out = {}
    lookups = font["GPOS"].table.LookupList.Lookup
    for lk in lookups:
        for st in lk.SubTable:
            if lk.LookupType == 9:   # extension
                st = st.ExtSubTable
            if getattr(st, "LookupType", 2) != 2 or not hasattr(st, "Format"):
                continue
            cov = st.Coverage.glyphs
            for a, b in pairs:
                if (a, b) in out or a not in cov:
                    continue
                if st.Format == 1:
                    ps = st.PairSet[cov.index(a)]
                    for rec in ps.PairValueRecord:
                        if rec.SecondGlyph == b and rec.Value1 is not None:
                            out[(a, b)] = getattr(rec.Value1, "XAdvance", 0) or 0
                elif st.Format == 2:
                    c1 = st.ClassDef1.classDefs.get(a, 0)
                    c2 = st.ClassDef2.classDefs.get(b, 0)
                    v = st.Class1Record[c1].Class2Record[c2].Value1
                    adv = getattr(v, "XAdvance", 0) if v is not None else 0
                    if adv:
                        out[(a, b)] = adv
    return out


# ---- wordmark: Selawik Semibold (OFL), outlined with fontTools ----
def wordmark(text, size, color):
    sys.path.insert(0, os.environ.get("FONTTOOLS_PATH", ""))
    from fontTools.ttLib import TTFont
    from fontTools.pens.svgPathPen import SVGPathPen
    from fontTools.pens.transformPen import TransformPen

    font = TTFont(FONT)
    gs = font.getGlyphSet()
    cmap = font.getBestCmap()
    upm = font["head"].unitsPerEm
    scale = size / upm
    names = [cmap[ord(c)] for c in text]
    kern = gpos_pairs(font, list(zip(names, names[1:])))
    pen = SVGPathPen(gs)
    x = 0
    for i, n in enumerate(names):
        tp = TransformPen(pen, (scale, 0, 0, -scale, x, 0))
        gs[n].draw(tp)
        x += gs[n].width * scale
        if i + 1 < len(names):
            x += kern.get((n, names[i + 1]), 0) * scale
    cap = font["OS/2"].sCapHeight * scale
    d = re.sub(r"-?\d+\.\d+", lambda m: f"{round(float(m.group()), 2):g}", pen.getCommands())
    return d, x, cap, kern


def lockups():
    d, width, cap, kerned = wordmark("Shutdown Timer", 100, INK_LIGHT)
    # Horizontal: symbol 256 high; cap height centred on the key face's optical centre.
    sym_h = 256
    gapx = 44
    base_y = round(CY + cap / 2)   # baseline so caps are centred on the glyph centre
    W_ = round(sym_h + gapx + width + 8)
    for tone, ink in (("light", INK_LIGHT), ("dark", INK_DARK)):
        body = (symbol_layers(TOOLS["shutdown-timer"], prefix="h") +
                f'<path fill="{ink}" transform="translate({sym_h + gapx} {base_y})" d="{d}"/>')
        open(os.path.join(OUT, f"shutdown-timer-horizontal-{tone}.svg"), "w").write(
            doc("Shutdown Timer", body, w=W_, h=256))
    # Stacked: symbol centred above the wordmark.
    sw = max(256, round(width + 16))
    H = 256 + 40 + round(cap) + 24
    sx = (sw - 256) / 2
    for tone, ink in (("light", INK_LIGHT), ("dark", INK_DARK)):
        body = (f'<g transform="translate({f(sx)} 0)">{symbol_layers(TOOLS["shutdown-timer"], prefix="s")}</g>'
                f'<path fill="{ink}" transform="translate({f((sw - width) / 2)} {256 + 40 + round(cap)})" d="{d}"/>')
        open(os.path.join(OUT, f"shutdown-timer-stacked-{tone}.svg"), "w").write(
            doc("Shutdown Timer", body, w=sw, h=H))
    return kerned


# ---- the keys ----
TOOLS = {
    "shutdown-timer": dict(title="Shutdown Timer", hue="indigo", glyph=power_hour, small=small_power_hour),
    "theme-switch": dict(title="Theme Switch", hue="amber", glyph=split_circle, small=small_split_circle),
    "keycaps": dict(title="Keycaps", hue="blue", glyph=suite_glyph, small=small_suite),
}


def luminance(hex_):
    def lin(c):
        c /= 255
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    r, g, b = (int(hex_[i:i + 2], 16) for i in (1, 3, 5))
    return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b)


def contrast(a, b):
    la, lb = sorted((luminance(a), luminance(b)), reverse=True)
    return (la + 0.05) / (lb + 0.05)


def check_palettes():
    """Every face colour must reach 3:1 against both Windows backgrounds (GUIDELINES.md, Suite system)."""
    for hue, p in PALETTES.items():
        for key in ("face_hi", "face_lo", "face"):
            worst = min(contrast(p[key], "#202020"), contrast(p[key], "#F3F3F3"))
            if worst < 3:
                raise ValueError(f"{hue} {key} {p[key]} only reaches {worst:.2f}:1")


if __name__ == "__main__":
    check_palettes()
    os.makedirs(OUT, exist_ok=True)
    for slug, tool in TOOLS.items():
        name = tool["title"]
        mono = doc(name, symbol_mono(tool))
        black = mono.replace("<svg ", '<svg fill="#000000" ', 1)
        files = {
            f"{slug}-symbol.svg": doc(name, symbol_layers(tool)),
            f"{slug}-symbol-flat.svg": doc(name, symbol_layers(tool, flat=True)),
            f"{slug}-symbol-mono.svg": mono,
            f"{slug}-symbol-black.svg": black,
            f"{slug}-symbol-white.svg": black.replace("#000000", "#ffffff"),
            f"{slug}-symbol-small.svg": doc(f"{name} (16 px)", small_symbol(tool), w=16, h=16),
        }
        for file, content in files.items():
            open(os.path.join(OUT, file), "w").write(content)
    try:
        kerned = lockups()
        print("GPOS kerning applied:", kerned)
    except (ImportError, FileNotFoundError) as e:
        print("lockups skipped (needs fontTools and Selawik Semibold):", e)
    print("wrote:", sorted(n for n in os.listdir(OUT) if n.endswith(".svg")))
