"""Export REV13's authored Jackson stage and HUD bindings from an installed level1."""
import argparse
import json
import re
import struct
from pathlib import Path

import UnityPy
from panel_inputs import components, owner, pointer, subtree


def vector(value):
    return [round(getattr(value, axis), 4) for axis in "xyz" if hasattr(value, axis)]


def rect(go):
    t = dict(components(go))["RectTransform"].read()
    return {"node": go.peek_name(), "pathId": go.path_id, "parent": t.m_Father.read().m_GameObject.read().m_Name,
            "anchorMin": vector(t.m_AnchorMin), "anchorMax": vector(t.m_AnchorMax), "pivot": vector(t.m_Pivot),
            "anchoredPosition": vector(t.m_AnchoredPosition), "sizeDelta": vector(t.m_SizeDelta), "scale": vector(t.m_LocalScale)}


def export(game_data, source, dest):
    dest.mkdir(parents=True, exist_ok=True)
    level = UnityPy.load(str(game_data / "level1"))
    objects = {o.peek_name(): o for o in level.objects if o.type.name == "GameObject"}
    def component(name):
        return dict(components(objects[name]))[name]
    # REV13's stripped MonoBehaviours store references as fileID + pathID.
    scene_map = component("MapUIManager")
    stage = pointer(scene_map, 80)
    subtree_root = dict(components(stage))["Transform"].read()
    layer, = subtree_root.m_Children
    sprite_renderer = dict(components(owner(layer.deref())))["SpriteRenderer"].read()
    sprite = sprite_renderer.m_Sprite.read()
    image = sprite.image
    image.save(dest / "rev13-jackson-stage.png")
    location = (source / "DrJacksonLocation.cs").read_text(encoding="utf-8-sig")
    constants = {k: float(v) for k, v in re.findall(r"private const float SHEET_(\w+) = (-?[\d.]+)f", location)}
    if len(constants) != 4 or subtree_root.m_LocalPosition.x or subtree_root.m_LocalPosition.y:
        raise ValueError("REV13 tablet geometry changed")
    w, h = image.size
    ppu = sprite.m_PixelsToUnits
    tablet_x = w * sprite.m_Pivot.x + constants["X"] * ppu
    tablet_y = h * (1 - sprite.m_Pivot.y) - constants["Y"] * ppu
    hw = constants["WIDTH"] * ppu / 2
    hh = constants["HEIGHT"] * ppu / 2
    panel = pointer(scene_map, 116)
    button, = [o for o, parts in subtree(panel) if "Button" in parts and
               b"LeaveUpgradeMerchant" in parts["Button"].get_raw_data()]
    manager = component("ReputationUIManager")
    display = dict(components(objects["CreditDisplay"]))["StoreCreditDisplay"]
    camera = objects["Emporium_camera"]
    cam = dict(components(camera))
    cam_data = cam["Camera"].read_typetree()
    def canvas(name):
        data = dict(components(objects[name]))["CanvasScaler"].get_raw_data()
        return {"node": name, "referenceResolution": list(struct.unpack_from("<ff", data, 44)),
                "widthHeightMatch": struct.unpack_from("<f", data, 56)[0]}
    layout = {"basis": "REV13 level1 serialized objects and DrJacksonLocation.EnsureSheetTablet",
              "stage": {"node": stage.peek_name(), "sprite": sprite.m_Name, "pixels": image.size,
                        "pixelsPerUnit": ppu, "pivot": vector(sprite.m_Pivot), "sortingOrder": sprite_renderer.m_SortingOrder},
              "authoredCamera": {"node": camera.peek_name(), "position": vector(cam["Transform"].read().m_LocalPosition),
                                 "orthographicSize": cam_data["orthographic size"]},
              "tablet": {"stageLocal": constants, "spritePixelRectFromTopLeft": [tablet_x-hw,tablet_y-hh,tablet_x+hw,tablet_y+hh]},
              "returnButton": rect(button), "moneyTextBeforeTravel": rect(owner(pointer(display,32))),
              "notification": rect(pointer(manager,164)), "notificationText": rect(owner(pointer(manager,176))),
              "canvases": [canvas(name) for name in ("CanvasScreen","CanvasScreenLayer2")]}
    (dest / "rev13-scene.json").write_text(json.dumps(layout, indent=2, ensure_ascii=False), encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game_data", type=Path)
    parser.add_argument("rev13_source", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    export(args.game_data, args.rev13_source, args.output)
