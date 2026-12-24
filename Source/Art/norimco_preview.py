"""Quick look at norimco_mechs.py without Krita: python norimco_preview.py <folder>. Writes the same file names as the Krita script."""
import os
import sys
from concurrent.futures import ProcessPoolExecutor
from PIL import Image, ImageColor, ImageDraw
from norimco_mechs import VIEWS, LINE

Z = 2   # supersampling


def gradient(size, f):
    a, b = ImageColor.getrgb(f[0]), ImageColor.getrgb(f[1])
    g = Image.linear_gradient('L')
    if len(f) == 3: g = g.transpose(Image.ROTATE_90)
    return Image.composite(Image.new('RGB', size, b), Image.new('RGB', size, a), g.resize(size))


def draw(groups, line):
    size = (512 * Z, 512 * Z)
    pic, mask = Image.new('RGBA', size), Image.new('RGBA', size)
    dp, dm = ImageDraw.Draw(pic), ImageDraw.Draw(mask)
    r = line * Z
    for parts in groups:
        parts = [([(x * Z, y * Z) for x, y in p], f, k) for p, f, k in parts]
        for p, f, k in parts:
            for d in (dp, dm):
                d.line(p + p[:1], fill=(0, 0, 0, 255), width=2 * r)
                for x, y in p: d.ellipse((x - r, y - r, x + r, y + r), fill=(0, 0, 0, 255))
        for p, f, k in parts:
            dm.polygon(p, fill=(255, 0, 0, 255) if k else (0, 0, 0, 255))
            if isinstance(f, str): dp.polygon(p, fill=f); continue
            x0, y0 = int(min(x for x, y in p)), int(min(y for x, y in p))
            box = (int(max(x for x, y in p)) + 1 - x0, int(max(y for x, y in p)) + 1 - y0)
            m = Image.new('L', box); ImageDraw.Draw(m).polygon([(x - x0, y - y0) for x, y in p], fill=255)
            pic.paste(gradient(box, f), (x0, y0), m)
    return pic.resize((512, 512), Image.LANCZOS), mask.resize((512, 512), Image.LANCZOS)


def one(job):
    out, name, side = job
    pic, mask = draw(VIEWS[name][side], LINE[name])
    pic.save('%s/%s_%s.png' % (out, name, side)); mask.save('%s/%s_%sm.png' % (out, name, side))


if __name__ == '__main__':
    os.makedirs(sys.argv[1], exist_ok=True)
    with ProcessPoolExecutor(4) as pool: list(pool.map(one, [(sys.argv[1], n, s) for n in VIEWS for s in VIEWS[n]]))
