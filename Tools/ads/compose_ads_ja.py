# Astro Blitz - Japanese Google Ads creatives (Japan UA brief, 26/11/2026).
#
# Input : Trailer/raw_ads_ja/<shot>/NNNNN.jpg + events.csv, recorded in Unity by
#         Tools > AstroCrawler > Anúncios > Gravar cenas (japonês) (AstroBlitzAdCapture.cs).
# Output: Trailer/ads_ja/banners/  I1 (before/after), I2 (3 cards), I3 (time stop)
#                                   in 1200x628, 1200x1200 and 1200x1500 (I3: no 4:5 in the brief)
#         Trailer/ads_ja/videos/   V1 (20 s), V3 (20 s), V4 (10 s) in 9:16, 16:9 and 1:1
#
# Every frame is real gameplay with the game's own Japanese UI. The only graphics added are the
# ad copy, a tap ripple where the shoot tapped, the brand and the end card. The copy uses Yu Gothic
# Bold (Windows), not the game's subset font, so any kanji works.
# Music: Trailer/build/music.wav, the original track from compose_music.py (no licence to clear).
#
# Run: python Tools/ads/compose_ads_ja.py [banners] [videos]

import csv
import math
import os
import shutil
import subprocess
import sys
from multiprocessing import Pool

from PIL import Image, ImageDraw, ImageEnhance, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, os.path.join(ROOT, 'Tools', 'trailer'))
import compose_trailer as ct  # noqa: E402  (app icon, Rajdhani logo text, music path)

RAW = os.path.join(ROOT, 'Trailer', 'raw_ads_ja')
OUT = os.path.join(ROOT, 'Trailer', 'ads_ja')
WORK = os.path.join(OUT, '_frames')
JP_FONT = r'C:\Windows\Fonts\YuGothB.ttc'
FFMPEG = shutil.which('ffmpeg') or os.path.expandvars(
    r'%LOCALAPPDATA%\Microsoft\WinGet\Packages\Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe'
    r'\ffmpeg-9.0.1-full_build\bin\ffmpeg.exe')

FPS = 30
W, H = 1080, 1920
SHIP = (540, 965)           # ship centre in the 1080x1920 shots (measured)
WHITE = (255, 255, 255)
YELLOW = (255, 214, 64)
INK = (6, 10, 26)
CYAN = ct.CYAN


# ---------------------------------------------------------------------------------------------
# Sources
# ---------------------------------------------------------------------------------------------

RAW_SQ = os.path.join(ROOT, 'Trailer', 'raw_ads_ja_sq')   # Squadron shots (S1_..S4_), own recording


def raw_dir(shot):
    return RAW_SQ if shot.startswith('S') else RAW


def frame(shot, index):
    return Image.open(os.path.join(raw_dir(shot), shot, '%05d.jpg' % index)).convert('RGB')


def events():
    rows = []
    for folder in (RAW, RAW_SQ):
        path = os.path.join(folder, 'events.csv')
        if os.path.exists(path):
            with open(path, encoding='utf-8') as f:
                rows += list(csv.DictReader(f))
    return rows


def taps(shot, info_prefix=''):
    return [(int(e['frame']), float(e['x']), float(e['y'])) for e in events()
            if e['shot'] == shot and e['kind'] == 'tap' and e['info'].startswith(info_prefix)]


# ---------------------------------------------------------------------------------------------
# Drawing helpers
# ---------------------------------------------------------------------------------------------

def jp_font(size):
    return ImageFont.truetype(JP_FONT, size, index=0)


def jp(text, size, accent=None, color=WHITE, max_w=None, line_gap=0.18, glow=True):
    """Bold Japanese copy: white, dark outline, the `accent` substring in yellow with a soft glow.
    Lines split on '\n'; the size shrinks until the widest line fits max_w."""
    lines = text.split('\n')
    while True:
        f = jp_font(size)
        widths = [f.getlength(l) for l in lines]
        if not max_w or max(widths) <= max_w or size <= 12:
            break
        size = int(size * 0.94)
    stroke = max(2, round(size * 0.085))
    pad = stroke + size // 2
    lh = int(size * (1 + line_gap))
    w = int(max(widths)) + pad * 2
    h = lh * len(lines) - int(size * line_gap) + pad * 2
    text_l = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    accent_mask = Image.new('L', (w, h), 0)
    d = ImageDraw.Draw(text_l)
    dm = ImageDraw.Draw(accent_mask)
    for i, line in enumerate(lines):
        x = pad + (w - pad * 2 - widths[i]) / 2
        y = pad + i * lh
        parts = [(line, color)]
        if accent and accent in line:
            a, b = line.split(accent, 1)
            parts = [(a, color), (accent, YELLOW), (b, color)]
        for part, c in parts:
            if part:
                d.text((x, y), part, font=f, fill=c, stroke_width=stroke, stroke_fill=INK)
                if c == YELLOW:
                    dm.text((x, y), part, font=f, fill=255, stroke_width=stroke)
            x += f.getlength(part)
    out = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    # Drop shadow for legibility over busy gameplay.
    shadow = text_l.getchannel('A').filter(ImageFilter.GaussianBlur(size * 0.12))
    sh = Image.new('RGBA', (w, h), INK + (0,))
    sh.putalpha(shadow.point(lambda v: int(v * 0.85)))
    out.alpha_composite(sh, (0, max(1, size // 24)))
    if glow and accent:
        g = Image.new('RGBA', (w, h), YELLOW + (0,))
        g.putalpha(accent_mask.filter(ImageFilter.GaussianBlur(size * 0.22)).point(lambda v: int(v * 0.6)))
        out.alpha_composite(g)
    out.alpha_composite(text_l)
    return out


def put(canvas, sprite, cx, cy, alpha=1.0, scale=1.0):
    ct.put(canvas, sprite, cx, cy, scale, alpha)


def crop_to(img, size, center=SHIP, zoom=1.0):
    """Crop the shot to the aspect of `size` around `center` (as wide as possible / zoom), then resize."""
    tw, th = size
    a = tw / th
    cw = img.width / zoom
    ch = cw / a
    if ch > img.height:
        ch = img.height
        cw = ch * a
    x0 = min(max(center[0] - cw / 2, 0), img.width - cw)
    y0 = min(max(center[1] - ch / 2, 0), img.height - ch)
    return img.crop((round(x0), round(y0), round(x0 + cw), round(y0 + ch))).resize(size, Image.LANCZOS)


def blurred_bg(img, size, darken=0.35):
    bg = crop_to(img, size).filter(ImageFilter.GaussianBlur(28))
    return ImageEnhance.Brightness(bg).enhance(darken)


def gradient(size, top_alpha, bottom_alpha, color=INK):
    w, h = size
    g = Image.new('L', (1, h))
    for y in range(h):
        g.putpixel((0, y), int(top_alpha + (bottom_alpha - top_alpha) * y / max(1, h - 1)))
    layer = Image.new('RGBA', size, color + (0,))
    layer.putalpha(g.resize(size))
    return layer


def shade(canvas, box, top_alpha, bottom_alpha):
    x0, y0, x1, y1 = box
    canvas.alpha_composite(gradient((x1 - x0, y1 - y0), top_alpha, bottom_alpha), (x0, y0))


def brand(canvas, cx, cy, icon=96, free=True):
    """App icon + ASTRO BLITZ (the logo face) + 基本無料, centred on cx."""
    name = ct.txt('ASTRO BLITZ', int(icon * 0.52), WHITE, CYAN, ct.BOLD, 0.14, 3, 0.8)
    box = name.getchannel('A').point(lambda v: 255 if v > 200 else 0).getbbox()
    left, right = box[0] - name.width / 2, box[2] - name.width / 2
    gap = icon * 0.25
    x0 = cx - (icon + gap + right - left) / 2
    name_x = x0 + icon + gap - left
    put(canvas, ct.app_icon(icon), x0 + icon / 2, cy)
    put(canvas, name, name_x, cy - (icon * 0.15 if free else 0))
    if free:
        put(canvas, jp('基本無料', int(icon * 0.26), glow=False), name_x - (right - left) / 2 + (right - left) / 2,
            cy + icon * 0.3)


def frame_line(canvas, box, color=YELLOW, width=6):
    ImageDraw.Draw(canvas).rectangle(box, outline=color + (255,), width=width)


def chip(canvas, text, x, y, anchor='lt', size=44, color=YELLOW):
    """Small solid label (序盤 / 終盤)."""
    f = jp_font(size)
    tw = f.getlength(text)
    pw, ph = int(tw + size * 0.9), int(size * 1.5)
    spr = Image.new('RGBA', (pw, ph), (0, 0, 0, 0))
    d = ImageDraw.Draw(spr)
    d.rounded_rectangle((0, 0, pw - 1, ph - 1), ph // 4, fill=color + (240,))
    d.text(((pw - tw) / 2, (ph - size) / 2 - size * 0.12), text, font=f, fill=INK)
    if anchor == 'rt':
        x -= pw
    canvas.alpha_composite(spr, (int(x), int(y)))


# ---------------------------------------------------------------------------------------------
# Banners
# ---------------------------------------------------------------------------------------------

EARLY = ('01_early', 125)        # the ship alone, one shot in flight
LATE = ('03b_special', 75)       # same run 10 levels later, Overdrive into a full wave
PICK = ('02_picks', 80)          # first level-up: three cards
STASIS = ('04_stasis', 150)      # Null Specter's Temporal Stasis on the core


def i1(size):
    w, h = size
    canvas = Image.new('RGBA', size, INK + (255,))
    early, late = frame(*EARLY), frame(*LATE)
    if w > h * 1.5:   # 1.91:1 - left/right, late side 60 %
        ew = int(w * 0.4)
        canvas.paste(crop_to(early, (ew, h), center=(540, 1010), zoom=1.5), (0, 0))
        canvas.paste(crop_to(late, (w - ew, h), center=(540, 1060), zoom=1.0), (ew, 0))
        ImageDraw.Draw(canvas).rectangle((ew - 3, 0, ew + 3, h), fill=YELLOW)
        shade(canvas, (0, h - 190, w, h), 0, 235)
        put(canvas, jp('選ぶたびに強くなる', 74, accent='強くなる', max_w=w - 420), (w - 330) / 2 + 10, h - 82)
        brand(canvas, w - 170, h - 80, icon=64)
        chip(canvas, '序盤', 24, 24)
        chip(canvas, '終盤', ew + 24, 24)
    else:             # square / 4:5 - top/bottom, late band 60 %
        eh = int(h * 0.4)
        # Early band zoomed in and shifted so the lone ship sits below the headline.
        canvas.paste(crop_to(early, (w, eh), center=(540, 905), zoom=1.35), (0, 0))
        canvas.paste(crop_to(late, (w, h - eh), center=(540, 1010), zoom=1.0), (0, eh))
        ImageDraw.Draw(canvas).rectangle((0, eh - 3, w, eh + 3), fill=YELLOW)
        shade(canvas, (0, 0, w, int(h * 0.2)), 235, 0)
        put(canvas, jp('選ぶたびに強くなる', 96, accent='強くなる', max_w=w - 120), w / 2, int(h * 0.075))
        chip(canvas, '序盤', 30, eh - 90)
        chip(canvas, '終盤', 30, h - 100 - 120)
        shade(canvas, (0, h - 170, w, h), 0, 220)
        brand(canvas, w / 2, h - 80, icon=80)
    return canvas


def i2(size):
    """The game's own level-up screen (three cards, 機体レベル header) with the question on top."""
    w, h = size
    pick = frame(*PICK)          # cards span x 55-1030, y 870-1226 in the shot
    if w > h * 1.5:
        # 1.91:1 - copy on the left, the card row on the right.
        canvas = blurred_bg(frame('03_late', 120), size, 0.4).convert('RGBA')
        cards = pick.crop((40, 850, 1045, 1245))
        k = 790 / cards.width
        cards = cards.resize((int(cards.width * k), int(cards.height * k)), Image.LANCZOS)
        canvas.paste(cards, (w - cards.width - 20, (h - cards.height) // 2 - 10))
        put(canvas, jp('どれを\n選ぶ？', 100, accent='どれ'), 200, 250)
        brand(canvas, 200, h - 95, icon=60)
        return canvas
    crop_h = 1080 * h / w
    canvas = crop_to(pick, size, center=(540, 1048 - crop_h * 0.11)).convert('RGBA')
    shade(canvas, (0, 0, w, int(h * 0.3)), 200, 0)
    put(canvas, jp('どれを選ぶ？', 132, accent='どれ'), w / 2, int(h * 0.15))
    if h > w * 1.1:
        put(canvas, jp('レベルアップごとに3枚から1枚', 56, accent='3枚から1枚', max_w=w - 120), w / 2, int(h * 0.8))
    brand(canvas, w / 2, h - 85, icon=80)
    return canvas


def i3(size):
    w, h = size
    img = frame(*STASIS)
    if w > h * 1.5:
        canvas = crop_to(img, size, center=(540, 1100)).convert('RGBA')
        shade(canvas, (0, 0, w, 210), 230, 0)
        put(canvas, jp('時を止めて、ボスを撃破', 76, accent='時を止めて', max_w=w - 80), w / 2, 78)
        shade(canvas, (0, h - 130, w, h), 0, 200)
        brand(canvas, w - 180, h - 58, icon=56)
        return canvas
    canvas = crop_to(img, size, center=(540, 1060)).convert('RGBA')
    shade(canvas, (0, 0, w, int(h * 0.26)), 235, 0)
    put(canvas, jp('時を止めて、\nボスを撃破', 104, accent='時を止めて', max_w=w - 120), w / 2, int(h * 0.13))
    shade(canvas, (0, h - 170, w, h), 0, 220)
    brand(canvas, w / 2, h - 80, icon=80)
    return canvas


# Squadron mode (raw_ads_ja_sq). The wingmen fly 1.5 units from the ship, small at the game's
# zoom: every Squadron crop is centred on the ship and zoomed so the triangle reads.
SQ_SOLO = ('S1_solo', 100)       # the standard Vanguard alone
SQ_FULL = ('S3_full', 200)       # level 9: three wingmen around it (top, bottom-left, bottom-right)
SQ_PICK = ('S2_pick', 100)       # the game's 援軍 screen: three ships on offer
SQ_ZOOM = 2.2


def i5(size):
    """1 ship -> 4 ships: the standard ship alone, then the full triangle."""
    w, h = size
    canvas = Image.new('RGBA', size, INK + (255,))
    solo, full = frame(*SQ_SOLO), frame(*SQ_FULL)
    if w > h * 1.5:   # 1.91:1 - left/right
        half = w // 2
        canvas.paste(crop_to(solo, (half, h), center=SHIP, zoom=SQ_ZOOM * 0.75), (0, 0))
        canvas.paste(crop_to(full, (w - half, h), center=SHIP, zoom=SQ_ZOOM * 0.75), (half, 0))
        ImageDraw.Draw(canvas).rectangle((half - 3, 0, half + 3, h), fill=YELLOW)
        shade(canvas, (0, 0, w, 150), 220, 0)
        put(canvas, jp('最大4機で一斉射撃', 70, accent='4機', max_w=w - 80), w / 2, 66)
        shade(canvas, (0, h - 120, w, h), 0, 220)
        brand(canvas, w - 170, h - 56, icon=56)
        chip(canvas, '1機', 24, h - 96)
        chip(canvas, '4機', half + 24, h - 96)
        return canvas
    head = int(h * 0.22)
    body = h - head - int(h * 0.13)
    half = w // 2
    canvas.paste(crop_to(solo, (half, body), center=SHIP, zoom=SQ_ZOOM * 0.8), (0, head))
    canvas.paste(crop_to(full, (w - half, body), center=SHIP, zoom=SQ_ZOOM * 0.8), (half, head))
    ImageDraw.Draw(canvas).rectangle((half - 3, head, half + 3, head + body), fill=YELLOW)
    put(canvas, jp('最大4機で\n一斉射撃', 104, accent='4機', max_w=w - 120), w / 2, head / 2)
    chip(canvas, '1機', 30, head + 30)
    chip(canvas, '4機', half + 30, head + 30)
    shade(canvas, (0, head + body - 130, w, head + body), 0, 230)
    put(canvas, jp('3レベルごとに仲間の機体が加わる', 48, accent='仲間の機体', max_w=w - 100, glow=False),
        w / 2, head + body - 60)
    brand(canvas, w / 2, h - int(h * 0.065), icon=80)
    return canvas


def i6(size):
    """The game's own 援軍 screen (three ships) with the question on top."""
    w, h = size
    pick = frame(*SQ_PICK)       # three offer cards at 0.75 scale: x 40-1040, y 825-1215 in the shot
    if w > h * 1.5:
        canvas = blurred_bg(frame(*SQ_FULL), size, 0.4).convert('RGBA')
        cards = pick.crop((28, 805, 1052, 1235))
        k = 560 / cards.height
        cards = cards.resize((int(cards.width * k), int(cards.height * k)), Image.LANCZOS)
        if cards.width > 760:
            k = 760 / cards.width
            cards = cards.resize((int(cards.width * k), int(cards.height * k)), Image.LANCZOS)
        canvas.paste(cards, (w - cards.width - 20, (h - cards.height) // 2))
        put(canvas, jp('どの機体を\n仲間にする？', 76, accent='仲間', max_w=380), 220, 250)
        brand(canvas, 220, h - 80, icon=56)
        return canvas
    canvas = crop_to(pick, size, center=(540, 1010)).convert('RGBA')
    shade(canvas, (0, 0, w, int(h * 0.3)), 235, 0)
    put(canvas, jp('どの機体を\n仲間にする？', 112, accent='仲間', max_w=w - 120), w / 2, int(h * 0.14))
    shade(canvas, (0, h - int(h * 0.3), w, h), 0, 235)
    put(canvas, jp('スクワッドモード', 64, accent='スクワッド', max_w=w - 120), w / 2, h - int(h * 0.19))
    brand(canvas, w / 2, h - 80, icon=80)
    return canvas


BANNER_SIZES = {'1200x628': (1200, 628), '1200x1200': (1200, 1200), '1200x1500': (1200, 1500)}
BANNERS = {'I1_power': (i1, BANNER_SIZES), 'I2_cards': (i2, BANNER_SIZES),
           'I3_stasis': (i3, {k: v for k, v in BANNER_SIZES.items() if k != '1200x1500'}),
           'I5_squadron': (i5, BANNER_SIZES), 'I6_ally': (i6, BANNER_SIZES)}


def build_banners():
    folder = os.path.join(OUT, 'banners')
    os.makedirs(folder, exist_ok=True)
    for name, (fn, sizes) in BANNERS.items():
        for label, size in sizes.items():
            path = os.path.join(folder, '%s_%s.jpg' % (name, label))
            fn(size).convert('RGB').save(path, quality=92, optimize=True)
            print('banner', os.path.relpath(path, ROOT), os.path.getsize(path) // 1024, 'KB')


# ---------------------------------------------------------------------------------------------
# Videos
# ---------------------------------------------------------------------------------------------
# A timeline is a list of segments: (shot, first_frame, frame_count) or ('END', None, frame_count).
# Captions: (start_s, end_s, text, accent). Ripples come from events.csv taps inside the segments.

def picks_segments(before=40, after=30):
    return [('02_picks', f - before, before + after) for f, _, _ in taps('02_picks', 'card')]


def v1():
    special = taps('03b_special')[0][0]
    return dict(
        name='V1_auto', music_offset=3.75,
        segments=[('03_late', 40, 60), ('01_early', 95, 60)] + picks_segments() +
                 [('03b_special', special - 15, 120), ('04_stasis', 80, 60), ('04_stasis', 345, 30),
                  ('END', None, 60)],
        captions=[(0.0, 2.0, 'この画面、\n全部オート。', '全部オート'),
                  (2.0, 4.0, '最初は\nたった1発', 'たった1発'),
                  (4.0, 11.0, '3枚から\n1枚を選ぶ', '1枚を選ぶ'),
                  (11.0, 15.0, 'スペシャルで\n火力全開', '火力全開'),
                  (15.0, 17.0, '時を止めて、\nボスを撃破', '時を止めて')])


def v1b():
    """V1 with a Squadron beat (S3_full, zoomed) before the boss; same 20 s: two picks instead of
    three and a 3 s special. Only for after a build with the Squadron mode is live."""
    special = taps('03b_special')[0][0]
    return dict(
        name='V1b_auto_squadron', music_offset=3.75,
        segments=[('03_late', 40, 60), ('01_early', 95, 60)] + picks_segments()[:2] +
                 [('03b_special', special - 15, 90), ('S3_full', 90, 90, 1.6),
                  ('04_stasis', 80, 60), ('04_stasis', 345, 30), ('END', None, 60)],
        captions=[(0.0, 2.0, 'この画面、\n全部オート。', '全部オート'),
                  (2.0, 4.0, '最初は\nたった1発', 'たった1発'),
                  (4.0, 8.67, '3枚から\n1枚を選ぶ', '1枚を選ぶ'),
                  (8.67, 11.67, 'スペシャルで\n火力全開', '火力全開'),
                  (11.67, 14.67, '仲間と最大\n4機で一斉射撃', '4機'),
                  (14.67, 16.67, '時を止めて、\nボスを撃破', '時を止めて')])


def v3():
    t = [f for f, _, _ in taps('02_picks', 'card')]
    return dict(
        name='V3_choice', music_offset=3.75,
        segments=[('02_picks', t[0] - 72, 90), ('02_picks', t[0] + 18, 90),
                  ('02_picks', t[1] - 72, 90), ('02_picks', t[1] + 18, 90),
                  ('02_picks', t[2] - 72, 90), ('03_late', 120, 90), ('END', None, 60)],
        captions=[(0.0, 3.0, 'あなたなら\nどれ？', 'どれ？'),
                  (6.0, 9.0, 'あなたなら\nどれ？', 'どれ？'),
                  (9.0, 12.0, 'カードで\n戦いが変わる', '戦いが変わる'),
                  (12.0, 15.0, 'あなたなら\nどれ？', 'どれ？'),
                  (15.0, 18.0, '選ぶたびに\n強くなる', '強くなる')])


def v4():
    stasis = taps('04_stasis')[0][0]
    return dict(
        name='V4_stasis', music_offset=15.0,
        segments=[('04_stasis', stasis - 60, 60), ('04_stasis', stasis, 120), ('04_stasis', 345, 60),
                  ('END', None, 60)],
        # Captions stop at the result screen: the game's own コア撃破！ says it there.
        captions=[(2.0, 6.0, '時を止めて、\nボスを撃破', '時を止めて')])


def v5():
    """Squadron mode: one ship, the 援軍 pick (ship, then slot), two ships, the full triangle, four specials."""
    taps_sq = {e['info']: int(e['frame']) for e in events()
               if e['shot'] in ('S2_pick', 'S4_specials') and e['kind'] == 'tap'}
    offer = next(f for k, f in taps_sq.items() if k.startswith('wingman'))
    corner = next(f for k, f in taps_sq.items() if k.startswith('corner'))
    own = taps_sq['special own']
    z = 1.6
    return dict(
        name='V5_squadron', music_offset=3.75,
        segments=[('S1_solo', 60, 60, z),
                  ('S2_pick', offer - 90, 105),
                  ('S2_pick', corner - 35, 50),
                  ('S2_pick', corner + 40, 75, z),
                  ('S3_full', 60, 120, z),
                  ('S4_specials', own - 15, 120),
                  ('END', None, 60)],
        captions=[(0.0, 2.0, '最初は\n1機だけ', '1機'),
                  (2.0, 5.5, '3レベルごとに\n援軍を選ぶ', '援軍'),
                  (5.5, 7.15, '配置も\n自分で決める', '配置'),
                  (7.15, 9.65, '2機に\n増えた！', '2機'),
                  (9.65, 13.65, '最大4機で\n一斉射撃', '4機'),
                  (13.65, 17.6, 'スペシャルも\n4つ', '4つ')])


FORMATS = {'9x16': (1080, 1920), '16x9': (1920, 1080), '1x1': (1080, 1080)}


def timeline(spec):
    """Per output frame: (shot, index, ripple, zoom); ripple = (age_s, x, y) or None."""
    all_taps = {}
    for e in events():
        if e['kind'] == 'tap':
            all_taps.setdefault(e['shot'], []).append((int(e['frame']), float(e['x']), float(e['y'])))
    out = []
    for segment in spec['segments']:
        shot, first, count = segment[:3]
        zoom = segment[3] if len(segment) > 3 else 1.0
        for k in range(count):
            if shot == 'END':
                out.append(('END', k, None, 1.0))
                continue
            idx = first + k
            ripple = None
            for f, x, y in all_taps.get(shot, []):
                if first <= f <= idx and idx - f < 15:
                    ripple = ((idx - f) / FPS, x, y)
            out.append((shot, idx, ripple, zoom))
    return out


def ripple(canvas, age, x, y, scale=1.0):
    k = age / 0.5
    if k >= 1:
        return
    layer = Image.new('RGBA', canvas.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    r = (40 + 90 * (1 - (1 - k) ** 3)) * scale
    a = int(255 * (1 - k))
    d.ellipse((x - r, y - r, x + r, y + r), outline=WHITE + (a,), width=max(2, int(8 * scale)))
    r2 = 34 * scale * (1 - k * 0.5)
    d.ellipse((x - r2, y - r2, x + r2, y + r2), fill=WHITE + (int(a * 0.35),))
    canvas.alpha_composite(layer)


def end_card(size, k, tagline_size):
    w, h = size
    canvas = blurred_bg(frame('03_late', 200), size, 0.32).convert('RGBA')
    a = min(1.0, k / 8)
    portrait = h > w
    icon = 230 if portrait else 190
    put(canvas, ct.app_icon(icon), w / 2, h * (0.30 if portrait else 0.26), alpha=a)
    logo = ct.txt('ASTRO BLITZ', 96 if portrait else 82, WHITE, CYAN, ct.BOLD, 0.14, 3, 0.8)
    put(canvas, logo, w / 2, h * (0.30 if portrait else 0.26) + icon * 0.85, alpha=a)
    tag = jp('オートで撃つ。\nあなたは選ぶだけ。', tagline_size, accent='選ぶだけ', max_w=w - 120)
    put(canvas, tag, w / 2, h * (0.62 if portrait else 0.66), alpha=min(1.0, max(0.0, (k - 4) / 8)))
    put(canvas, jp('基本無料', int(tagline_size * 0.7), accent='基本無料'), w / 2, h * (0.80 if portrait else 0.88),
        alpha=min(1.0, max(0.0, (k - 10) / 8)))
    return canvas


def caption_at(spec, t):
    for t0, t1, text, accent in spec['captions']:
        if t0 <= t < t1:
            return text, accent, t - t0, t1 - t
    return None


_cache = {}


def caption_sprite(text, accent, size, max_w):
    key = (text, accent, size, max_w)
    if key not in _cache:
        _cache[key] = jp(text, size, accent=accent, max_w=max_w)
    return _cache[key]


def render(args):
    spec, fmt, i, item, path = args
    size = FORMATS[fmt]
    w, h = size
    shot, idx, rip, zoom = item
    t = i / FPS
    if shot == 'END':
        canvas = end_card(size, idx, 118 if fmt == '9x16' else (92 if fmt == '16x9' else 96))
    else:
        src = frame(shot, idx).convert('RGBA')
        if rip:
            ripple(src, *rip)
        if zoom != 1.0:   # Squadron: close on the ship so the wingmen read
            src = crop_to(src.convert('RGB'), (W, H), center=SHIP, zoom=zoom).convert('RGBA')
        if fmt == '9x16':
            canvas = src
        else:
            canvas = blurred_bg(src.convert('RGB'), size, 0.4).convert('RGBA')
            gh = h
            gw = round(W * gh / H)
            game = src.resize((gw, gh), Image.LANCZOS)
            gx = (w - gw) // 2 if fmt == '1x1' else w - gw - 150
            canvas.paste(game, (gx, 0))
            d = ImageDraw.Draw(canvas)
            d.rectangle((gx - 4, 0, gx - 1, h), fill=CYAN + (200,))
            d.rectangle((gx + gw, 0, gx + gw + 3, h), fill=CYAN + (200,))
        cap = caption_at(spec, t)
        if cap:
            text, accent, since, left = cap
            alpha = min(1.0, since / 0.12, left / 0.12)
            pop = 1.0 + 0.12 * max(0.0, 1 - since / 0.15)
            if fmt == '9x16':
                shade(canvas, (0, 330, w, 760), 0, 0)
                put(canvas, caption_sprite(text, accent, 120, w - 100), w / 2, 500, alpha, pop)
            elif fmt == '16x9':
                gx = w - round(W * h / H) - 150
                put(canvas, caption_sprite(text, accent, 104, gx - 120), gx / 2, h * 0.45, alpha, pop)
            else:
                shade(canvas, (0, h - 360, w, h), 0, 220)
                put(canvas, caption_sprite(text, accent, 92, w - 80), w / 2, h - 170, alpha, pop)
        if fmt == '16x9':
            brand(canvas, (w - round(W * h / H) - 150) / 2, h - 110, icon=80, free=False)
    canvas.convert('RGB').save(path, quality=93)


def build_video(spec, fmt):
    name = '%s_%s' % (spec['name'], fmt)
    folder = os.path.join(WORK, name)
    shutil.rmtree(folder, ignore_errors=True)
    os.makedirs(folder)
    items = timeline(spec)
    jobs = [(spec, fmt, i, it, os.path.join(folder, '%05d.jpg' % i)) for i, it in enumerate(items)]
    with Pool(max(1, (os.cpu_count() or 4) - 1)) as pool:
        pool.map(render, jobs, chunksize=8)
    seconds = len(items) / FPS
    out = os.path.join(OUT, 'videos', name + '.mp4')
    os.makedirs(os.path.dirname(out), exist_ok=True)
    cmd = [FFMPEG, '-y', '-loglevel', 'error', '-framerate', str(FPS), '-i', os.path.join(folder, '%05d.jpg'),
           '-ss', str(spec['music_offset']), '-t', str(seconds), '-i', ct.MUSIC,
           '-filter_complex', '[1:a]afade=t=in:d=0.05,afade=t=out:st=%.2f:d=1.0[a]' % (seconds - 1.0),
           '-map', '0:v', '-map', '[a]', '-c:v', 'libx264', '-preset', 'slow', '-crf', '18', '-pix_fmt', 'yuv420p',
           '-c:a', 'aac', '-b:a', '192k', '-movflags', '+faststart', '-shortest', out]
    subprocess.run(cmd, check=True)
    shutil.rmtree(folder, ignore_errors=True)
    print('video', os.path.relpath(out, ROOT), '%.1fs' % seconds, os.path.getsize(out) // 1024, 'KB')


def build_videos(only=None):
    for spec in (v1(), v1b(), v3(), v4(), v5()):
        if only and spec['name'] not in only:
            continue
        for fmt in FORMATS:
            build_video(spec, fmt)


if __name__ == '__main__':
    what = sys.argv[1:] or ['banners', 'videos']
    if 'banners' in what:
        build_banners()
    if 'videos' in what:
        build_videos([w for w in what if w.startswith('V')] or None)
