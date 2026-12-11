"""Audit installed REV13 string tables, mappings and source-level audio/tooltip callbacks.

Run python checks/general/playtest-audit/audit.py --game-data PATH --output PATH.
Requires UnityPy. The output is diagnostic TSV, never a game runtime dependency.
"""

import argparse
import csv
import json
import re
import subprocess
import sys
from collections import Counter, defaultdict
from pathlib import Path

import UnityPy
from item_audio import extract, FIELDS, METHOD
from catalog_coverage import write_coverage
from module_readouts import module_readouts
from resource_contracts import check as check_resource_contracts
from visual_assets import verify_visual_assets
from panel_inputs import write_report as write_panel_inputs


ROOT = Path(__file__).resolve().parents[3]
# The outer argument can contain nested Unity plural alternatives, e.g. {1:plural:{} unit|{} units}.
SLOTS = re.compile(r'(?<!\{)\{(\d+)(?=[:,}])')
RAW = re.compile(r'probablystolen::localization/([^:]+):(.+)')
# Separate instance sound bindings from imperative playback in controls and machine callbacks.
SOURCE_PLAY = re.compile(r'\b(?:EmporiumAudioPlayer\.Instance\.(?:\w+\.)?\w+|(?:\w+\.)*(?:\w*[Aa]udio\w*)\.Play|AudioManager\.Instance\.Play\w*)\s*\(')
SOUND = re.compile(r'\b(?:AudioHelper\.Init\w+|AudioManager\.Instance\.(?:Play\w*|GetTrack)|sound(?:DragStart|DragEnd|Use|Open|Close))\b')
TIP = re.compile(r'\b(?:\w*[Tt]ooltip\w*|[Gg]etItemDetail\w*)\b')
PO_SOUND = re.compile(r'\b(?:IItemHandlingSound|ItemHandlingSound|ItemSound\.Play|EffectsChannel|GameAudio\.\w+)\b')
PO_TIP = re.compile(r'\b(?:WriteInfo|ReplaceInfoBuilder|SetInfoBuilder|RegisterInfoBuilder|IItemInfoProvider)\b')
REV_CONTROL = re.compile(r'\b(?:new (?:Machinery(?:Button|RadioButton|Tabs)|(?:Adv|Push)?ButtonElement)|onClickAudio\s*=|UIAudio(?:Vintage)?Clicked\()')
PO_CONTROL = re.compile(r'\b(?:WindowUI\.(?:Button|Toggle|RadioGroup|Tabs)|BindInput\(|ItemButton\(|AddInventoryCommands\(|PlayControlClick\()')


def placeholders(text):
    return sorted(set(map(int, SLOTS.findall(text))))


def read_tables(game_data):
    bundles = game_data / 'StreamingAssets/aa/StandaloneWindows64'
    shared = bundles / 'localization-assets-shared_assets_all.bundle'
    keys = {}
    for obj in UnityPy.load(str(shared)).objects:
        if obj.type.name != 'MonoBehaviour':
            continue
        table = obj.read_typetree()
        for entry in table.get('m_Entries', []):
            keys[obj.path_id, entry['m_Id']] = (table['m_Name'].removesuffix(' Shared Data'), entry['m_Key'])
    tables = defaultdict(dict)
    for bundle in sorted(bundles.glob('localization-string-tables-*_assets_all.bundle')):
        for obj in UnityPy.load(str(bundle)).objects:
            if obj.type.name != 'MonoBehaviour':
                continue
            table = obj.read_typetree()
            locale = table['m_LocaleId']['m_Code'].lower()
            for entry in table.get('m_TableData', []):
                path = (table['m_SharedData']['m_PathID'], entry['m_Id'])
                if path in keys:
                    tables[locale][keys[path]] = entry.get('m_Localized', '')
    if not keys or not tables.get('en'):
        raise ValueError('REV13 shared table or English string table unavailable')
    return tables


def rows(path, header, entries):
    with path.open('w', encoding='utf-8', newline='') as handle:
        writer = csv.writer(handle, delimiter='\t')
        writer.writerow(header)
        writer.writerows(entries)


def read_po_tables(directory):
    tables = {}
    aliases = {'zh-cn': 'zh', 'zh-hans': 'zh', 'zh-hans-cn': 'zh', 'en-us': 'en'}
    for path in sorted(directory.glob('*.csv')):
        locale = path.stem.replace('_', '-').lower()
        with path.open(encoding='utf-8-sig', newline='') as handle:
            tables[aliases.get(locale, locale)] = {row[0]: row[1] for row in csv.reader(handle) if len(row) >= 2}
    return tables


def check_locales(tables, csv_tables, output, content):
    directory = ROOT / 'assets/i18n'
    findings = []
    counts = Counter()
    fallbacks = []
    with (directory / 'vanilla-map.tsv').open(encoding='utf-8-sig') as source:
        mappings = list(csv.DictReader(source, delimiter='\t'))
    argument_sources = {}
    for mapping in mappings:
        key = RAW.fullmatch(mapping['nativeRID']).groups()
        target = mapping['resourceRID']
        args = mapping['formatArguments']
        if args and not args.startswith('['):
            argument_sources[target, key] = RAW.fullmatch(args).groups()
        for locale, native in tables.items():
            counts[locale] += 1
            value = native.get(key)
            reason = None
            if not value:
                value = tables['en'].get(key)
                local = target.split('::', 1)[1]
                if not value:
                    reason = 'native key has no value'
                elif csv_tables.get(locale, {}).get(local):
                    fallbacks.append((locale,target,'PO locale'))
                else:
                    fallbacks.append((locale,target,'native English'))
            if value and args:
                if args.startswith('['):
                    n = len(json.loads(args))
                else:
                    n = 1
                    if not (native.get(RAW.fullmatch(args).groups()) or tables['en'].get(RAW.fullmatch(args).groups())):
                        reason = 'missing native argument ' + args
                if any(index >= n for index in placeholders(value)):
                    reason = 'unfilled static argument'
            if value and set(placeholders(value)) - set(placeholders(tables['en'].get(key,''))):
                reason = 'native translation requires additional argument'
            if reason:
                findings.append((locale, target, mapping['nativeRID'], reason))
    assigned = defaultdict(set)
    for mapping in mappings:
        assigned[mapping['resourceRID']].add(RAW.fullmatch(mapping['nativeRID']).groups())
    for key,target in content['canonical'].items():
        native_key = tuple(key.split(':',1))
        assigned[target].add(native_key)
        assigned['probablystolen::localization/' + key].add(native_key)
    for target, key in content['native'].items():
        assigned[target].add(tuple(key.split(':',1)))

    def native_source(target, native):
        for field in sorted(assigned.get(target, ())):
            argument = argument_sources.get((target, field))
            if native.get(field) and (argument is None or native.get(argument)):
                return field
        return None

    # A supplement in any shipped language makes this a supported caption in every language.
    # Fully native finisher controls also belong to the panel's existing coverage contract.
    required = set().union(*csv_tables.values())
    required.update(target.split('::', 1)[1] for target in assigned
                    if target.startswith('probablystolen::interface/chem_finisher:'))
    static_arguments = {row['resourceRID'] for row in mappings if row['formatArguments']}
    for locale, native in tables.items():
        entries = csv_tables.get(locale, {})
        for key in sorted(required):
            target = 'probablystolen::' + key
            source = native_source(target, native)
            value = entries.get(key)
            if value and source:
                findings.append((locale, target, ':'.join(source), 'supplement duplicates a native translation'))
            elif not (value or source):
                findings.append((locale, target, 'language coverage', 'missing local caption in both sources'))
            elif value:
                reference = csv_tables['en'].get(key)
                if reference is None:
                    field = native_source(target, tables['en'])
                    if field is None:
                        continue  # The missing English caption is reported in its own pass.
                    reference = '' if target in static_arguments else tables['en'][field]
                if placeholders(value) != placeholders(reference):
                    findings.append((locale, target, 'English caption', 'supplement requires different arguments'))

    # Identical wording on an unrelated screen is a lead for review, not a binding.
    by_text = defaultdict(list)
    for field, value in tables['en'].items():
        if value:
            by_text[value.strip().casefold()].append(field)
    candidates = []
    for key, value in csv_tables['en'].items():
        if not assigned.get('probablystolen::' + key):
            for field in by_text.get(value.strip().casefold(), ()):
                candidates.append((key, ':'.join(field), value, csv_tables.get('zh', {}).get(key),
                                   tables.get('zh', {}).get(field)))
    rows(output/'localization-native-candidates.tsv',
         ['supplement','native_source','English','PO Chinese','native Chinese'], candidates)
    bound_rows = []
    for target, default in content['keys'].items():
        local = target.split('::',1)[1]
        english = csv_tables['en'].get(local)
        if not english and not any(tables['en'].get(key) for key in assigned[target]):
            if default != target:
                fallbacks.append(('en',target,'bound default text'))
            else:
                findings.append(('en',target,'PO registration','bound key resolves to raw resource ID'))
        for locale,native in tables.items():
            key = native_source(target, native)
            if key:
                resolved = ':'.join(key)
                if set(placeholders(native[key])) - set(placeholders(tables['en'].get(key,''))):
                    findings.append((locale,target,resolved,'bound native value requires extra arguments'))
            elif csv_tables.get(locale,{}).get(local):
                resolved = 'PO locale'
            elif english or any(tables['en'].get(key) for key in assigned[target]):
                resolved = 'English fallback'
            elif default == '' and local.rsplit(':',1)[-1] in ('description','flavor','prefix'):
                resolved = 'empty optional field'
            elif default and default != target:
                resolved = 'registration default'
            else:
                resolved = 'unresolved'
                findings.append((locale,target,'PO registration','no text, translation or default'))
            bound_rows.append((locale,target,resolved))
    rows(output/'bound-locales.tsv',['locale','registered_resource','resolved_from'],bound_rows)
    rows(output / 'localization.tsv', ['locale','resource','source','problem'], findings)
    rows(output / 'locale-fallbacks.tsv', ['locale','resource','resolved_from'], fallbacks)
    return len(mappings), sum(counts.values()), len(findings)


def machine_action_cues(root):
    def calls(owner, method):
        source = (root / (owner + '.cs')).read_text(encoding='utf-8-sig')
        body, = (match[4] for match in METHOD.finditer(source) if match[2] == method)
        cues = re.findall(r'AudioManager\.Instance\.Play[23]?\("([^"]+)"\)', body)
        if not cues:
            raise ValueError(f'{owner}.{method} no longer calls the expected directory playback API')
        return cues
    return {
        'feedMode': calls('MachineFeedDispenser', 'CreateFeedDispenser'),
        'feedBlend': calls('MachineFeedDispenser', 'Blend'),
        'cryptoChip': calls('MachineDesequencer', 'Desequencer'),
    }


def inventory(roots, output):
    for name, root, patterns in roots:
        records = []
        for path in sorted(root.rglob('*.cs')):
            for line, source in enumerate(path.read_text(encoding='utf-8-sig').splitlines(), 1):
                if source.lstrip().startswith(('/', '*')):
                    continue
                for kind, pattern in patterns:
                    if pattern.search(source):
                        records.append((kind, str(path.relative_to(root)), line, source.strip()))
        rows(output / f'{name}-sites.tsv', ['kind','file','line','code'], records)
        print(f'{name}: {len(records)} audio, control and tooltip source sites')


def direct_strings(tables, output):
    direct = re.compile(r'(?:\b\w+\.)*\b(?:Text|DialogueText|Translate)\(\s*"([A-Za-z]+)"\s*,\s*"([^"]+)"\s*\)')
    records = []
    table_names = {name for name,_ in tables['en']}
    for path in sorted((ROOT/'src').rglob('*.cs')):
        for n,line in enumerate(path.read_text(encoding='utf-8-sig').splitlines(),1):
            for call in direct.finditer(line):
                table,key=call.groups()
                if table not in table_names:
                    continue
                value = tables['en'].get((table,key))
                reason = ''
                if value is None:
                    reason='missing native key'
                elif placeholders(value):
                    before,after = line[:call.start()],line[call.end():]
                    if not re.search(r'(?:string|String)\.Format\([^)]*$',before) and '=>' not in before and '.Replace(' not in after:
                        reason='verify format arguments at consumer'
                if reason:
                    records.append((str(path.relative_to(ROOT)),n,table,key,reason))
    rows(output/'direct-text-sites.tsv',['file','line','table','key','finding'],records)
    return records


def dialogue_templates(tables,output):
    records = []
    calls = re.compile(r'StoryVisit\.Text\(\s*"([^"]+)"\s*\)|(?:new\s+DialogueText|DialogueText\s+\w+\s*=\s*new)\(\s*"([^"]+)"\s*,\s*"([^"]+)"\s*\)')
    sequences = re.compile(r'StoryVisit\.Lines\(\s*"[^"]+"\s*,\s*"([^"]+)"\s*,\s*(\d+)')
    for path in sorted((ROOT/'src').rglob('*.cs')):
        source = path.read_text(encoding='utf-8-sig')
        def check(match,table,key):
            template = tables['en'].get((table,key),'')
            if placeholders(template):
                records.append((str(path.relative_to(ROOT)),source.count('\n',0,match.start())+1,table,key,template))
        for call in calls.finditer(source):
            check(call,call[2] or 'Dialogue',call[3] or call[1])
        for sequence in sequences.finditer(source):
            for i in range(1,int(sequence[2])+1):
                check(sequence,'Dialogue',sequence[1]+str(i))
    rows(output/'unfilled-dialogue.tsv',['file','line','table','key','template_without_arguments'],records)
    return len(records)


def tooltip_providers(source, tables, content, output):
    # These are the native calls in the order presented to the player, including advanced and debug views.
    native=(source/'GameItemElement.cs').read_text(encoding='utf-8-sig')
    calls=re.compile(r'(\w+)\.(\w+)\(richTextBuilder,\s*this\b')
    files={}
    records=[]
    for n,line in enumerate(native.splitlines(),1):
        match=calls.search(line)
        if not match:
            continue
        owner,method=match.groups()
        if owner not in files:
            path=source/(owner+'.cs')
            files[owner]=path.read_text(encoding='utf-8-sig') if path.is_file() else ''
        found=re.search(r'\b'+re.escape(method)+r'\([^\n]*\)\s*\n\t\{(.*?)^\t\}',files[owner],re.S|re.M)
        native_keys = set()
        if found:
            body = found[1]
            for table, argument in re.findall(r'GetLocalized(\w+)\(\s*("[^"]+"|\w+)', body):
                if argument.startswith('"'):
                    native_keys.add((table, argument[1:-1]))
                    continue
                assignment = re.search(r'\b' + re.escape(argument) + r'\s*=\s*([^;]+);', body)
                if assignment:
                    # Track both literal outputs of a conditional (e.g. the normal/meat calorie labels).
                    branches = re.search(r'\?\s*"([^"]+)"\s*:\s*"([^"]+)"\s*\)?\s*$', assignment[1])
                    if branches:
                        native_keys.update((table, key) for key in branches.groups())
        for table,key in sorted(native_keys) or [('','')]:
            target=content['canonical'].get(table+':'+key,'')
            bound=target in content['keys'] or table+':'+key in content['native'].values()
            records.append((n,owner,method,table,key,target,'registered' if bound else 'inspect provider or direct text lookup'))
    rows(output/'tooltip-providers.tsv',['native_line','class','provider','table','key','canonical','registered_evidence'],records)


def check_hover_fields(evidence, tables, po_tables, items, output):
    # REV13 appends the nonempty shortDescription, then flavorText, in GameItemElement.GetTooltip.
    findings = []
    checked = 0
    pending = {(locale, rid.split('/', 1)[1]) for locale in tables for rid in items}
    with (output/'shop-hover.jsonl').open(encoding='utf-8-sig') as snapshots:
        for line in snapshots:
            hover = json.loads(line)
            locale, item = hover['locale'], hover['item']
            if (locale, item) not in pending:
                raise ValueError(f'Unexpected or duplicate hover snapshot: {locale}/{item}')
            pending.remove((locale, item))
            if item not in evidence:
                continue
            rendered = ' '.join(hover['rendered'].split())
            start = 0
            for field in ('description', 'flavor'):
                raw = evidence[item][2].get(field)
                if not raw:
                    continue
                key = tuple(raw.split(':', 1))
                text = (tables[locale].get(key) or po_tables.get(locale, {}).get(f'item/{item}:{field}')
                        or tables['en'].get(key))
                if not text:
                    continue
                expected = ' '.join(text.split())
                position = rendered.find(expected, start)
                checked += 1
                if position < 0:
                    findings.append((locale, item, field, raw, expected, rendered))
                else:
                    start = position + len(expected)
    for locale, item in sorted(pending):
        findings.append((locale, item, 'missing snapshot', '', '', ''))
    rows(output/'hover-body-differences.tsv', ['locale', 'item', 'field', 'native_key', 'expected', 'rendered'], findings)
    print(f'{checked} native description/flavor fields compared to final shop hovers, {len(findings)} differences')
    return len(findings)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--game-data', type=Path, required=True)
    parser.add_argument('--rev13', type=Path, default=ROOT/'dist/baselines/rev13-src')
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--write-sound-map',action='store_true',help='Regenerate the installed binding map from reviewed REV13 factories.')
    args = parser.parse_args()
    contract_errors = check_resource_contracts(ROOT)
    if contract_errors:
        print('\n'.join(contract_errors))
        return 1
    if not (args.rev13 / 'AudioHelper.cs').is_file():
        parser.error('REV13 decompiled source is required')
    args.output.mkdir(parents=True, exist_ok=True)
    write_panel_inputs(args.game_data, args.output/'panel-inputs.json')
    (args.output / "module-readouts.json").write_text(json.dumps(module_readouts(args.rev13)), encoding="utf-8")
    registration_directories = {}
    evidence = extract(args.rev13, registration_directories)
    sockets = sorted(item for item, (_, _, fields) in evidence.items() if fields.get('batterySocket'))
    helper = (args.rev13/'MachineHelper.cs').read_text(encoding='utf-8-sig')
    method = re.search(r'void SetupBatterySlot\(.*?^\t\}', helper, re.M | re.S)[0]
    cues = re.findall(r'AudioManager\.Instance\.Play3\("([^"]+)"\)', method)
    if len(cues) != 2 or not sockets:
        raise ValueError('Could not resolve the REV13 power socket bindings.')
    (args.output/'battery-sockets.json').write_text(json.dumps({'machines': sockets, 'cues': cues, 'actions': machine_action_cues(args.rev13)}), encoding='utf-8')
    tables = read_tables(args.game_data)
    po_tables = read_po_tables(ROOT/'assets/i18n')
    exports = []
    for locale, table in tables.items():
        path = args.output/(locale+'.json')
        data = {'locale':locale, 'native':{t+':'+k:v for (t,k),v in table.items()}, 'po':po_tables.get(locale,{})}
        path.write_text(json.dumps(data, ensure_ascii=False),encoding='utf-8')
        exports.append(str(path))
    subprocess.run(['dotnet','build','checks/Validation.csproj','-m:1','-nr:false','-c','Release','-p:CheckSuite=general/playtest-audit',
                    '-p:GameDir='+str(args.game_data.resolve().parent),'-v:q'],cwd=ROOT,check=True)
    assembly = ROOT/'dist/bin/Validation/Release/general/playtest-audit/net10.0/ProbablyOverhaul.Validation.dll'
    subprocess.run(['dotnet',str(assembly),str(args.game_data/'Managed'),str(args.output/'content.json'),*exports],check=True)
    content = json.loads((args.output/'content.json').read_text(encoding='utf-8'))
    catalog_failures = write_coverage(args.rev13, evidence, registration_directories, content['items'], args.output)
    mappings, checked, issues = check_locales(tables, po_tables, args.output, content)
    issues += len(catalog_failures)
    issues += verify_visual_assets(args.game_data, args.rev13, args.output)
    issues += check_hover_fields(evidence, tables, po_tables, content['items'], args.output)
    direct_findings = direct_strings(tables,args.output)
    issues += sum(row[-1]=='missing native key' for row in direct_findings)
    issues += dialogue_templates(tables,args.output)
    tooltip_providers(args.rev13,tables,content,args.output)
    with (ROOT/'assets/i18n/vanilla-map.tsv').open(encoding='utf-8-sig') as source:
        aliases = {(r['resourceRID'],':'.join(RAW.fullmatch(r['nativeRID']).groups())) for r in csv.DictReader(source,delimiter='\t')}
    host_draws = []
    for item, (origin, _, fields) in sorted(evidence.items()):
        if not fields.get('declaresMachineDraw'):
            continue
        registered = content['items'].get('probablystolen::item/' + item)
        status = 'PO item absent' if registered is None else 'matched' if registered.get('hasPowerDraw') else 'missing power reading'
        host_draws.append((item, origin, status))
        if status == 'missing power reading':
            issues += 1
    rows(args.output/'machine-power-readings.tsv', ['item', 'native_factory', 'result'], host_draws)
    item_text = []
    for item,(origin,_,fields) in sorted(evidence.items()):
        rid = 'probablystolen::item/'+item
        for field in ('description','flavor'):
            native = fields.get(field)
            if native is None:
                continue
            key = rid+':'+field
            result = 'PO item absent' if rid not in content['items'] else (
                'mapped' if (key,native) in aliases or content['canonical'].get(native)==key else 'missing binding')
            item_text.append((rid,origin,field,native,result))
            if result=='missing binding': issues += 1
    rows(args.output/'item-text.tsv',['item','native_factory','field','native_key','result'],item_text)
    water_source = (args.rev13/'WaterHelper.cs').read_text(encoding='utf-8-sig')
    water_bottles = set(re.findall(r'"([^"]+)"',re.search(r'WaterBottleIds = .*?\{([^}]+)\}',water_source)[1]))
    water_cutoff = int(re.search(r'GetCurrentCapacity\(item\) > (\d+)',water_source)[1])
    audio_source = (args.rev13/'AudioHelper.cs').read_text(encoding='utf-8-sig')
    water_cues = {}
    for mode in ('Empty','Full'):
        body = re.search(r'void Init'+mode+r'PlasticBottle\(GameItem item\)\s*\{([^}]+)',audio_source)[1]
        water_cues[mode] = ['probablystolen::sound/'+re.search(field+r' = "([^"]+)"',body)[1] for field in FIELDS[:2]]
    soundmap = []
    audio_rows = []
    audio_gaps = []
    for item,(factory,status,sounds) in sorted(evidence.items()):
        rid = 'probablystolen::item/'+item
        registered = content['items'].get(rid)
        rendered = ['probablystolen::sound/'+sounds[k] if sounds.get(k) else '' for k in FIELDS]
        if registered is not None and any(rendered):
            soundmap.append([rid,*rendered])
            for field,want in zip(FIELDS,rendered):
                if item in water_bottles and field in FIELDS[:2]:
                    continue
                if want and registered.get(field) != want:
                    audio_gaps.append((rid,field,want,registered.get(field),'verify authored dynamic sound or repair binding'))
            if item in water_bottles:
                samples = registered.get('liquidHandling',{})
                for percent in (0,10,11,100):
                    expected = water_cues['Full' if percent > water_cutoff else 'Empty']
                    if samples.get(str(percent)) != expected:
                        audio_gaps.append((rid,f'{percent}% handling',expected,samples.get(str(percent)),'bottle handling differs at this fill'))
        audio_rows.append([rid,factory,status,'present' if registered is not None else 'absent',*rendered])
    rows(args.output/'item-audio-evidence.tsv',['resource','native_factory','evidence','po_item',*FIELDS],audio_rows)
    rows(args.output/'item-audio-differences.tsv',['resource','slot','native','po','finding'],audio_gaps)
    issues += len(audio_gaps)
    visible = []
    for rid,item in content['items'].items():
        for view in ('Summary','Details'):
            for entry in item.get(view,[]):
                for key,value in entry.items():
                    if value and (placeholders(value) or 'probablystolen::' in value):
                        visible.append((rid,view,key,value))
    rows(args.output/'unresolved-tooltips.tsv',['resource','view','field','text'],visible)
    issues += len(visible)
    path = ROOT/'assets/audio/item-sounds.tsv'
    expected = [['resource',*FIELDS],*[[v or '-' for v in row] for row in soundmap]]
    if args.write_sound_map:
        path.parent.mkdir(exist_ok=True)
        rows(path,expected[0],expected[1:])
    elif list(csv.reader(path.read_text(encoding='utf-8').splitlines(),delimiter='\t')) != expected:
        print('Installed item sound map differs from the extracted bindings.')
        issues += 1
    print(f'{len(tables)} locales, {mappings} mappings, {checked} mapping/locale pairs, {len(evidence)} native item sound definitions, '
          f'{len(soundmap)} installed sound bindings, {issues} findings in the Jackson catalog, binding, presentation and asset checks')
    inventory([('rev13', args.rev13, [('audio registration', SOUND), ('audio playback', SOURCE_PLAY), ('tooltip', TIP), ('control',REV_CONTROL)]),
               ('po', ROOT/'src', [('audio', PO_SOUND), ('tooltip', PO_TIP), ('control',PO_CONTROL)])], args.output)
    subprocess.run([sys.executable, str(ROOT/'checks/general/playtest-audit/ui_inputs.py'), '--game', str(args.game_data.resolve().parent)], check=True)
    return 1 if issues else 0


if __name__ == '__main__':
    raise SystemExit(main())
