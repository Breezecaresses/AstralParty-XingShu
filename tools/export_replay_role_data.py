"""Export official character tags, relic weights and monster portrait keys for replays.

python -B tools/export_replay_role_data.py --config-bundle <GameData_CN bundle> [--check]

Use the unmodified Steam CN bundle referenced by the local Addressables catalog.
The role data records its own digest because the encyclopedia can lag a hotfix.
"""
import argparse
import hashlib
import json
import re
from pathlib import Path

from export_game_catalog import ROOT, SCHEMA, extract

SRC = ROOT / 'AstralParty-Hub/src'
REPLAY = SRC / 'pages/player/replay'
# Steam CN 3.3.0 GameData_CN, bundle c93e0fa9c3853eb790aaf14223731604.
HOTFIX = ('3.3.0', '4a0715c43e6a07bae29a92498c68020070ea73705e4f17dcb31a82975529d181')


def by_id(rows):
    result = {row['Id']: row for row in rows}
    if len(result) != len(rows):
        raise ValueError('Duplicate ID in official tables')
    return result


def monster_portraits(tables):
    monsters = by_id(tables['Monster']['Infos'])
    names = by_id(tables['STRMonster']['Locals'])
    if not monsters:
        raise ValueError('Missing monster data')
    images = {}
    rows = []
    for mid, monster in sorted(monsters.items()):
        name = names[monster['NameID']]['Simplified'].strip()
        image = monster['CharacterMap']
        # These forms reference the item photo instead of its map headshot.
        if image == 'UT_Item_PlayerPhoto_Boss_03':
            image = 'UT_AccountHeadShot_Boss_03'
        if not name or not re.fullmatch(r'UT_AccountHeadShot_(?:(?:Monster|Boss)_[0-9]{2}|[0-9]+)', image):
            raise ValueError(f'Invalid monster portrait for {mid}')
        if images.setdefault(name, image) != image:
            raise ValueError(f'Ambiguous portrait for legacy monster name {name}')
        rows.append(dict(id=mid, name=name, image=image))
    return rows


def export(bundle, check=False):
    catalog = json.loads((SRC / 'shared/gameCatalog.generated.json').read_text('utf-8-sig'))
    version = catalog['version']
    digest = hashlib.sha256(bundle.read_bytes()).hexdigest()
    if digest != catalog['configSha256'] and (version, digest) != HOTFIX:
        raise ValueError('Unknown configuration. Verify the official bundle and catalog version first.')
    tables, _ = extract(bundle)
    if hashlib.sha256(bundle.read_bytes()).hexdigest() != digest:
        raise ValueError('Game configuration changed during export')
    characters = by_id(tables['Character']['Infos'])
    weights = by_id(tables['Relic']['CharacterRelics'])
    ids = sorted(row['id'] for row in catalog['characters'])
    if not ids or sorted(characters) != ids or sorted(weights) != ids:
        raise ValueError('Character IDs differ between the catalog, Character and Relic tables')

    rows = []
    for cid in ids:
        tag = characters[cid]['TagType']
        points = {k.lower(): weights[cid][k + 'Pt'] for k in ('Attack', 'Card', 'Support', 'Tank')}
        if not tag or str(tag) not in SCHEMA['CharacterTagType']['values']:
            raise ValueError(f'Unknown character tag for {cid}')
        if any(type(n) is not int or n < 0 for n in points.values()) or not any(points.values()):
            raise ValueError(f'Invalid relic weights for {cid}')
        rows.append(dict(id=cid, tag=tag, **points))
    data = dict(version=version, configSha256=digest, characters=rows)
    portraits = monster_portraits(tables)
    lines = [json.dumps(row, ensure_ascii=False, separators=(',', ':')) for row in portraits]
    outputs = {
        REPLAY / 'replayRoleData.generated.json': json.dumps(data, indent=2) + '\n',
        REPLAY / 'replayMonsterPortraits.generated.json': '[\n  ' + ',\n  '.join(lines) + '\n]\n',
    }
    for path, content in outputs.items():
        if check:
            if not path.is_file() or path.read_text('utf-8') != content:
                raise ValueError(f'Missing or outdated replay data: {path.name}')
        else:
            path.write_text(content, encoding='utf-8', newline='\n')
    action = 'Verified' if check else 'Exported'
    print(f'{action} {len(rows)} characters and {len(portraits)} monsters from {version}, SHA-256 {digest}')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--config-bundle', type=Path, required=True)
    parser.add_argument('--check', action='store_true', help='Verify both generated files without writing them')
    args = parser.parse_args()
    export(args.config_bundle, args.check)
