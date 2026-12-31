"""Compile the launcher's canonical module catalog for the stripped Unity framework."""
import argparse
from pathlib import Path
import json
import re
import sys


# A game in the background stands still on a phone, so there is no window to bring to the front.
DESKTOP_ONLY = {'bring-to-front'}


def render_catalog(root: Path) -> str:
    catalog = json.loads((root / 'AstralParty-Hub/src/shared/launcherModules.json').read_text('utf-8'))
    ids, types = set(), set()
    rows = []
    for mod in catalog:
        key = mod['id']
        assert re.fullmatch('[a-z0-9-]{1,48}', key) and key not in ids
        ids.add(key)
        for name in mod['types']:
            assert re.fullmatch('[A-Za-z][A-Za-z0-9]{1,60}', name) and name not in types
            types.add(name)
        values = ', '.join(json.dumps(value) for value in [key, *mod['types']])
        row = '            new[] { ' + values + ' },'
        rows.append('#if !XINGSHU_ANDROID_PREVIEW\n' + row + '\n#endif' if key in DESKTOP_ONLY else row)
    return '''// Generated from launcherModules.json.
namespace XingShuRuntime.Core
{
    internal static class LauncherModuleCatalog
    {
        internal static readonly string[][] Modules =
        {
''' + '\n'.join(rows) + '''
        };
    }
}
'''


def main(argv=None) -> int:
    root = Path(__file__).resolve().parents[2]
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('destination', nargs='?', type=Path, default=None, help='Output C# file path')
    parser.add_argument('--check', action='store_true', help='Validate launcherModules.json (and verify destination if given) without writing')
    args = parser.parse_args(argv)

    rendered = render_catalog(root)
    if args.check:
        if args.destination is None:
            print('Catalog valid.')
            return 0
        if not args.destination.is_file():
            print(f'Missing generated catalog: {args.destination}', file=sys.stderr)
            return 1
        existing = args.destination.read_text(encoding='utf-8').replace('\r\n', '\n')
        if existing != rendered:
            print(f'Catalog out of date: {args.destination}', file=sys.stderr)
            return 1
        print(f'Catalog up to date: {args.destination}')
        return 0

    if args.destination is None:
        parser.error('destination is required unless --check is specified')

    args.destination.parent.mkdir(parents=True, exist_ok=True)
    args.destination.write_text(rendered, encoding='utf-8', newline='\n')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
