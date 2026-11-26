# Zeichnet das Produktionsplan-Logo: KAMM-blauer Hintergrund, Planungstafel mit Wochenspalten und farbigen Balken
# (grün = erledigt, gelb = in Bearbeitung, blau = Freigabe – die Statusfarben der Feinplanung).
# Aufruf: python3 make_icon.py ../assets [vorschau.png]   (benötigt Pillow)
import sys
from PIL import Image, ImageDraw, ImageFilter

def lerp(a, b, t):
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(len(a)))

def hexc(h):
    h = h.lstrip('#'); return tuple(int(h[i:i+2], 16) for i in (0, 2, 4)) + (255,)

def vgrad(size, top, bottom):
    w, h = size
    g = Image.new('RGBA', size)
    d = ImageDraw.Draw(g)
    for y in range(h):
        d.line([(0, y), (w, y)], fill=lerp(top, bottom, y / max(1, h - 1)))
    return g

def render(px, simple=False):
    S = 4
    W = px * S
    k = W / 256.0
    img = Image.new('RGBA', (W, W), (0, 0, 0, 0))
    bg = vgrad((W, W), hexc('#3F51B5'), hexc('#1B2463'))
    m = Image.new('L', (W, W), 0)
    inset = 8 * k if px >= 48 else 0
    ImageDraw.Draw(m).rounded_rectangle([inset, inset, W - 1 - inset, W - 1 - inset], radius=(40 if not simple else 36) * k, fill=255)
    img.paste(bg, (0, 0), m)
    gl = Image.new('RGBA', (W, W), (255, 255, 255, 0))
    ImageDraw.Draw(gl).ellipse([-60 * k, -150 * k, 316 * k, 110 * k], fill=(255, 255, 255, 30))
    gl.putalpha(Image.composite(gl.getchannel('A'), Image.new('L', (W, W), 0), m))
    img = Image.alpha_composite(img, gl)

    def R(x0, y0, x1, y1): return [x0 * k, y0 * k, x1 * k, y1 * k]
    # Schatten der Tafel
    if not simple:
        sh = Image.new('RGBA', (W, W), (0, 0, 0, 0))
        ImageDraw.Draw(sh).rounded_rectangle(R(44, 56, 220, 214), radius=14 * k, fill=(0, 0, 30, 120))
        img = Image.alpha_composite(img, sh.filter(ImageFilter.GaussianBlur(7 * k)))
    d = ImageDraw.Draw(img)
    if simple:
        bx0, by0, bx1, by1 = 34, 40, 222, 220
        d.rounded_rectangle(R(bx0, by0, bx1, by1), radius=16 * k, fill=hexc('#FFFFFF'))
        d.rectangle(R(bx0, by0 + 8, bx1, by0 + 42), fill=hexc('#B0BCE8'))
        d.rounded_rectangle(R(bx0, by0, bx1, by0 + 26), radius=16 * k, fill=hexc('#B0BCE8'))
        bars = [(50, 132, '#4CAF50'), (92, 196, '#F2B705'), (66, 160, '#2F75B5')]
        y = 100
        for x0, x1, c in bars:
            d.rounded_rectangle(R(x0, y, x1, y + 26), radius=6 * k, fill=hexc(c))
            y += 38
    else:
        bx0, by0, bx1, by1 = 40, 48, 216, 208
        d.rounded_rectangle(R(bx0, by0, bx1, by1), radius=14 * k, fill=hexc('#FFFFFF'))
        d.rounded_rectangle(R(bx0, by0, bx1, by0 + 34), radius=14 * k, fill=hexc('#C5CEF0'))
        d.rectangle(R(bx0, by0 + 20, bx1, by0 + 34), fill=hexc('#C5CEF0'))
        # Wochenspalten
        for i in range(1, 5):
            x = bx0 + i * (bx1 - bx0) / 5
            d.line([(x * k, (by0 + 6) * k), (x * k, (by1 - 8) * k)], fill=hexc('#DCE1F2'), width=max(1, int(2 * k)))
        for i in range(5):
            x = bx0 + (i + 0.5) * (bx1 - bx0) / 5
            d.rounded_rectangle(R(x - 9, by0 + 12, x + 9, by0 + 22), radius=3 * k, fill=hexc('#2B3A8F'))
        bars = [(52, 126, '#5DB85C'), (92, 170, '#5DB85C'), (124, 200, '#F2B705'), (60, 150, '#2F75B5')]
        y = 96
        for x0, x1, c in bars:
            d.rounded_rectangle(R(x0, y, x1, y + 18), radius=5 * k, fill=hexc(c))
            y += 27
        # Heute-Linie
        d.line([(146 * k, (by0 + 38) * k), (146 * k, (by1 - 6) * k)], fill=hexc('#E53935'), width=max(1, int(3 * k)))
    return img.resize((px, px), Image.LANCZOS)

def bmp_entry(im):
    """ICO-Eintrag im klassischen BMP-Format (32 Bit mit Alphakanal, von Windows und Mono lesbar)."""
    import struct
    w, h = im.size
    px = im.convert('RGBA').load()
    rows = []
    for y in range(h - 1, -1, -1):                       # BMP: von unten nach oben
        rows.append(b''.join(struct.pack('BBBB', *(lambda p: (p[2], p[1], p[0], p[3]))(px[x, y])) for x in range(w)))
    stride = ((w + 31) // 32) * 4                         # AND-Maske, 1 Bit pro Pixel
    mask = bytearray()
    for y in range(h - 1, -1, -1):
        row = bytearray(stride)
        for x in range(w):
            if px[x, y][3] == 0:
                row[x // 8] |= 0x80 >> (x % 8)
        mask += row
    header = struct.pack('<IiiHHIIiiII', 40, w, h * 2, 1, 32, 0, len(b''.join(rows)) + len(mask), 0, 0, 0, 0)
    return header + b''.join(rows) + bytes(mask)

def png_entry(im):
    import io
    b = io.BytesIO()
    im.save(b, 'PNG')
    return b.getvalue()

def write_ico(path, images, png_from=256):
    """Mehrere Größen in eine .ico schreiben; ab png_from als PNG (Windows Vista+), darunter als BMP."""
    import struct
    datas = [png_entry(im) if im.size[0] >= png_from else bmp_entry(im) for im in images]
    out = struct.pack('<HHH', 0, 1, len(images))
    offset = 6 + 16 * len(images)
    for im, d in zip(images, datas):
        w, h = im.size
        out += struct.pack('<BBBBHHII', w % 256, h % 256, 0, 0, 1, 32, len(d), offset)
        offset += len(d)
    with open(path, 'wb') as f:
        f.write(out + b''.join(datas))

if __name__ == '__main__':
    out = sys.argv[1]
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    imgs = [render(s, simple=(s <= 32)) for s in sizes]
    # Programmsymbol der .exe (Explorer, Taskleiste, Startmenü)
    write_ico(out + '/produktionsplan.ico', imgs, png_from=256)
    # Fenstersymbol: nur BMP-Einträge, damit es auch System.Drawing.Icon überall lesen kann
    write_ico(out + '/fenster.ico', [im for s, im in zip(sizes, imgs) if s <= 64], png_from=10000)
    render(256).save(out + '/logo-256.png')
    render(512).save(out + '/logo-512.png')
    if len(sys.argv) > 2:
        # Vorschau aller Größen nebeneinander (hell und dunkel)
        pv = Image.new('RGBA', (sum(sizes) + 12 * len(sizes) + 12, 2 * 256 + 36), (255, 255, 255, 255))
        x = 12
        for s, im in zip(sizes, imgs):
            pv.paste(im, (x, 256 - s + 6), im)
            dark = Image.new('RGBA', (s, s), (32, 32, 32, 255))
            dark.alpha_composite(im)
            pv.paste(dark, (x, 2 * 256 + 24 - s))
            x += s + 12
        pv.save(sys.argv[2])
