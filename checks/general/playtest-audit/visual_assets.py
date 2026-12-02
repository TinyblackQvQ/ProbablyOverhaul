"""Compare instantiated PO items/visits with REV13 factory declarations and installed Unity assets."""
import csv
import json
import re
import struct
from collections import defaultdict
from pathlib import Path

import UnityPy
from UnityPy.classes.PPtr import PPtr
from item_audio import METHOD, extract


def sprite_cells(game_data):
    # BuildShapeFromSprite reads the stored texture mip (level 4 for a 16-pixel slot).
    # Raw RGBA32 rows start at the bottom. REV13 presents the occupied cells top to bottom.
    env = UnityPy.load(str(game_data / 'resources.assets'))
    result, textures = {}, {}
    charger = {('items_tool','recharger_base'):(64,32), ('items_tool','recharger_top'):(64,32),
               ('items_tool','recharger_g'):(3,3), ('items_tool','recharger_o'):(3,3),
               ('items_tool','battery100'):(16,32), ('items_tool','battery_ext100'):(16,32),
               ('items_tool2','sbattery100'):(16,32)}
    found = {}
    for obj in list(env.objects):
        if obj.type.name != 'Sprite':
            continue
        sprite = obj.read()
        tex = sprite.m_RD.texture
        if not tex.path_id:
            continue
        if tex.path_id not in textures:
            texture = tex.read()
            textures[tex.path_id] = None
            if texture.m_TextureFormat == 4 and texture.m_MipCount >= 5:
                width, height = texture.m_Width, texture.m_Height
                offset = 0
                for _ in range(4):
                    offset += width * height * 4
                    width, height = max(1, width // 2), max(1, height // 2)
                data = texture.get_image_data()
                textures[tex.path_id] = texture.m_Name, width, data[offset:offset + width * height * 4]
        mip = textures[tex.path_id]
        if mip is None:
            continue
        atlas, stride, pixels = mip
        r = sprite.m_Rect
        key = (atlas,sprite.m_Name)
        if key in charger:
            found[key] = int(r.width), int(r.height)
        x, y = int(r.x) // 16, int(r.y) // 16
        w, h = max(1, int(r.width) // 16), max(1, int(r.height) // 16)
        cells = [''.join('1' if pixels[4 * (stride * (y + j) + x + i) + 3] else '0'
                         for i in range(w)) for j in reversed(range(h))]
        result[key] = cells
    if found != charger:
        raise ValueError(f'Installed charger layer dimensions differ: expected {charger}, got {found}')
    return result


def portrait_entries(game_data):
    env = UnityPy.load(str(game_data / 'level1'))
    for obj in list(env.objects):
        if obj.type.name != 'MonoBehaviour':
            continue
        base = obj.read(check_read=False)
        if not base.m_Script.path_id or base.m_Script.read().m_ClassName != 'SpriteDict':
            continue
        # REV13 omits script type trees. Its MonoBehaviour header ends with the aligned object name.
        raw = obj.get_raw_data()
        pos = (32 + struct.unpack_from('<i', raw, 28)[0] + 3) & ~3
        keys = set()
        while pos < len(raw):
            count, = struct.unpack_from('<i', raw, pos)
            pos += 4
            for _ in range(count):
                size, = struct.unpack_from('<i', raw, pos)
                pos += 4
                key = raw[pos:pos+size].decode('utf-8')
                pos = (pos + size + 3) & ~3
                file_id, path_id = struct.unpack_from('<iq', raw, pos)
                pos += 12
                if path_id:
                    sprite = PPtr(m_FileID=file_id, m_PathID=path_id, assetsfile=obj.assets_file).deref()
                    if sprite.type.name == 'Sprite':
                        keys.add(key)
        if pos != len(raw) or not keys:
            raise ValueError('Invalid REV13 SpriteDict entries')
        return keys
    raise ValueError('Could not find the installed SpriteDict')


def native_visitors(source, installed):
    sprites = {name: body for _, name, _, body in METHOD.findall((source/'SpriteDict.cs').read_text(encoding='utf-8-sig'))}

    def options(name, seen=()):
        body = sprites.get(name, '')
        if name in seen:
            return set()
        pool = set()
        for prefix, cap in re.findall(r'GetPool\("([^"]+)"(?:, (\d+))?\)', body):
            index = 1
            while prefix + str(index) in installed and (not cap or index <= int(cap)):
                pool.add(prefix + str(index))
                index += 1
        pool.update(re.findall(r'\breturn "([^"]+)";', body))
        for called in re.findall(r'\breturn (\w+)\(\);', body):
            pool.update(options(called, (*seen, name)))
        return pool

    visitors, names, methods = {}, {}, {}
    for path in source.glob('StoreClient*.cs'):
        for result, name, _, body in METHOD.findall(path.read_text(encoding='utf-8-sig')):
            if result == 'StoreClient':
                methods[path.stem, name] = body

    def faces(owner, method, seen=()):
        if (owner, method) in seen:
            return set()
        body = methods.get((owner, method), '')
        keys = set()
        for assignment in re.findall(r'\bspriteName\s*=\s*([^;\n]+)', body):
            expression = assignment.rstrip(',').strip()
            if expression.startswith('LocHelper.GetLocalizedClientName('):
                # REV13's lottery representative passes translated display text as a sprite key.
                keys.update(options('GetRandomScavSpriteName'))
            else:
                for getter in re.findall(r'SpriteDict\.(\w+)\(\)', expression):
                    keys.update(options(getter))
                keys.update(re.findall(r'"([^"]+)"', expression))
        if keys:
            valid = keys & installed
            # SpriteDict.GetSprite shows a random scavenger for missing keys, including scavElder.
            if keys - installed:
                valid.update(options('GetRandomScavSpriteName'))
            return valid
        forwarded = re.search(r'(?:\breturn|StoreClient \w+ =) (?:(\w+)\.)?(Create\w+)\(', body)
        if forwarded:
            return faces(forwarded[1] or owner, forwarded[2], (*seen, (owner,method)))
        return set()

    def display_names(owner, method, seen=()):
        if (owner, method) in seen:
            return set()
        body = methods.get((owner, method), '')
        # A wanted person's real identity or a speaker inside a nested dialogue is not the tablet display name.
        assigned = re.findall(r'\b(?:\w+\.)?displayName\s*=\s*LocHelper\.GetLocalizedClientName\("([^"]+)"\)', body)
        if assigned:
            return set(assigned)
        parent = re.search(r'(?:\breturn|StoreClient \w+ =) (?:(\w+)\.)?(Create\w+)\(', body)
        return display_names(parent[1] or owner, parent[2], (*seen, (owner,method))) if parent else set()

    for (owner, method), body in methods.items():
        ids = re.findall(r'\bidentifier\s*=\s*"([^"]+)"\s*[,;}]', body)
        if len(set(ids)) == 1:
            visitors[ids[0]] = faces(owner, method)
            names.setdefault(ids[0], set()).update(display_names(owner, method))
    directory = (source/'StoreClientListDict.cs').read_text(encoding='utf-8-sig')
    for key, owner, method in re.findall(r'"([^"]+)",\s*(\w+)\.(\w+)\s*}', directory):
        visitors[key] = faces(owner, method)
        names[key] = display_names(owner, method)
    # PO assigns descriptive resource IDs to these visits. REV13 registers the named factories above.
    for po, native in {'lottery_representative':'lotteryRep', 'aug_all_clear':'securityOfficerAugAllClear',
                       'business_permit_official':'businessPermitOfficial', 'evidence_seller':'evidenceSeller',
                       'landlord_vending':'landlordVending', 'lucky_scavenger':'luckyScavStory',
                       'permit_officer':'securityOfficerRevokePermit', 'weapon_armor_surplus':'weapon_armor_surplus_client'}.items():
        visitors[po] = visitors[native]
        names[po] = names[native]
    return visitors, names


def item_evidence(source, cells):
    methods = defaultdict(list)
    for owner in source.glob('*.cs'):
        for kind, name, _, body in METHOD.findall(owner.read_text(encoding='utf-8-sig')):
            if kind == 'GameItem':
                methods[owner.stem + '.' + name].append(body)
    items = {}
    factories = extract(source)
    for item, (factory, _, _) in factories.items():
        variants = methods[factory]
        if len(variants) != 1:
            continue
        body = variants[0]
        returned = set(re.findall(r'^\t\treturn (\w+);',body,re.M))
        if len(returned) != 1:
            continue
        returned = returned.pop()
        shape_lines = [line for line in body.splitlines() if line.startswith('\t\t') and
                       not line.startswith('\t\t\t') and '.SetSpriteAndShape(' in line and
                       re.search(r'\b' + returned + r'(?:\s*=|\.)', line)]
        shape = re.findall(r'\.SetSpriteAndShape\("Items/([^"]+)", "([^"]+)"\)', '\n'.join(shape_lines))
        if (len(shape) != 1 or shape[0] not in cells or len(shape_lines) != 1
                or re.search(r'\b' + returned + r'\.(?:SetShape\(|shape\s*=)', body)):
            continue
        atlas, sprite = shape[0]
        paper_ui = re.findall(r'\b(\w+UIManager)\.Instance\.(Open\w*|Toggle\w*)\(',body)
        paper = bool(re.search(r'SetGameItemType\("DOCUMENT"\)|EnableTag\("DOSSIER_ITEM', body))
        items[item] = (factory, atlas + '/' + sprite, cells[atlas,sprite], paper, paper_ui)
    misc = (source/'MiscItemDirectory.cs').read_text(encoding='utf-8-sig')
    # These factories take the sprite from their registration arguments.
    if 'SetSpriteAndShape("Items/items_amenities", cassette_sprite)' in misc:
        for item, sprite in re.findall(r'Add\("(\w+)", \(\) => MusicCassette\([^\n]*?\), "(cassette\d+[a-z]?)"', misc):
            items[item] = ('MiscItemDirectory.MusicCassette', 'items_amenities/' + sprite,
                           cells['items_amenities', sprite], False, ())
    certificates = (source/'AppraisalRankHelper.cs').read_text(encoding='utf-8-sig')
    if ('SetSpriteAndShape("Items/items_misc", GetRankData(rank).certificateId)' in certificates
            and 'AppraisalItemsWindow.Open()' in certificates):
        ranks = re.findall(r'certificateId = "([^"]+)"',certificates)
        for item, rank in re.findall(r'Add\("([^"]+)", \(\) => AppraisalCertificate\((\d+)\)', misc):
            sprite = ranks[int(rank)]
            items[item] = ('AppraisalRankHelper.InitCertificate','items_misc/' + sprite,
                           cells['items_misc', sprite],True,[('AppraisalItemsWindow','Open')])
    # The empty and full artwork are both used by this book and have identical footprints.
    book, = methods['MiscItemDirectory.TutorialBook']
    variants = re.findall(r'\.SetSpriteAndShape\("Items/([^"]+)", "([^"]+)"\)',book)
    if variants and 'DirectoryUtils.CreateBookWindow()' in book and len({tuple(cells[v]) for v in variants}) == 1:
        atlas, sprite = variants[0]
        items['tutorial_book'] = ('MiscItemDirectory.TutorialBook',atlas + '/' + sprite,cells[atlas,sprite],
                                  True,[('DirectoryUtils','CreateBookWindow')])
    # Resolve the remaining shared construction helpers using their actual call arguments.
    fish_source = (source/'FishSpecies.cs').read_text(encoding='utf-8-sig')
    fish_atlas = re.search(r'public string spriteAtlas = "Items/([^"]+)";',fish_source)[1]
    fish_sprites = {}
    for species, declaration in re.findall(r'FishSpecies (\w+) = new FishSpecies\s*{(.*?)\n\t};', fish_source,re.S):
        stages = re.search(r'stageSprites = new string\[\d+\] { ([^}]+) }',declaration)[1]
        fish_sprites[species] = [token.strip().strip('"') for token in stages.split(',')]
    med = (source/'MedsItemDirectory.cs').read_text(encoding='utf-8-sig')
    injectors = dict(re.findall(r'Add\("([^"]+)", \(\) => Injector\(InjectorColor\.(\w+)',med))
    colors = dict(re.findall(r'case InjectorColor\.(\w+):\s*spritePath = "([^"]+)";',med))
    for item in factories.keys() - items.keys():
        factory = factories[item][0]
        if len(methods[factory]) != 1:
            continue
        body = methods[factory][0]
        sprite = None
        if item in injectors and 'SetSpriteAndShape("Items/items_medical", spritePath)' in body:
            sprite = ('items_medical',colors[injectors[item]])
        elif match := re.search(r'\b(Fish|Fry|Roe)\(FishSpecies\.(\w+)',body):
            helper = methods['AquacultureItems.' + match[1]][0]
            stage = re.search(r'SetSpriteAndShape\(species.spriteAtlas, species.stageSprites\[(\d+)\]\)',helper)
            sprite = (fish_atlas,fish_sprites[match[2]][int(stage[1])])
        elif match := re.search(r'\bMeat\([^\n]+?, "Items/([^"]+)", "([^"]+)"',body):
            sprite = match.groups()
        elif match := re.search(r'\b(EggJar|EelMeat)\([^\n]+?, "([^"]+)", \d+',body):
            helper = methods['AquacultureItems.' + match[1]][0]
            atlas = re.search(r'"Items/([^"]+)", sprite',helper)[1]
            sprite = (atlas, match[2])
        elif match := re.search(r'\b(CreateCommon|CreatePile)\("([^"]+)"',body):
            helper = methods[factory.rsplit('.',1)[0] + '.' + match[1]][0]
            atlas = re.search(r'SetSpriteAndShape\("Items/([^"]+)", sprite\)',helper)[1]
            sprite = (atlas, match[2])
        elif ' = CreateCncChip(' in body:
            helper = methods['ModuleDirectory.CreateCncChip'][0]
            sprite = re.search(r'SetSpriteAndShape\("Items/([^"]+)", "([^"]+)"\)',helper).groups()
        if sprite:
            items[item] = (factory,'/'.join(sprite),cells[sprite],False,())
    return items


def verify_visual_assets(game_data, source, output):
    po = json.loads((output / 'po-visual-assets.json').read_text(encoding='utf-8-sig'))
    native = item_evidence(source, sprite_cells(game_data))
    entries = portrait_entries(game_data)
    visitors, names = native_visitors(source, entries)
    map_path = Path(__file__).resolve().parents[3]/'assets/i18n/vanilla-map.tsv'
    with map_path.open(encoding='utf-8') as mappings:
        mapped = {row[1][len('probablystolen::customer/'):-len(':name')]: row[0].split('ClientName:')[-1]
                  for row in csv.reader(mappings, delimiter='\t') if row[1].startswith('probablystolen::customer/')
                  and row[1].endswith(':name') and '::localization/ClientName:' in row[0]}
    for visitor in po['customers']:
        if visitor not in mapped:
            raise ValueError(f'No tablet display name for {visitor}')
        if native_names := names.get(visitor):
            if mapped[visitor] not in native_names:
                raise ValueError(f'{visitor} maps to {mapped[visitor]} but REV13 uses {sorted(native_names)}')
    for item in ('exchange_directive','intel_sec'):
        if item not in native or item not in po['items']:
            raise ValueError('Missing document factory: ' + item)
    for merchant in ('merchant','shadyMerchant'):
        if not visitors.get(merchant) or merchant not in po['customers']:
            raise ValueError('Missing merchant factory: ' + merchant)
    failures = 0
    with (output/'item-footprints.tsv').open('w',encoding='utf-8',newline='') as handle:
        rows = csv.writer(handle,delimiter='\t')
        rows.writerow(('item','factory','native_sprite','REV13_cells','PO_cells','native_window','PO_window','result'))
        for item, actual in sorted(po['items'].items()):
            expected = native.get(item)
            if not expected:
                rows.writerow((item,'','','','/'.join(actual['cells']),'',actual.get('view'),'no single literal sprite shape'))
                continue
            factory, sprite, grid, paper, native_ui = expected
            route = actual.get('view','')
            status = 'matched'
            if actual['dynamic']:
                status = 'dynamic shape'
            elif grid != actual['cells']:
                status = 'different cells'
            if paper and native_ui:
                # Hosted documents build an interactive window. Other paper readers bind a page-set ID.
                standard = {'tutorial_page':'note', 'scratcher':'ScratchTicketWindow',
                            'wanted_paper':'WantedBulletinWindow', 'newspaper':'IssuedPaperWindow',
                            'sec_slip':'IssuedPaperWindow', 'intel_sec':'SecurityRecordWindow',
                            'exchange_directive':'ExchangeDirectiveWindow'}
                expected_view = ('probablystolen::window/appraisal_types' if native_ui == [('AppraisalItemsWindow','Open')] else
                                 'ItemInventoryWindow' if native_ui == [('DirectoryUtils','CreateBookWindow')] else
                                 standard.get(item,item))
                if route != expected_view or item in ('intel_sec','exchange_directive') and not actual.get('readOnly'):
                    status = 'incorrect document window'
            rows.writerow((item,factory,sprite,'/'.join(grid),'/'.join(actual['cells']),
                           ','.join('.'.join(call) for call in native_ui),route,status))
            if status in ('different cells','incorrect document window'):
                failures += 1
    with (output/'visitor-portraits.tsv').open('w',encoding='utf-8',newline='') as handle:
        rows = csv.writer(handle,delimiter='\t')
        rows.writerow(('visitor','PO_portraits','REV13_candidates','result'))
        for visitor, observed in sorted(po['customers'].items()):
            allowed = visitors.get(visitor)
            status = 'matched' if allowed else 'no direct factory assignment'
            if any(face not in entries for face in observed):
                status = 'missing installed portrait'
            elif allowed and set(observed) != allowed:
                status = 'different portrait'
            rows.writerow((visitor,','.join(observed),','.join(sorted(allowed or ())),status))
            if status in ('different portrait','missing installed portrait'):
                failures += 1
    return failures
