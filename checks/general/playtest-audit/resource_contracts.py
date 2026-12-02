"""Check PO resource names and localization assets without a game installation."""

import csv
import json
import re
from pathlib import Path


ROOT = Path(__file__).resolve().parents[3]
TAG = re.compile(r'\b[\w]+_tags?\b', re.IGNORECASE)
RID = re.compile(r'\b(?:probablystolen|ps)::([\w./-]+)', re.IGNORECASE)
CONSTRUCTOR = re.compile(r'\bnew\s*(?:ResourceId\s*)?\(\s*(?:"(?:ps|probablystolen)"|ResourceId\.VanillaSource)'
                         r'\s*,\s*"([^"]+)"\s*,\s*"([^"]+)"')
STRING = re.compile(r'"([^"\n]*)"')
SLOTS = re.compile(r'(?<!\{)\{(\d+)(?=[:,}])')
FIELD = re.compile(r'[\w.-]+/[\w./-]+:[\w.-]+')
NATIVE = re.compile(r'probablystolen::localization/[\w.-]+:[\w.-]+')

# These entry points define, select, display or edit perks. Gameplay consumers
# should query effects installed on the participant through its public contract.
PERK_VIEWS = {'gameplay/perks/MindReprogrammer.cs', 'gameplay/shop/presentation/ShopCalendarWindow.cs'}
PERK_ID = re.compile(r'::perk/|\bnew\s*(?:ResourceId\s*)?\([^()\n]*,\s*"perk"\s*,')
GET_CONTRACT = r"\.Get<(?P<contract>I[A-Z]\w*)>\(\)"
CONCRETE_GET = (
    re.compile(r"\((?P<target>[A-Z]\w*)\)\s*\w+(?:\.\w+)*" + GET_CONTRACT),
    re.compile(GET_CONTRACT + r"\s+(?:as|is(?:\s+not)?)\s+(?P<target>[A-Z]\w*)"),
)
OWNED_PERKS = re.compile(r'\b(?:player|owner|Player)\s*\??\.\s*Perks\b')


def check(root):
    errors = []

    def error(path, number, message):
        errors.append(f'{path.relative_to(root)}:{number}: {message}')

    for path in (root / 'src').rglob('*.cs'):
        adapter = 'adapters' in path.relative_to(root / 'src').parts
        source = path.read_text(encoding='utf-8-sig')
        relative = path.relative_to(root / 'src').as_posix()
        if relative.startswith(('base/', 'hosts/', 'gameplay/')):
            for number, line in enumerate(source.splitlines(), 1):
                code = line.partition('//')[0]
                if PERK_ID.search(code) and 'OnRegister(BuiltInFlows.Perks,' not in source:
                    error(path, number, 'built-in perk identity belongs in content registration')
                for cast_pattern in CONCRETE_GET:
                    for cast in cast_pattern.finditer(code):
                        if not re.match(r"I[A-Z]", cast['target']):
                            error(path, number, f"reading {cast['contract']} must not require concrete {cast['target']}")
                if relative not in PERK_VIEWS and OWNED_PERKS.search(code):
                    error(path, number, 'read the player effect instead of inspecting owned perks')
        for match in CONSTRUCTOR.finditer(source):
            kind, identifier = match.groups()
            if kind in ('tag', 'tags') or (adapter and TAG.search(identifier)):
                error(path, source.count('\n', 0, match.start()) + 1, f'native tag in PO resource {kind}/{identifier}')
        for number, line in enumerate(source.splitlines(), 1):
            for literal in STRING.findall(line):
                names = RID.findall(literal) if adapter else [literal]
                for name in names:
                    if TAG.search(name) or name.startswith(('tag/', 'tags/')):
                        error(path, number, f'native tag in PO resource or content declaration: {name}')

    directory = root / 'assets/i18n'
    mapping = directory / 'vanilla-map.tsv'
    targets = set()
    with mapping.open(encoding='utf-8-sig', newline='') as file:
        rows = csv.reader(file, delimiter='\t')
        if next(rows, []) != ['nativeRID', 'resourceRID', 'formatArguments']:
            error(mapping, 1, 'invalid map header')
        for n, row in enumerate(rows, 2):
            if len(row) not in (2, 3) or not NATIVE.fullmatch(row[0]):
                error(mapping, n, 'invalid native binding')
                continue
            prefix = 'probablystolen::'
            target = row[1].removeprefix(prefix)
            if not row[1].startswith(prefix) or not FIELD.fullmatch(target) or TAG.search(target.partition(':')[0]):
                error(mapping, n, f'invalid PO field {target}')
            if target in targets:
                error(mapping, n, f'multiple native bindings publish {target}')
            targets.add(target)
            if len(row) == 3 and not NATIVE.fullmatch(row[2]):
                try:
                    values = json.loads(row[2])
                    if not isinstance(values, list) or not all(type(v) is int for v in values):
                        raise ValueError()
                except ValueError:
                    error(mapping, n, f'invalid format arguments for {target}')

    reference = {}
    required_finisher = set()
    english_path = directory / 'en.csv'
    if not english_path.is_file():
        error(english_path, 1, 'missing default locale')
    for path in sorted(directory.glob('*.csv'), key=lambda p: (p.stem != 'en', p.name)):
        seen = set()
        with path.open(encoding='utf-8-sig', newline='') as file:
            for n, row in enumerate(csv.reader(file), 1):
                if len(row) != 2:
                    error(path, n, 'expected one key and one CSV text field')
                    continue
                key, value = row
                if key in seen or not FIELD.fullmatch(key) or TAG.search(key.partition(':')[0]) or not value.strip():
                    error(path, n, f'invalid or duplicate localized field {key}')
                seen.add(key)
                slots = set(SLOTS.findall(value))
                if key in reference and slots != reference[key]:
                    error(path, n, f'{key} requires different format arguments across locales')
                reference.setdefault(key, slots)
        if path == english_path:
            required_finisher = {key for key in seen - targets if key.startswith('interface/chem_finisher:')}
        else:
            for key in sorted(required_finisher - seen):
                error(path, 1, f'missing packaged finisher caption {key}')
    return errors


if __name__ == '__main__':
    findings = check(ROOT)
    for finding in findings:
        print(finding)
    print(f'{len(findings)} resource contract violations')
    raise SystemExit(bool(findings))
