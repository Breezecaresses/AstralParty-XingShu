#!/usr/bin/env python3
"""Export the names of the status effects that the encyclopaedia's skill texts refer to.

The skill texts name a status by id only ([Astral=Buff:1291202][/Astral]). The game fills the name in
when it draws the text; without this list the launcher could only show the id.
Reads the same official configuration bundle as export_game_catalog.py and writes
AstralParty-Hub/src/shared/gameStatuses.generated.json as { id: [name, description] }.
Statuses that have no name in the game's own table are left out.

    python tools/export_status_names.py --config-bundle <path to the config __data>
"""
import argparse
import hashlib
import json
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import export_game_catalog as catalog  # noqa: E402

SHARED = catalog.ROOT / 'AstralParty-Hub/src/shared'
OUTPUT = SHARED / 'gameStatuses.generated.json'


def main():
    sys.stdout.reconfigure(encoding='utf-8')
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--config-bundle', type=Path, help='Unmodified official configuration bundle')
    args = parser.parse_args()
    tables, source = catalog.extract(args.config_bundle)
    text = {row.get('Id', 0): row.get('Simplified', '') for row in tables['STRBuff'].get('Locals', [])}
    rows = {row['Id']: row for row in tables['Buff']['Infos']}
    mentioned = sorted({int(n) for n in re.findall(r'\[Astral=Buff:(\d+)\]', (SHARED / 'gameCatalog.generated.json').read_text('utf-8'))})
    lines, unnamed = [], []
    for number in mentioned:
        row = rows.get(number, {})
        name = (text.get(row.get('NameId')) or '').strip()
        if not name:
            unnamed.append(number)
            continue
        entry = json.dumps([name, (text.get(row.get('DescId')) or '').strip()], ensure_ascii=False, separators=(',', ':'))
        lines.append(f'"{number}":{entry}')
    digest = hashlib.sha256(source.read_bytes()).hexdigest()
    OUTPUT.write_text('{"configSha256":"' + digest + '",\n"statuses":{\n' + ',\n'.join(lines) + '\n}}\n', 'utf-8')
    print(f'Statuses: {len(lines)} named, without a name in the game: {unnamed or "none"} -> {OUTPUT}')


if __name__ == '__main__':
    main()
