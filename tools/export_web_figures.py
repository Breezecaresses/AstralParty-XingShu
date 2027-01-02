"""把图鉴里的角色小头像和地图小图读成一格一格的颜色，给网页画小人用。

网页上代表一个角色、一张地图的方块，都是照这里存下来的格子画的（src/xs/web/figures）。
筹码用的是图鉴里现成的小图标，这里只记每个筹码是哪一张，网页就不用载入整份图鉴。
图鉴里多了角色或地图以后重新运行一次：

    python tools/export_web_figures.py           # 重新生成
    python tools/export_web_figures.py --check   # 只看是不是最新的

回放里的怪物不在图鉴里，要从游戏里取出来的头像图读。游戏出了新怪物，先更新
replayMonsterPortraits.generated.json，再带上放头像图（UT_AccountHeadShot_*.png）的文件夹：

    python tools/export_web_figures.py --monsters <头像图的文件夹>

一条的写法是“颜色|格子”：颜色每 6 个字一种；格子从左上角一行一行往下，点是空着的，# 是描边，
其余的字减去 '0' 就是第几种颜色。
"""
import argparse
import json
import re
import sys
from pathlib import Path

from PIL import Image

HUB = Path(__file__).resolve().parents[1] / 'AstralParty-Hub'
CATALOG = HUB / 'public/catalog'
OUT = HUB / 'src/xs/web/figures'
NAMES = HUB / 'src/shared/gameCatalog.generated.json'
TABLES = Path(__file__).resolve().parents[1] / 'XingShu-Dev/build/catalog/tables.json'
FOES = HUB / 'src/pages/player/replay/replayMonsterPortraits.generated.json'

SIDE = 16
# 200×200 的小头像里，16×16 格画在这个范围：左、上、宽、高。别的大小按比例算。
HEAD = (19.9, 23.0, 159.52, 161.92)
MAP_SIDE = 30


def light(colour):
    red, green, blue = colour
    return (0.299 * red + 0.587 * green + 0.114 * blue) / 255


def pack(cells):
    """差不多的颜色合成一种，用得最多的那种算数。cells 是一行行的颜色，None 是空着的，'#' 是描边。"""
    count = {}
    for row in cells:
        for cell in row:
            if isinstance(cell, tuple):
                count[cell] = count.get(cell, 0) + 1
    palette, known = [], {}
    for colour in sorted(count, key=lambda one: (-count[one], one)):
        near = next((i for i, one in enumerate(palette) if max(abs(a - b) for a, b in zip(one, colour)) <= 8), None)
        if near is None:
            near = len(palette)
            palette.append(colour)
        known[colour] = near
    text = ''.join('.' if cell is None else '#' if cell == '#' else chr(48 + known[cell]) for row in cells for cell in row)
    return ''.join('%02x%02x%02x' % colour for colour in palette) + '|' + text


def middle(values):
    return sorted(values)[len(values) // 2]


def head(path):
    """每一格取正中间 3×3 个点。画的时候线条正好压在格子上，取中间最准。"""
    image = Image.open(path).convert('RGBA')
    if image.width != image.height or image.width < 160:
        raise ValueError(f'{path.name} 不是正方形，或者太小，取不准格子')
    left, top, width, height = (one * image.width / 200 for one in HEAD)
    cells = []
    for y in range(SIDE):
        row = []
        for x in range(SIDE):
            cx, cy = round(left + (x + 0.5) * width / SIDE), round(top + (y + 0.5) * height / SIDE)
            box = [image.getpixel((cx + dx, cy + dy)) for dy in (-1, 0, 1) for dx in (-1, 0, 1)]
            solid = [one[:3] for one in box if one[3] >= 128]
            if len(solid) < 5:
                row.append(None)
                continue
            colour = tuple(middle([one[i] for one in solid]) for i in range(3))
            row.append('#' if light(colour) < 0.05 else colour)
        cells.append(row)
    return pack(cells)


def shrink(image, side, colours):
    """缩成 side×side 格，外面描一圈边，和小人是一样的画法。"""
    inner = side - 2
    small = image.resize((inner, inner), Image.BOX, reducing_gap=None)
    solid = {(x, y) for y in range(inner) for x in range(inner) if small.getpixel((x, y))[3] >= 128}
    points = sorted(solid)
    line = Image.new('RGB', (len(points), 1))
    for i, point in enumerate(points):
        red, green, blue, alpha = small.getpixel(point)
        grey = (red + green + blue) / 3
        # 缩小以后颜色会发灰，补回一点。
        line.putpixel((i, 0), tuple(max(0, min(255, round(grey + (value - grey) * 1.3))) for value in (red, green, blue)))
    line = line.quantize(colours, method=Image.MEDIANCUT, dither=Image.NONE).convert('RGB')
    picked = {point: line.getpixel((i, 0)) for i, point in enumerate(points)}
    edge = {(x + dx, y + dy) for x, y in solid for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))} - solid
    return pack([[picked.get((x, y), '#' if (x, y) in edge else None) for x in range(-1, inner + 1)] for y in range(-1, inner + 1)])


def place(path):
    """沙盘图下面五分之一是写着名字的底座，不要。"""
    image = Image.open(path).convert('RGBA')
    left, top, right, bottom = image.getchannel('A').point(lambda value: 255 if value > 40 else 0).getbbox()
    bottom = top + round((bottom - top) * 0.8)
    side = max(right - left, bottom - top)
    square = Image.new('RGBA', (side, side))
    square.paste(image.crop((left, top, right, bottom)), ((side - right + left) // 2, side - bottom + top))
    return [shrink(square, SIDE, 20), shrink(square, MAP_SIDE, 40)]


def foes(folder):
    """怪物索引里写着的每一张。来帮忙的角色也记在里面，用的是图鉴里角色自己的头像，不用再读。"""
    rows = {}
    for name in sorted({one['image'] for one in json.loads(FOES.read_text('utf-8'))}):
        if (CATALOG / f'{name}.webp').is_file():
            continue
        found = sorted(folder.rglob(f'{name}.png'))
        if len(found) != 1:
            raise SystemExit(f'{name}.png ' + ('有好几张，文件夹里只能放同一个版本、同一个渠道的' if found else '没有找到'))
        rows[name] = head(found[0])
    return rows


def write(name, rows):
    body = ',\n'.join(f'  {json.dumps(str(key))}: {json.dumps(rows[key], ensure_ascii=False)}' for key in sorted(rows))
    return OUT / name, '{\n' + body + '\n}\n'


def mutators_manifest(catalog_data):
    """Compact mutator manifest for Web SPA stats, replays, and match history."""
    table_infos = {}
    pool_members = {}
    if TABLES.is_file():
        tables = json.loads(TABLES.read_text('utf-8'))
        for row in tables.get('Mutator', {}).get('Infos', []):
            table_infos[row['Id']] = row
        for pool in tables.get('Mutator', {}).get('Pools', []):
            pid = int(pool['Id'])
            for item in pool.get('MutatorPoolConfigureItems', []):
                mid = int(item['MutatorId'])
                pool_members.setdefault(mid, []).append(pid)

    items = {}
    for m in sorted(catalog_data.get('mutators', []), key=lambda r: r['id']):
        mid = int(m['id'])
        img = m.get('image', '')
        info = table_infos.get(mid, {})
        mtypes = [int(x) for x in info.get('MutatorType', [])]
        tone = next((x for x in mtypes if 2 <= x <= 6), 4)
        core = any(x >= 8 for x in mtypes)
        pools = sorted(set(pool_members.get(mid, [])))
        items[str(mid)] = {
            'id': mid,
            'name': m.get('name', ''),
            'desc': m.get('description', ''),
            'image': img[len('UT_Mutator_'):] if img.startswith('UT_Mutator_') else img,
            'tone': tone,
            'core': core,
            'pools': pools,
        }

    level_keys = ['normal', 'hard', 'nightmare', 'crazy', 'extreme']
    map_pools = {}
    for mp in catalog_data.get('maps', []):
        mid = int(mp['id'])
        by_level = {}
        for diff in mp.get('difficulties', []):
            idx = int(diff.get('index', 0))
            pool_ids = [int(p) for p in diff.get('mutatorPool', []) if int(p) > 0]
            if pool_ids and 0 <= idx < len(level_keys):
                by_level[level_keys[idx]] = pool_ids
        if by_level:
            map_pools[str(mid)] = by_level

    pool_list = {}
    for mid, pids in pool_members.items():
        for pid in pids:
            pool_list.setdefault(str(pid), []).append(mid)
    for pid in pool_list:
        pool_list[pid] = sorted(set(pool_list[pid]))

    payload = {
        'items': items,
        'pools': {k: pool_list[k] for k in sorted(pool_list, key=int)},
        'mapPools': {k: map_pools[k] for k in sorted(map_pools, key=int)},
    }
    return OUT / 'mutators.generated.json', json.dumps(payload, ensure_ascii=False, indent=2) + '\n'


def number(path):
    return int(re.search(r'(\d+)$', path.stem).group(1))


def main():
    parser = argparse.ArgumentParser(description='把图鉴里的角色小头像和地图小图读成格子')
    parser.add_argument('--check', action='store_true', help='只看是不是最新的，不写文件')
    parser.add_argument('--monsters', type=Path, metavar='文件夹', help='连怪物一起做，写上放头像图的文件夹')
    args = parser.parse_args()
    # 70901 是 101 号角色，709301 是 301 号。
    heroes = {}
    for path in CATALOG.glob('UT_AccountHeadShot_709*.webp'):
        tail = int(path.stem[len('UT_AccountHeadShot_709'):])
        heroes[tail if tail > 100 else 100 + tail] = head(path)
    maps = {number(path): place(path) for path in CATALOG.glob('UT_MapPreview_*.webp')}
    catalog_data = json.loads(NAMES.read_text('utf-8'))
    chips = {chip['id']: chip['image'][len('UT_Relic_'):] for chip in catalog_data['chips'] if chip['image'].startswith('UT_Relic_')}
    files = [
        write('heroes.generated.json', heroes),
        write('maps.generated.json', maps),
        write('chips.generated.json', chips),
        mutators_manifest(catalog_data),
    ]
    if args.monsters:
        files.append(write('../../replay/monsters.generated.json', foes(args.monsters)))
    stale = []
    for path, text in files:
        if path.is_file() and path.read_text('utf-8') == text:
            continue
        stale.append(path.name)
        if not args.check:
            path.write_text(text, 'utf-8', newline='\n')
    print(f'角色 {len(heroes)} 个，地图 {len(maps)} 张，筹码 {len(chips)} 个，畸变 {len(catalog_data.get("mutators", []))} 个；' + ('、'.join(stale) + (' 要重新生成' if args.check else ' 已重新生成') if stale else '都是最新的'))
    return 1 if args.check and stale else 0


if __name__ == '__main__':
    sys.exit(main())
