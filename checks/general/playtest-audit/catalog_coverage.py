"""Compare REV13 item factory IDs with PO's published catalog. Runs offline."""

import argparse
import csv
import json
import re
from pathlib import Path

from item_audio import METHOD, extract


def write_coverage(source, factories, directories, items, output):
    stock = (source / 'StoreClientList.cs').read_text(encoding='utf-8-sig')
    references = {}
    for method in ('PlaceInventorInventory', 'PlaceInventorSpecialStock'):
        body, = (match[4] for match in METHOD.finditer(stock) if match[2] == method)
        references[method] = set(re.findall(r'"([\w]+)"', body))

    missing = []
    jackson = []
    excluded = 0
    with (output / 'native-catalog-gaps.tsv').open('w', encoding='utf-8', newline='') as file:
        writer = csv.writer(file, delimiter='\t')
        writer.writerow(('resource', 'registration_directory', 'native_factory', 'jackson_method_referencing_id'))
        for item, (factory, _, _) in sorted(factories.items()):
            if directories[item] == {'UnusedDirectory'}:
                excluded += 1
                continue
            rid = 'probablystolen::item/' + item
            if rid in items:
                continue
            methods = [name for name, ids in references.items() if item in ids]
            writer.writerow((rid, ', '.join(sorted(directories[item])), factory, ', '.join(methods)))
            missing.append(item)
            if methods:
                jackson.append(item)

    total = len(factories) - excluded
    print(f'Excluded {excluded} IDs registered solely by UnusedDirectory. '
          f'PO has same-ID items for {total - len(missing)} of {total} remaining extracted REV13 factory IDs; '
          f'{len(missing)} unmatched (native-catalog-gaps.tsv).')
    print(f'{len(jackson)} unmatched factory IDs referenced literally in Jackson stock methods: {", ".join(jackson) or "none"}')
    misc = (source / 'MiscItemDirectory.cs').read_text(encoding='utf-8-sig')
    tapes = re.findall(r'Add\("(\w+)",\s*\(\)\s*=>\s*MusicCassette\("(\w+)"', misc)
    if not tapes:
        raise ValueError('REV13 cassette factories could not be read.')
    bad_tracks = [item for item, track in tapes
                  if items.get('probablystolen::item/' + item, {}).get('musicTrack') != 'probablystolen::sound/' + track]
    print(f'{len(tapes)} REV13 cassette factory and track pairs checked; mismatches: {", ".join(bad_tracks) or "none"}')
    return jackson + bad_tracks


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('rev13', type=Path, help='Directory of extracted REV13 C# sources')
    parser.add_argument('content', type=Path, help='Published content.json from the PO audit')
    args = parser.parse_args()
    content = json.loads(args.content.read_text(encoding='utf-8-sig'))
    directories = {}
    factories = extract(args.rev13, directories)
    gaps = write_coverage(args.rev13, factories, directories, content['items'], args.content.parent)
    raise SystemExit(bool(gaps))
