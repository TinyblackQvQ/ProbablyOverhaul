"""Extract sound assignments made to the item returned by each REV13 factory."""

import re
from collections import defaultdict


FIELD = re.compile(r'\b(\w+)\.(sound\w+)\s*=\s*("([^"]*)"|null)\s*;')
TEXT = re.compile(r'\b(\w+)\.(shortDescription|flavorText)\s*=\s*LocHelper\.GetLocalized(\w+)\("([^"]+)"\);')
CALL = re.compile(r'(?:(\w+)\.)?(\w+)\(([^(){};]*)\)\s*;')
METHOD = re.compile(r'^\t(?:public|internal|protected|private) +(?:(?:static|override|virtual|new|sealed) +)*(\w+) +(\w+)\(([^\n]*)\)\s*\n\t\{(.*?)^\t\}', re.S | re.M)
CONSTRUCTOR = re.compile(r'\b(sound\w+)\s*=\s*(?:"([^"]+)"|null);')
FIELDS = ('soundDragStart','soundDragEnd','soundContainerOpen','soundContainerClose','soundSelect','soundActivate','soundUse','soundToggle','soundExamineOpen')


def extract(root, registration_directories=None):
    methods = defaultdict(list)
    factories = {}
    wrapped = {}
    species = {}
    source = (root/'FishSpecies.cs').read_text(encoding='utf-8-sig')
    for name, body in re.findall(r'public static readonly FishSpecies (\w+) = new FishSpecies\s*\{(.*?)\};',source,re.S):
        for field, value in re.findall(r'(\w+Identifier) = "([^"]+)"',body):
            species['FishSpecies.'+name+'.'+field] = value
    for path in root.glob('*.cs'):
        source = path.read_text(encoding='utf-8-sig')
        if ': ItemDirectory' in source:
            for token, qualified in re.findall(r'\bAdd\(("[^"]+"|FishSpecies\.[\w.]+),\s*\(\)\s*=>\s*([\w.]+)\(',source):
                item = token[1:-1] if token.startswith('"') else species[token]
                if registration_directories is not None:
                    registration_directories.setdefault(item, set()).add(path.stem)
                if item in factories and path.stem == 'UnusedDirectory':
                    continue
                factories[item] = qualified if '.' in qualified else path.stem+'.'+qualified
            # Add("id", () => Decorate(BaseFactory(...))) inherits the inner item's sounds
            # when the outer function returns that same parameter.
            for item, outer, inner in re.findall(
                    r'\bAdd\("([^"]+)",\s*\(\)\s*=>\s*([\w.]+)\(\s*([\w.]+)\([^()]*\)\)\);', source):
                qualify = lambda call: call if '.' in call else path.stem + '.' + call
                wrapped[item] = qualify(outer), qualify(inner)
        for match in METHOD.finditer(source):
            result, name, parameters, body = match.groups()
            parameters = [re.search(r'\bGameItem\s+(\w+)', p) for p in parameters.split(',')]
            methods[path.stem, name].append((result, parameters, body))
    constructor = (root/'GameItem.cs').read_text(encoding='utf-8-sig').split('public GameItem(string identifier',1)[1].split('state =',1)[0]
    defaults = dict(CONSTRUCTOR.findall(constructor))
    assert defaults.get('soundDragStart') and defaults.get('soundContainerOpen')
    evidence = {}
    def scan(owner, name, obj, body, out, seen):
        if (owner,name,obj) in seen:
            return
        seen = seen | {(owner,name,obj)}
        for line in body.splitlines():
            # Nested callbacks can assign new sounds at play time. They do not describe construction.
            if not line.startswith('\t\t') or line.startswith('\t\t\t'):
                continue
            if re.search(r'\b' + re.escape(obj) + r'\.ModifyTag\("machinery_drawn_power",', line):
                out['declaresMachineDraw'] = True
            for target, field, _, value in FIELD.findall(line):
                if target == obj:
                    out[field] = value
            for target, field, table, key in TEXT.findall(line):
                if target == obj:
                    out['flavor' if field=='flavorText' else 'description'] = table+':'+key
            for qualifier, callee, raw_args in CALL.findall(line):
                args = [v.strip() for v in raw_args.split(',')]
                if obj not in args:
                    continue
                cls = qualifier or owner
                if (cls, callee) == ('MachineHelper', 'SetupBatterySlot') and args[-1] == obj:
                    out['batterySocket'] = True
                candidates = [(parameters, sub) for _, parameters, sub in methods[cls,callee]
                              if len(parameters) >= len(args) and any(parameters[i] and arg == obj for i,arg in enumerate(args))]
                if len(candidates) == 1:
                    parameters, sub = candidates[0]
                    for i, arg in enumerate(args):
                        if arg == obj and parameters[i]:
                            scan(cls,callee,parameters[i][1],sub,out,seen)
    def resolve(owner,name,seen):
        if (owner,name) in seen:
            return 'unresolved',{}
        seen = seen | {(owner,name)}
        options = [body for result, _, body in methods[owner,name] if result == 'GameItem']
        if len(options) != 1:
            return 'unresolved',{}
        body = options[0]
        returned = set(re.findall(r'^\t\treturn (\w+);',body,re.M))
        if len(returned) != 1:
            forwarded = re.search(r'^\t\treturn (?:(\w+)\.)?(\w+)\(',body,re.M)
            if forwarded:
                return resolve(forwarded[1] or owner,forwarded[2],seen)
            return 'unresolved',{}
        obj = returned.pop()
        result = {}
        scan(owner,name,obj,body,result,set())
        # Defaults belong to genuinely new items. Wrapper factories can inherit additional sounds.
        new_item = re.search(r'\b'+re.escape(obj)+r'\s*=\s*(?:Empty\(|ItemDirectory\.CreateEmptyItem\(|new GameItemElement\(|GameItem\.Create\()',body)
        if new_item:
            return 'constructor',{**defaults,**result}
        creation = re.search(r'\b'+re.escape(obj)+r'\s*=\s*(?:(\w+)\.)?(\w+)\(',body)
        if creation:
            status,base = resolve(creation[1] or owner,creation[2],seen)
            if base:
                return 'inherited '+status,{**base,**result}
        return 'explicit fields',result
    for item, origin in factories.items():
        status, info = resolve(*origin.rsplit('.',1),set())
        if item in wrapped and wrapped[item][0] == origin:
            outer, inner = wrapped[item]
            wrappers = [(args, body) for result, args, body in methods[tuple(outer.rsplit('.',1))]
                        if result == 'GameItem' and len(args) == 1 and args[0]]
            if len(wrappers) == 1:
                args, body = wrappers[0]
                if set(re.findall(r'^\t\treturn (\w+);',body,re.M)) == {args[0][1]}:
                    inherited, base = resolve(*inner.rsplit('.',1), set())
                    info = {**{k:v for k,v in base.items() if k in FIELDS}, **info}
                    status = 'wrapped ' + inherited
        evidence[item] = origin,status,info
    return evidence
