"""Extract the installed REV13 paper form artwork for appraisal settings and the storage coordinator."""
import argparse
import json
import struct
from pathlib import Path

import UnityPy

from panel_inputs import components, pointer, string_at, subtree


def pair(vector):
    return [vector.x, vector.y]


def export(game_data, output):
    output.mkdir(parents=True, exist_ok=True)
    menu = UnityPy.load(str(game_data / "level0"))
    manager, = [dict(components(obj))["CustomUIManager"] for obj in menu.objects
                if obj.type.name == "GameObject" and obj.peek_name() == "CustomUIManager"]
    # REV13 stripped serialized fields on CustomUIManager, followed to the actual prefab and image.
    templates = {}
    sprites = {}
    for role, offset in {"window": 32, "label": 44, "button": 56, "toggle": 80, "input": 104,
                         "scroll": 140, "remove": 164}.items():
        root = pointer(manager, offset)
        nodes = []
        for go, parts in subtree(root):
            transform = parts["RectTransform"].read()
            node = {"node": go.peek_name(), "pathId": go.path_id, "components": list(parts),
                    "anchorMin": pair(transform.m_AnchorMin), "anchorMax": pair(transform.m_AnchorMax),
                    "pivot": pair(transform.m_Pivot), "position": pair(transform.m_AnchoredPosition),
                    "sizeDelta": pair(transform.m_SizeDelta)}
            if "Image" in parts:
                image = parts["Image"]
                sprite = pointer(image, 88)
                if sprite.type.name != "Sprite":
                    raise ValueError(f"Unexpected Image sprite on {go.peek_name()}")
                obj = sprite.read()
                node["sprite"] = obj.m_Name
                if obj.m_Name not in sprites:
                    bitmap = obj.image
                    bitmap.save(output / (obj.m_Name + ".png"))
                    sprites[obj.m_Name] = {"file": sprite.assets_file.name, "pathId": sprite.path_id,
                                           "pixels": list(bitmap.size)}
            nodes.append(node)
        templates[role] = nodes
    for role, component in (("input", "TMP_InputField"), ("remove", "Button")):
        if not any(component in node["components"] for node in templates[role]):
            raise ValueError(f"REV13 {role} template has no {component}")
    frame = dict(components(pointer(manager, 32)))["CustomUIWindowFrame"]
    bindings = {role: pointer(frame, offset).read(check_read=False).m_GameObject.read().m_Name
                for role, offset in {"content": 32, "title": 44, "close": 56, "drag": 68}.items()}
    shop = UnityPy.load(str(game_data / "level1"))
    canvas, = [obj for obj in shop.objects if obj.type.name == "GameObject" and obj.peek_name() == "CanvasPaperUI"]
    parts = dict(components(canvas))
    layer = string_at(parts["CustomUICanvasAnchor"].get_raw_data(), 32)[0]
    if layer != "paper":
        raise ValueError(f"Unexpected window layer {layer}")
    scaler = parts["CanvasScaler"].get_raw_data()
    report = {"source": "Installed serialized templates; rows and controls are created at runtime.",
              "paperCanvas": {"name": canvas.peek_name(), "layer": layer, "resolution": struct.unpack_from("<ff", scaler, 44),
                              "matchWidthHeight": struct.unpack_from("<f", scaler, 56)[0]},
              "frameBindings": bindings, "templates": templates, "sprites": sprites}
    (output / "form.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"{len(templates)} templates, {len(sprites)} sprites -> {output}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game_data", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    export(args.game_data, args.output)
