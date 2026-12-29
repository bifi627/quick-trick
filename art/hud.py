"""Draws the pictures of the HUD and the menus, painted wood under fresh snow, into Unity/Assets/_Game/UI/Wood. One pixel is one of a screen 1080 wide.

Needs Pillow (pip install pillow) and Chrome or another Chromium browser, which turns the drawings (SVG) into pictures:
    BROWSER="<path>" python art/hud.py [folder]
Hud.uss stretches Plate, Sign*, Goal and Board* between their outer parts (9-slice), so those have a straight middle.

Rubik-Black.ttf beside them is Rubik from Google Fonts (OFL.txt), made with fontTools: weight 900 of the variable font, only Latin and Cyrillic
letters, and its digits of equal width ("tnum") in the place of the usual ones, or a number would jitter while it counts.
"""
import base64
import math
import os
import random
import subprocess
import sys
import tempfile

from PIL import Image

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), '../Unity/Assets/_Game/UI/Wood')
BROWSER = os.environ.get('BROWSER', 'C:/Program Files/Google/Chrome/Application/chrome.exe')

# ---------------------------------------------------------------- drawing
A = {}
def svg(n, w, h, body): A[n] = (w, h, f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}">{body}</svg>')
def el(d, f='none', e=''): return f'<path d="{d}" fill="{f}" {e}/>'
def line(d, c, w, e=''): return f'<path d="{d}" fill="none" stroke="{c}" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round" {e}/>'
def rr(x, y, w, h, r): return f'M{x+r} {y} H{x+w-r} Q{x+w} {y} {x+w} {y+r} V{y+h-r} Q{x+w} {y+h} {x+w-r} {y+h} H{x+r} Q{x} {y+h} {x} {y+h-r} V{y+r} Q{x} {y} {x+r} {y}Z'
uid = 0
def ident():
    global uid; uid += 1; return f'i{uid}'
def grad(*c, y0=0, y1=1):
    i = ident(); return i, f'<linearGradient id="{i}" x1="0" y1="{y0}" x2="0" y2="{y1}">' + ''.join(f'<stop offset="{o}" stop-color="{k}"/>' for o, k in c) + '</linearGradient>'
def fill(d, *c, e=''):
    i, g = grad(*c); return g + el(d, f'url(#{i})', e)
def clip(d, body):
    i = ident(); return f'<clipPath id="{i}"><path d="{d}"/></clipPath><g clip-path="url(#{i})">{body}</g>'
def blur(b, s):
    i = ident(); return f'<filter id="{i}" x="-50%" y="-50%" width="200%" height="200%"><feGaussianBlur stdDeviation="{s}"/></filter><g filter="url(#{i})">{b}</g>'
def at(x, y, b, e=''): return f'<g transform="translate({x} {y}) {e}">{b}</g>'
def smooth(p, closed=True, k=1 / 6):
    """A curve through all points."""
    n = len(p); d = f'M{p[0][0]:.1f} {p[0][1]:.1f}'
    for i in range(n if closed else n - 1):
        a, b, c, e = (p[(i + j) % n] if closed else p[max(0, min(n - 1, i + j))] for j in (-1, 0, 1, 2))
        d += f' C{b[0]+(c[0]-a[0])*k:.1f} {b[1]+(c[1]-a[1])*k:.1f} {c[0]-(e[0]-b[0])*k:.1f} {c[1]-(e[1]-b[1])*k:.1f} {c[0]:.1f} {c[1]:.1f}'
    return d + ('Z' if closed else '')
def poly(p): return 'M' + ' L'.join(f'{x:.1f} {y:.1f}' for x, y in p) + 'Z'
HEART = 'M50 90 C20 68 6 50 6 32 C6 17 17 8 29 8 C38 8 46 13 50 21 C54 13 62 8 71 8 C83 8 94 17 94 32 C94 50 80 68 50 90 Z'
CRACK = 'M52 10 L42 34 L58 46 L44 62 L52 96'
def spark(x, y, q, f='#fff', ink=None):
    d = f'M{x} {y-q} Q{x+q*.16} {y-q*.16} {x+q} {y} Q{x+q*.16} {y+q*.16} {x} {y+q} Q{x-q*.16} {y+q*.16} {x-q} {y} Q{x-q*.16} {y-q*.16} {x} {y-q}Z'
    return (line(d, ink, 7) if ink else '') + el(d, f)

# ---------------------------------------------------------------- snow
def snow(d, rim='#7ea9e4', edge='#a9c9f5', drop=4.5):
    return el(d, rim, f'stroke="{rim}" stroke-width="3" stroke-linejoin="round" transform="translate(0 {drop})"') + el(d, '#fff', f'stroke="{edge}" stroke-width="1.6"') \
        + clip(d, at(0, 1, blur(line(d, '#a9c8f6', 7), 2.4)) + at(0, -5, el(d, '#fff')))
def cap(w, L, R, top, bot, l, r):
    """Lumps only in the outer slices; between l and w-r it is straight, so it can stretch. L, R: (outline going up, outline coming back), R from its own right edge."""
    m = [(l, top), (l + 10, top), (w - r - 10, top), (w - r, top)]; b = [(w - r, bot), (w - r - 10, bot), (l + 10, bot), (l, bot)] # so the slices are l+10 and r+10
    return smooth(L[0] + m + [(w - x, y) for x, y in R[0]] + [(w - x, y) for x, y in R[1]] + b + L[1])
# a slab that slid to one side and hangs over the end of the board
WL = ([(-1, 24), (4, 9), (18, 3), (34, 2), (50, 6), (60, 9)], [(58, 25), (46, 23), (36, 26), (30, 36), (22, 38), (14, 33), (8, 36), (2, 33)])
WR = ([(60, 8), (46, 3), (30, 2), (14, 7), (3, 18), (0, 34)], [(3, 50), (10, 57), (17, 50), (19, 38), (27, 31), (36, 34), (44, 30), (54, 25)])

# ---------------------------------------------------------------- wood
WI = '#2b1408'; WOOD = ('#8a5330', '#6e3f22', '#40210f')
def grain(w, h, y0, dark, light, seed, step=13, l=70, r=70):
    q = random.Random(seed); o = ''; y = y0 + 8
    while y < h:
        a, b = q.uniform(-4, 4), q.uniform(-4, 4); o += line(smooth([(-4, y + a), (l * .5, y + b), (l, y), (w - r, y), (w - r * .5, y - b), (w + 4, y + a)], False), dark, q.choice((2, 3, 3.6)), 'opacity=".5"')
        if q.random() < .6: o += line(f'M{q.uniform(4,l*.4):.0f} {y+5:.1f} H{q.uniform(l*.5,l*.9):.0f}', light, 2, 'opacity=".16"') + line(f'M{w-q.uniform(l*.5,l*.9):.0f} {y+6:.1f} H{w-q.uniform(6,l*.3):.0f}', light, 2, 'opacity=".16"')
        y += step * q.uniform(.8, 1.2)
    return o
def knot(x, y, c, s=1): return ''.join(f'<ellipse cx="{x}" cy="{y}" rx="{a*s}" ry="{b*s}" fill="{f}" stroke="{c}" stroke-width="2.4"/>' for a, b, f in ((11, 6.5, 'none'), (5, 3, c)))
def nail(x, y, r=6): return f'<circle cx="{x}" cy="{y+1.5}" r="{r+2}" fill="{WI}"/><circle cx="{x}" cy="{y}" r="{r}" fill="#9fb0c4"/><circle cx="{x-r*.3}" cy="{y-r*.35}" r="{r*.45}" fill="#f1f6fc"/>'
def board(sil, w, h, c, ink, seed, low=8, extra='', dark=None, light=None, step=13):
    dark = dark or c[2]; light = light or '#ffd9a8'
    return el(sil, ink, f'stroke="{ink}" stroke-width="7" stroke-linejoin="round"') + at(0, low, el(sil, ink, f'stroke="{ink}" stroke-width="7" stroke-linejoin="round"')) + at(0, low, el(sil, c[2])) + fill(sil, (0, c[0]), (1, c[1])) \
        + clip(sil, grain(w, h, 0, dark, light, seed, step) + extra + line(sil, light, 5, 'opacity=".38"'))
def sawn(x, y, w, h, j): # an end that was cut by hand: slightly out of true, small notches
    return poly([(x + 5, y), (x + w - 4, y + 1), (x + w, y + 6), (x + w - 2, y + h * .42), (x + w + 1, y + h * .5), (x + w - 1, y + h - 5), (x + w - 6, y + h), (x + 7, y + h - 1), (x + 1, y + h - 7), (x + 3, y + h * .62), (x, y + h * .5), (x + 1, y + 6)])

# ---------------------------------------------------------------- the pictures
W, H = 272, 214
PW, PH = 112, 118
SW, SH = 156, 146
def pausebars(ink, c='#fff'): return ''.join(el(rr(x, 47 + d, 17, 40, 6), k, 'opacity="%s"' % o) for d, k, o in ((5, ink, .55), (0, c, 1)) for x in (34, 61))
def burst(cx, cy, R, r, n, ph=0, sq=.9): return [(cx + (R if i % 2 == 0 else r) * math.cos(ph + math.pi * i / n), cy + (R if i % 2 == 0 else r) * math.sin(ph + math.pi * i / n) * sq) for i in range(2 * n)]
def tint(d, ink, lip, top, bot, extra, sw=9, low=8): # only greys: the colour of the step is multiplied in
    return el(d, ink, f'stroke="{ink}" stroke-width="{sw+7}" stroke-linejoin="round"') + el(d, ink, f'stroke="{ink}" stroke-width="{sw+7}" stroke-linejoin="round" transform="translate(0 {low})"') \
        + el(d, lip, f'stroke="{lip}" stroke-width="{sw}" stroke-linejoin="round" transform="translate(0 {low-1})"') + el(d, top, f'stroke="{top}" stroke-width="{sw}" stroke-linejoin="round"') + clip(d, fill(d, (0, top), (1, bot)) + extra)
def heart(w, ink, base, lo, hi, socket, edge):
    k = w / 112
    a = line(HEART, ink, 13, 'transform="translate(6 5)"') + el(HEART, ink, 'transform="translate(6 5)"')
    svg('Heart', w, w, f'<g transform="scale({k})">' + a + el(HEART, lo, 'transform="translate(6 5)"') + el(HEART, base, 'transform="translate(8 3.5) scale(.96 .9)"')
        + f'<ellipse cx="33" cy="29" rx="13" ry="8" fill="{hi}" transform="rotate(-32 33 29)"/>' + '</g>')
    svg('HeartLost', w, w, f'<g transform="scale({k})">' + a + el(HEART, socket, 'transform="translate(6 5)"') + at(6, 5, line(HEART, edge, 5) + line(CRACK, edge, 7)) + '</g>')
# the heart that breaks in the moment it is lost: two halves apart
def brk(ink, base, lo):
    a = 'M52 10 L42 34 L58 46 L44 62 L50 90 C20 68 6 50 6 32 C6 17 17 8 29 8 C38 8 46 11 52 10Z'; b = 'M54 14 C58 9 64 8 71 8 C83 8 94 17 94 32 C94 50 80 68 52 89 L46 63 L60 46 L44 34Z'
    f = lambda p, t: f'<g transform="{t}">' + line(p, ink, 13) + el(p, ink) + el(p, lo) + clip(p, at(2, -6, el(p, base))) + '</g>'
    svg('HeartBreak', 116, 100, f'<g transform="translate(9 3) scale(.88)">' + f(a, 'rotate(-13 40 90)') + f(b, 'translate(12 0) rotate(13 60 90)') + '</g>')
def coin(n, w, ink): # the diamond is on the coins of the track too; a star is not
    k = w / 112; q = 'M56 26 L74 53 L56 80 L38 53Z'
    svg(n, w, w, f'<g transform="scale({k})"><circle cx="56" cy="57" r="54" fill="{ink}"/><circle cx="56" cy="59" r="45" fill="#a85604"/><circle cx="56" cy="53" r="45" fill="#ffb21c"/><circle cx="56" cy="53" r="34" fill="#d87d06"/><circle cx="56" cy="55" r="32" fill="#f39a0d"/>'
        + el(q, '#a85604', 'transform="translate(0 4)"') + el(q, '#ffd65c') + el('M56 26 L74 53 H38Z', '#ffe99a') + line('M22 36 A40 40 0 0 1 48 15', '#fff3c0', 7) + '</g>')
def chev(c, y=0): return ''.join(line(f'M{24} {38+dy+y} L36 {27+dy+y} L48 {38+dy+y}', c, 9) for dy in (0, 15))
def badge(n, d, dd, ink, c, lo, extra=''): svg(n, 72, 74, ''.join(at(0, y, el(k, f, f'stroke="{f}" stroke-width="{w}" stroke-linejoin="round"')) for k, f, w, y in ((d, ink, 9, 3), (d, ink, 9, 0), (d, '#fff', 3, 0), (dd, lo, 0, 2), (dd, c, 0, 0))) + extra + at(6, 4, f'<g transform="scale(.83)">{chev("#fff", -3)}</g>'))
def thin(w, k=.62): return f'<g transform="translate(0 0) scale({k})">' + snow(cap(w / k, WL, WR, 9, 24, 66, 62)) + '</g>'
svg('Plate', 190, 112, board(sawn(5, 15, 180, 82, 0), 190, 112, WOOD, WI, 4, extra=knot(30, 78, '#40210f')) + nail(22, 58, 5) + nail(168, 60, 5) + snow(cap(190, WL, WR, 8, 23, 70, 66)))
def sign(n, c, ink, light, seed, extra=''):
    a = sawn(20, 60, 212, 138, 0); b = sawn(5, 16, 242, 60, 0)
    f = 'M34 86 L218 84 L220 180 L33 181Z'
    s = board(a, 252, 206, c, ink, seed + 1, 7, light=light) + el(f, ink, f'stroke="{ink}" stroke-width="7" stroke-linejoin="round"') + fill(f, (0, '#ffffff'), (1, '#f0ece2')) + clip(f, ''.join(line(f'M{x0} {y} H{x1}', '#e4ddd0', 2.4) for x0, y, x1 in ((36, 112, 74), (170, 126, 216), (36, 156, 60), (150, 170, 214), (40, 172, 90))) + line('M34 86 H220', '#cfc4b0', 7))
    s += at(0, 0, board(b, 252, 90, c, ink, seed, 6, light=light, step=12) + nail(24, 53, 5) + nail(228, 51, 5))
    svg(n, W, H, at(9, 0, s + snow(cap(252, WL, WR, 9, 25, 70, 66)) + extra))
GW = ('#1f9a55', '#0c6e3a', '#04391d'); RW = ('#c93a45', '#9d2030', '#560d17')
sign('Sign', WOOD, WI, '#ffd9a8', 7)
sign('SignGood', GW, '#04290f', '#a8ffc0', 7, extra=spark(238, 182, 21, '#fff', '#04290f') + spark(210, 199, 10, '#fff', '#04290f') + spark(14, 140, 14, '#fff', '#04290f'))
# broken: both boards are splintered, the upper one hangs from its left nail
R2 = '#33060d'; a = 'M25 62 L228 62 L232 70 L230 104 L214 112 L236 122 L220 134 L233 146 L230 194 L150 197 L142 184 L130 197 L27 196 L20 188Z'; f = 'M34 86 L218 84 L219 110 L206 114 L220 122 L212 134 L220 146 L220 180 L33 181Z'
b = 'M10 20 L176 16 L190 24 L180 32 L206 36 L188 46 L202 54 L184 62 L190 74 L12 78 L6 70 L8 48 L5 28Z'
s = board(a, 252, 206, RW, R2, 8, 7, light='#ffb9b0') + el(f, R2, f'stroke="{R2}" stroke-width="7" stroke-linejoin="round"') + fill(f, (0, '#ffffff'), (1, '#f0ece2')) + line('M219 110 L188 118 M220 146 L196 140', R2, 4)
s += at(0, 0, board('M212 26 L238 14 L250 20 L247 72 L232 70 L222 62 L228 52 L210 46 L224 36Z', 252, 90, RW, R2, 9, 5, light='#ffb9b0'), 'rotate(20 236 44) translate(-2 2)')
s += at(0, 0, board(b, 252, 90, RW, R2, 7, 6, light='#ffb9b0', step=12) + nail(24, 53, 5), 'rotate(2 24 53)')
svg('SignBad', W, H, at(9, 0, s + snow(smooth([(4, 32), (8, 18), (22, 11), (44, 11), (64, 16), (56, 24), (40, 24), (30, 32), (18, 32), (10, 40)]))))
OW = ('#ff8f38', '#e8640f', '#8a3404')
svg('Pause', PW, PH, board(sawn(5, 15, 102, 88, 0), PW, PH, OW, WI, 5, extra='', light='#ffe2b8') + pausebars('#6b2200') + snow(smooth([(0, 24), (5, 8), (22, 2), (44, 5), (62, 5), (82, 1), (102, 7), (111, 22), (112, 42), (106, 54), (99, 49), (96, 36), (86, 28), (72, 31), (58, 25), (42, 28), (32, 37), (22, 33), (10, 36), (2, 32)])))
q = random.Random(3); d = poly([(x + q.uniform(-1.5, 1.5), y + q.uniform(-1.5, 1.5)) for x, y in burst(78, 70, 66, 46, 9, -math.pi / 2)])
svg('Star', SW, SH, tint(d, '#22140c', '#8c8c8c', '#ffffff', '#e4e4e4', grain(SW, SH, 0, '#a8a8a8', '#ffffff', 6, 15, 60, 60) + line(d, '#ffffff', 6, 'opacity=".7"'), sw=5, low=8))
svg('StarSnow', 90, 46, snow(smooth([(4, 32), (12, 22), (26, 16), (38, 5), (54, 3), (62, 10), (78, 14), (87, 24), (80, 32), (70, 27), (60, 29), (50, 22), (38, 25), (30, 32), (18, 33), (12, 40)]), drop=4))
heart(64, WI, '#f03a4c', '#b81a30', '#ffb9b0', '#40210f', '#b98256'); brk(WI, '#f03a4c', '#b81a30'); coin('Coin', 88, WI)
d = poly(burst(36, 35, 29, 29, 4, math.pi / 8, 1)); dd = poly(burst(36, 35, 23, 23, 4, math.pi / 8, 1)); badge('Boost', d, dd, '#04290f', '#17a052', '#0c6e3a', clip(dd, grain(72, 72, 0, '#0c6e3a', '#a8ffc0', 5, 12, 30, 30)))
# goals: arrows of a signpost, they point at the piste
s = poly([(26, 9), (123, 8), (125, 60), (27, 61), (5, 35)]); svg('Goal', 130, 74, board(s, 130, 74, WOOD, WI, 12, 5, step=11) + nail(34, 37, 4) + at(22, 0, thin(104, .5)))

# ---------------------------------------------------------------- the menus: a blue cabin
# Paint: light, dark, the lip below; then its outline and the light in the grain
WHITE = (('#ffffff', '#e6eef8', '#8ea6c4'), '#24405f', '#ffffff')
ORANGE = (('#ff8f38', '#e8640f', '#8a3404'), WI, '#ffe2b8')
BLUE = (('#4a9be0', '#2a70bd', '#123b6e'), '#0b2036', '#cfeaff')
NAVY = ('#2f5f9a', '#234a7c', '#11284a'); FRAME = '#0b1c33'
def plank(n, paint): # a button
    c, ink, light = paint; w, h = 260, 140
    svg(n, w, h, board(sawn(6, 16, w - 12, h - 30, 0), w, h, c, ink, 21, 8, light=light) + nail(24, h * .55, 5) + nail(w - 24, h * .55, 5) + snow(cap(w, WL, WR, 8, 23, 70, 66)))
def card(n, paint): # a large button of two boards
    c, ink, light = paint; w, h = 300, 290
    svg(n, w, h, board(sawn(12, 128, w - 26, 142, 0), w, h, c, ink, 32, 9, light=light) + board(sawn(6, 18, w - 12, 124, 0), w, h, c, ink, 31, 7, light=light)
        + ''.join(nail(x, y, 6) for x in (30, w - 32) for y in (80, 200)) + snow(cap(w, WL, WR, 9, 25, 70, 66)))
for name, paint in (('White', WHITE), ('Orange', ORANGE), ('Blue', BLUE)): plank('Board' + name, paint)
card('BoardCardWhite', WHITE); card('BoardCardOrange', ORANGE)
svg('BoardSquare', 124, 130, board(sawn(6, 18, 112, 94, 0), 124, 130, WHITE[0], WHITE[1], 5, light=WHITE[2])
    + snow(smooth([(0, 26), (5, 9), (24, 2), (48, 5), (68, 5), (91, 1), (113, 7), (123, 24), (124, 46), (117, 59), (109, 54), (106, 39), (95, 30), (80, 34), (64, 27), (46, 31), (35, 41), (24, 36), (11, 39), (2, 35)])))
def wall(n, w, h, k, seed): # as wide as on the screen; only its height stretches, along the boards
    q = random.Random(seed); pw = (w - 16) / k; y0 = 20; sil = rr(8, y0, w - 16, h - y0 - 16, 14)
    b = ''.join(at(0, y, el(sil, FRAME, f'stroke="{FRAME}" stroke-width="16"')) for y in (0, 8))
    for i in range(k):
        x = 8 + i * pw; p = rr(x + 1.5, y0, pw - 3, h - y0 - 16, 8)
        b += el(p, FRAME, f'stroke="{FRAME}" stroke-width="9"') + el(p, NAVY[1]) + clip(p, f'<g transform="translate({x+pw} 0) rotate(90)">{grain(h, pw, 0, NAVY[2], "#bcd9ff", seed + i, 15, 150, 150)}</g>'
            + el(p, '#000', f'opacity="{q.choice((0, 0, .07, .12))}"') + line(f'M{x+4} {y0} V{h}', '#fff', 4, 'opacity=".18"'))
    for y, s, c in ((0, 34, FRAME), (0, 24, WHITE[0][1]), (-3, 12, WHITE[0][0])): b += el(rr(20, y0 + 14 + y, w - 40, h - y0 - 44, 12), 'none', f'stroke="{c}" stroke-width="{s}"')
    svg(n, w, h, b + snow(smooth([(-1, 44), (6, 16), (40, 6), (120, 12), (210, 3), (330, 12), (450, 4), (580, 11), (700, 2), (820, 12), (w - 60, 5), (w - 12, 12), (w, 42), (w - 2, 70), (w - 16, 78), (w - 28, 60), (w - 60, 36),
        (w - 130, 44), (w - 210, 29), (w - 330, 38), (w - 450, 28), (w - 580, 42), (w - 640, 54), (w - 690, 36), (170, 30), (90, 44), (50, 64), (30, 76), (14, 60)]), drop=6))
wall('BoardWall', 960, 620, 8, 5)
f = rr(8, 8, 184, 102, 6); svg('BoardSheet', 200, 118, el(rr(6, 6, 188, 106, 8), FRAME, f'stroke="{FRAME}" stroke-width="6"') + fill(f, (0, '#ffffff'), (1, '#f0ece2')) + clip(f, line('M8 11 H192', '#cfc4b0', 7)))
with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), '../Unity/Assets/_Game/UI/Wood/Rubik-Black.ttf'), 'rb') as file: font = base64.b64encode(file.read()).decode()
def logo(e): return ''.join(f'<text x="{x}" y="{y}" {e if e else f'fill="{c}"'}>{t}</text>' for x, y, t, c in ((410, 190, 'QUICK', '#ffffff'), (410, 356, 'TRICK', '#ff9a3d')))
svg('Logo', 820, 460, f'<style>@font-face{{font-family:R;src:url(data:font/ttf;base64,{font})}}</style><g transform="rotate(-4 410 230)" font-family="R" font-size="186" text-anchor="middle">'
    + ''.join(at(0, y, logo(f'fill="{FRAME}" stroke="{FRAME}" stroke-width="40" stroke-linejoin="round"')) for y in (14, 0)) + logo('') + '</g>')

# ---------------------------------------------------------------- the HUD again: last, so that the pictures above stay the same to the pixel
# where the steering zone ends: a peg from beyond the left edge. Its tip is at half the height, which Hud.uss puts on the end of the zone.
s = poly([(-8, 21), (74, 20), (100, 39), (75, 58), (-8, 57)]); svg('Peg', 84, 62, f'<g transform="scale({62/78})">' + board(s, 106, 78, WOOD, WI, 14, 4, step=10) + nail(78, 41, 3.5)
    + snow(smooth([(-8, 28), (-8, 11), (12, 5), (32, 9), (54, 5), (72, 10), (84, 22), (80, 30), (70, 26), (60, 27), (52, 35), (43, 35), (35, 27), (22, 28), (12, 34), (2, 30)]), drop=3) + '</g>')

# ---------------------------------------------------------------- all on one page, which is then cut
page, y = '<style>body{margin:0;background:transparent}svg{position:absolute;left:0}</style>', 0
places = {}
for name, (w, h, s) in A.items():
    places[name] = (0, y, w, y + h)
    page += s.replace('<svg ', f'<svg style="top:{y}px" ', 1)
    y += h + 8
with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as folder:
    html, png = os.path.join(folder, 'hud.html'), os.path.join(folder, 'hud.png')
    with open(html, 'w', encoding='utf8') as file: file.write(page)
    subprocess.run([BROWSER, '--headless', '--disable-gpu', '--hide-scrollbars', '--force-device-scale-factor=1', '--default-background-color=00000000', f'--user-data-dir={folder}/profile',
                    f'--window-size=1000,{y}', f'--screenshot={png}', 'file:///' + html.replace(os.sep, '/')], check=True, capture_output=True)
    with Image.open(png) as image: sheet = image.convert('RGBA')
for name, box in places.items(): sheet.crop(box).save(os.path.join(OUT, name + '.png'))
print(len(places), 'pictures in', os.path.abspath(OUT))
