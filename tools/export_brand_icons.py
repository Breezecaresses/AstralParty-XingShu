"""把星枢的标志（恋的像素小人）画成各处要用的图标文件。

格子读的是 src/xs/web/figures/heroes.generated.json，和网页、启动器里画的是同一份。
标志换了颜色或样子以后重新运行一次：

    python tools/export_brand_icons.py           # 重新生成
    python tools/export_brand_icons.py --check   # 只看是不是最新的

边长是 16 的倍数时整倍放大，一格一格都清楚；别的尺寸先放得很大再按面积缩小。
程序图标四周留一圈空，不然在任务栏里比别的图标大。托盘和网页标签上的本来就小，画满。
"""
import argparse
import io
import json
import sys
from pathlib import Path

from PIL import Image

HUB = Path(__file__).resolve().parents[1] / 'AstralParty-Hub'
HEROES = HUB / 'src/xs/web/figures/heroes.generated.json'
ICONS = HUB / 'src-tauri/icons'
PUBLIC = HUB / 'public'

# 这两个和 src/xs/brand/figure.ts 里的一样。
HERO = '107'
INK = '15121f'
SIDE = 16
# 程序图标里小人占多宽。
FILL = 0.82
# 苹果主屏幕的图标不能透明，空着的地方会变成黑色，所以垫一层黄色。
YELLOW = (255, 200, 61, 255)

APP = {
    **{ICONS / name: size for name, size in {
        '32x32.png': 32, '64x64.png': 64, '128x128.png': 128, '128x128@2x.png': 256, 'icon.png': 512,
        'StoreLogo.png': 50, **{f'Square{n}x{n}Logo.png': n for n in (30, 44, 71, 89, 107, 142, 150, 284, 310)},
    }.items()},
}
PNGS = {
    ICONS / 'tray.png': 64,
    **{PUBLIC / f'favicon-{n}x{n}.png': n for n in (32, 48, 192)},
}
ICO = (16, 20, 24, 32, 40, 48, 64, 128, 256)
ICNS = (16, 32, 64, 128, 256, 512, 1024)


def cells():
    colours, body = json.loads(HEROES.read_text('utf-8'))[HERO].split('|')
    colours = [colours[at:at + 6] for at in range(0, len(colours), 6)]
    for at, sign in enumerate(body):
        if sign != '.':
            yield at % SIDE, at // SIDE, INK if sign == '#' else colours[ord(sign) - 48]


def draw(size):
    small = Image.new('RGBA', (SIDE, SIDE))
    for x, y, colour in cells():
        small.putpixel((x, y), (*bytes.fromhex(colour), 255))
    if size % SIDE == 0:
        return small.resize((size, size), Image.NEAREST)
    return small.resize((SIDE * size, SIDE * size), Image.NEAREST).resize((size, size), Image.BOX)


def roomy(size):
    """四周留一圈空的。差不多大时用整倍的，一格一格才清楚。"""
    wide = size * FILL
    whole = round(wide / SIDE) * SIDE
    inner = whole if abs(whole - wide) <= size * 0.04 else round(wide)
    # 两边留得一样多。
    inner += (size - inner) % 2
    image = Image.new('RGBA', (size, size))
    image.alpha_composite(draw(inner), ((size - inner) // 2,) * 2)
    return image


def saved(image, kind, **more):
    out = io.BytesIO()
    image.save(out, kind, **more)
    return out.getvalue()


def svg():
    paths = {}
    for x, y, colour in cells():
        paths[colour] = paths.get(colour, '') + f'M{x} {y}h1v1h-1z'
    body = ''.join(f'  <path fill="#{colour}" d="{path}"/>\n' for colour, path in paths.items())
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="512" height="512" viewBox="0 0 {SIDE} {SIDE}" '
            f'shape-rendering="crispEdges">\n{body}</svg>\n').encode()


def files():
    made = {path: saved(draw(size), 'PNG', optimize=True) for path, size in PNGS.items()}
    made |= {path: saved(roomy(size), 'PNG', optimize=True) for path, size in APP.items()}
    for path, paint in ((ICONS / 'icon.ico', roomy), (PUBLIC / 'favicon.ico', draw)):
        ico = [paint(size) for size in ICO]
        made[path] = saved(ico[-1], 'ICO', sizes=[(size, size) for size in ICO], append_images=ico[:-1])
    icns = [roomy(size) for size in ICNS]
    made[ICONS / 'icon.icns'] = saved(icns[-1], 'ICNS', append_images=icns[:-1])
    touch = Image.new('RGBA', (180, 180), YELLOW)
    touch.alpha_composite(draw(128), (26, 26))
    made[PUBLIC / 'apple-touch-icon.png'] = saved(touch.convert('RGB'), 'PNG', optimize=True)
    made[PUBLIC / 'brand/xingshu.svg'] = made[PUBLIC / 'brand/xingshu-mark.svg'] = svg()
    return made


def main():
    parser = argparse.ArgumentParser(description='生成星枢的图标文件')
    parser.add_argument('--check', action='store_true', help='只看是不是最新的，不写文件')
    check = parser.parse_args().check
    old = []
    for path, data in files().items():
        # 文字文件在 Windows 上取出来可能是另一种换行。
        now = path.read_bytes().replace(b'\r\n', b'\n') if path.suffix == '.svg' and path.exists() else path.read_bytes() if path.exists() else b''
        if now == data:
            continue
        old.append(path.relative_to(HUB).as_posix())
        if not check:
            path.write_bytes(data)
    print(*(f'{"不是最新的" if check else "写好"}：{name}' for name in old), sep='\n') if old else print('都是最新的')
    return 1 if check and old else 0


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    sys.exit(main())
