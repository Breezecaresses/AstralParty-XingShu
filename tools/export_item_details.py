#!/usr/bin/env python3
"""Export every item's description, icon name and type for the launcher's bag list,
together with the bag tabs the game itself uses (Item.UIs) and the type names (Item.Tags).

Reads the same official configuration bundle as export_game_catalog.py and writes
AstralParty-Hub/src/shared/gameItems.generated.json. Item names stay in
gameCatalog.generated.json (itemNames); this file only adds what that one lacks.
Icons are not copied: the launcher reads them from the installed game by name.

    python tools/export_item_details.py --config-bundle <path to the config __data>
"""
import argparse
import hashlib
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import export_game_catalog as catalog  # noqa: E402

OUTPUT = catalog.ROOT / 'AstralParty-Hub/src/shared/gameItems.generated.json'


def main():
    sys.stdout.reconfigure(encoding='utf-8')
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--config-bundle', type=Path, help='Unmodified official configuration bundle')
    args = parser.parse_args()
    tables, source = catalog.extract(args.config_bundle)
    text = {row.get('Id', 0): row.get('Simplified', '') for row in tables['STRItem'].get('Locals', [])}
    lines = []
    for row in sorted(tables['Item']['Infos'], key=lambda item: item['Id']):
        if not text.get(row.get('NameID')):
            continue
        description = (text.get(row.get('DescriptionID')) or '').strip()
        icon = row.get('Icon') or ''
        if not description and not icon:
            continue
        entry = json.dumps([description, icon, row.get('ItemType', 0)], ensure_ascii=False, separators=(',', ':'))
        lines.append(f'"{row["Id"]}":{entry}')
    compact = lambda value: json.dumps(value, ensure_ascii=False, separators=(',', ':'))
    # The bag tabs in the order the game shows them; the first one is the game's own "all".
    tabs = [dict(name=text.get(ui.get('FilterNameID')) or '', types=ui.get('ItemTypes', []))
            for ui in tables['Item'].get('UIs', []) if text.get(ui.get('FilterNameID'))]
    types = {str(tag['ItemType']): text[tag['NameID']] for tag in tables['Item'].get('Tags', []) if text.get(tag.get('NameID'))}
    digest = hashlib.sha256(source.read_bytes()).hexdigest()
    OUTPUT.write_text(
        '{"configSha256":"' + digest + '",\n"tabs":' + compact(tabs) + ',\n"types":' + compact(types)
        + ',\n"items":{\n' + ',\n'.join(lines) + '\n}}\n', 'utf-8')
    print(f'Items: {len(lines)} with a description or an icon -> {OUTPUT}')


if __name__ == '__main__':
    main()
