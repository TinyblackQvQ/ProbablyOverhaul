"""Read actual item factories for the native module tooltip reference."""
import re

from item_audio import METHOD


def module_readouts(root):
    source = (root / 'ModuleDirectory.cs').read_text(encoding='utf-8-sig')
    plant_text = (root / 'PlantGeneticsText.cs').read_text(encoding='utf-8-sig')
    registered = {method: item for item, method in re.findall(r'Add\("([^"]+)", \(\) => (\w+)\(', source)}
    result = {}
    for method in METHOD.finditer(source):
        item = registered.get(method[2])
        if not item:
            continue
        body = method[4]
        init = re.search(r'ModuleHelper\.InitModuleItem\(\w+, "[^"]+"((?:, -?\d+){0,3})([^;]*);', body)
        if init is None and 'ModuleEffectHelper.InitNode(' not in body:
            continue
        stats = [int(n) for n in re.findall(r'-?\d+', init[1])] if init else []
        extra = None
        args = []
        if init:
            tail = init[2]
            local = re.search(r'LocHelper\.GetLocalized(?:Item\(|OrDefault\("Item", )"([^"]+)"(.*)', tail)
            plant = re.search(r'PlantGeneticsText\.(\w+)\(\)', tail)
            if local:
                extra = local[1]
                args = [int(n) for n in re.findall(r', (-?\d+)\b', local[2])]
            elif plant:
                text = next(m[4] for m in METHOD.finditer(plant_text) if m[2] == plant[1])
                extra = re.search(r'GetLocalizedItem\("([^"]+)"', text)[1]
            elif 'isShipModule: true' in tail:
                raise ValueError(f'unrecognized additional module effect in {method[2]}')
        result[item] = {'stats': (stats + [0, 0, 0])[:3], 'effect': extra, 'arguments': args}
    if not result:
        raise ValueError('no registered module factories')
    return result
