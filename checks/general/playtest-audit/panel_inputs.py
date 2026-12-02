"""Read installed REV13 calendar, active-perk and appraisal control bindings without launching Unity."""
import argparse
import json
from pathlib import Path
import struct

import UnityPy
from UnityPy.classes.PPtr import PPtr


def pointer(reader, offset):
    file_id, path_id = struct.unpack_from("<iq", reader.get_raw_data(), offset)
    return PPtr(m_FileID=file_id, m_PathID=path_id, assetsfile=reader.assets_file).deref()


def components(game_object):
    for entry in game_object.read().m_Component:
        component = entry.component.deref()
        if component.type.name == "MonoBehaviour":
            script = component.read(check_read=False).m_Script.deref().read().m_ClassName
            yield script, component
        else:
            yield component.type.name, component


def owner(component):
    return component.read(check_read=False).m_GameObject.deref()


def subtree(root):
    parts = dict(components(root))
    yield root, parts
    for child in parts["RectTransform"].read().m_Children:
        yield from subtree(owner(child.deref()))


def string_at(raw, offset):
    length, = struct.unpack_from("<i", raw, offset)
    if not 0 <= length <= len(raw) - offset - 4:
        raise ValueError(f"Invalid REV13 serialized string length {length} at {offset}")
    end = offset + 4 + length
    return raw[offset + 4:end].decode("utf-8"), (end + 3) & ~3


def inspect(game_data):
    scene = UnityPy.load(str(Path(game_data) / "level1"))
    wanted = {"AdvCalendarUIManager", "InspectionUIManager"}
    controls = {obj.peek_name(): obj for obj in scene.objects
                if obj.type.name == "GameObject" and obj.peek_name() in wanted}
    calendar, inspector = (dict(components(controls[name]))[name] for name in ("AdvCalendarUIManager", "InspectionUIManager"))
    # Offsets are REV13 serialized fields, not GameObject IDs. Follow the actual scene -> prefab PPtrs.
    day = dict(components(pointer(calendar, 56)))["CalendarDayElement"]
    event_root = pointer(day, 68)
    event_parts = dict(components(event_root))
    event = event_parts["CalendarEventElement"]
    if pointer(event, 44).path_id != event_parts["Image"].path_id or "Button" not in event_parts:
        raise ValueError("The visible calendar event background and its pointer target no longer share a row.")
    event_text = pointer(event, 32)
    if dict(components(owner(event_text)))["TextMeshProUGUI"].path_id != event_text.path_id:
        raise ValueError("Missing calendar row caption.")
    detail_slots = []
    for offset in (68, 80):
        label = pointer(calendar, offset)
        if dict(components(owner(label)))["TextMeshProUGUI"].path_id != label.path_id:
            raise ValueError("Calendar detail target is not a visible TMP label.")
        detail_slots.append(owner(label).peek_name())
    if len(set(detail_slots)) != 2:
        raise ValueError("Calendar detail title and description resolved to the same object.")
    perk_container = pointer(calendar, 388)
    perk_grid = dict(components(perk_container))["GridLayoutGroup"]
    cell = struct.unpack_from("<ff", perk_grid.get_raw_data(), 60)
    perk_root = pointer(calendar, 400)
    perk_parts = dict(components(perk_root))
    if min(cell) <= 0 or "Image" not in perk_parts or "StartingPerkElement" not in perk_parts:
        raise ValueError("Status perk grid no longer supplies a nonempty cell and hover graphic.")

    form = pointer(inspector, 404)
    price_field = pointer(inspector, 416)
    tree = list(subtree(form))
    if not any(parts.get("TMP_InputField") and parts["TMP_InputField"].path_id == price_field.path_id for _, parts in tree):
        raise ValueError("Appraisal input is not in the active inspection form.")
    steps = []
    for button_object, parts in tree:
        button = parts.get("Button")
        if not button:
            continue
        raw = button.get_raw_data()
        method = b"ChangeAppraisalServicePrice"
        position = raw.find(method)
        if position < 0:
            continue
        name, end = string_at(raw, position - 4)
        mode, = struct.unpack_from("<i", raw, end)
        if name != method.decode() or mode != 3:
            raise ValueError("Expected an integer UnityEvent callback on the appraisal step button.")
        _, offset = string_at(raw, end + 4 + 12)  # object argument type after the PPtr
        argument, = struct.unpack_from("<i", raw, offset)
        caption = next(child["TextMeshProUGUI"] for _, child in subtree(button_object) if "TextMeshProUGUI" in child)
        displayed, _ = string_at(caption.get_raw_data(), 88)  # serialized TMP m_text
        if int(displayed.replace("−", "-")) != argument:
            raise ValueError(f"{button_object.peek_name()} displays {displayed} but applies {argument}")
        steps.append({"object": button_object.peek_name(), "caption": displayed, "nativeDelta": argument})
    if sorted(step["nativeDelta"] for step in steps) != [-100, -10, -5, -1, 1, 5, 10, 100]:
        raise ValueError(f"Unexpected active appraisal form denominations: {steps}")
    return {"calendarEvent": event_root.peek_name(), "eventDetails": detail_slots, "perkPrefab": perk_root.peek_name(),
            "perkCell": cell, "estimateSteps": steps}


def write_report(game_data, output):
    result = inspect(game_data)
    Path(output).write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game-data", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    write_report(args.game_data, args.output)
