"""Builds the Japanese HTML5 playable ad for Google Ads App campaigns.

Inlines the game's own art (base64) and a Noto Sans CJK JP Bold subset
(SIL OFL, from Assets/AstroCrawler/Art/Fontes) into template.html, then
writes Trailer/ads_ja/html5/index.html and a ZIP ready for upload.

Run: python Tools/ads/playable/build_playable.py
Needs: Pillow, fonttools.
"""
import base64
import io
import os
import re
import zipfile

from fontTools import subset
from fontTools.ttLib import TTCollection
from fontTools.varLib import instancer
from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.join(ROOT, "Assets", "AstroCrawler", "Resources", "AstroCrawler", "Art")
OUT = os.path.join(ROOT, "Trailer", "ads_ja", "html5")

ZIP_LIMIT = 5 * 1024 * 1024  # Google Ads HTML5: 5 MB, 512 files

IMAGES = {
    "ship": ("ship.png", None),
    "missile": ("missile.png", None),
    "glow": ("glow_circle.png", None),
    "ic_double": ("ic_barragem.png", None),   # ArtLibrary: DoubleAttack
    "ic_missile": ("ic_missile.png", None),   # ArtLibrary: Missiles
    "ic_pierce": ("ic_calibre.png", None),    # ArtLibrary: PiercingShot
    "icon": (os.path.join("..", "..", "..", "Art", "AppIcon.png"), 256),  # store icon
}


def png_data_uri(rel, size):
    im = Image.open(os.path.join(ART, rel))
    if size:
        im = im.convert("RGB").resize((size, size), Image.LANCZOS)
        buf = io.BytesIO()
        im.save(buf, "JPEG", quality=90)
        return "data:image/jpeg;base64," + base64.b64encode(buf.getvalue()).decode()
    buf = io.BytesIO()
    im.save(buf, "PNG", optimize=True)
    return "data:image/png;base64," + base64.b64encode(buf.getvalue()).decode()


def font_subset_b64(text):
    ttc = TTCollection(os.path.join(ROOT, "Assets", "AstroCrawler", "Art", "Fontes", "NotoSansCJK-VF.ttc"))
    jp = ttc.fonts[0]  # Noto Sans CJK JP
    bold = instancer.instantiateVariableFont(jp, {"wght": 700})
    opts = subset.Options()
    opts.layout_features = ["*"]
    opts.name_IDs = ["*"]  # keep the OFL notice
    opts.notdef_outline = True
    sub = subset.Subsetter(opts)
    sub.populate(text=text)
    sub.subset(bold)
    buf = io.BytesIO()
    bold.save(buf)
    return base64.b64encode(buf.getvalue()).decode(), len(buf.getvalue())


def main():
    html = open(os.path.join(HERE, "template.html"), encoding="utf-8").read()
    # Every character the page can draw: printable ASCII plus all non-ASCII text in the template.
    chars = "".join(chr(c) for c in range(32, 127)) + "".join(sorted(set(re.findall(r"[^\x00-\x7f]", html))))
    font_b64, font_size = font_subset_b64(chars)
    html = html.replace("__FONT__", font_b64)
    for key, (rel, size) in IMAGES.items():
        html = html.replace("__IMG_%s__" % key, png_data_uri(rel, size))
    left = re.findall(r"__[A-Z_a-z]+__", html)
    if left:
        raise SystemExit("unfilled placeholders: %s" % left)

    os.makedirs(OUT, exist_ok=True)
    page = os.path.join(OUT, "index.html")
    with open(page, "w", encoding="utf-8", newline="\n") as f:
        f.write(html)
    zpath = os.path.join(OUT, "AstroBlitz_JP_playable.zip")
    with zipfile.ZipFile(zpath, "w", zipfile.ZIP_DEFLATED) as z:
        z.write(page, "index.html")
    zsize = os.path.getsize(zpath)
    print("font subset: %d glyph chars, %.1f KB" % (len(chars), font_size / 1024))
    print("index.html: %.1f KB" % (os.path.getsize(page) / 1024))
    print("zip: %.1f KB (limit %d KB) -> %s" % (zsize / 1024, ZIP_LIMIT // 1024, "OK" if zsize <= ZIP_LIMIT else "TOO BIG"))


if __name__ == "__main__":
    main()
