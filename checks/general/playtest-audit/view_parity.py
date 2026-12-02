"""Compare two runtime captures of the appraisal form and Jackson scene at equal resolution and locale."""
import argparse
import json
from pathlib import Path


def compare(original, restored, tolerance):
    failures = []
    pairs = []
    for scene in ("appraisal-0", "appraisal-3", "jackson"):
        def load(directory, prefix):
            base = directory / f"{prefix}-{scene}"
            if not base.with_suffix(".png").is_file():
                raise ValueError(f"Missing runtime screenshot: {base}.png")
            return json.loads(base.with_suffix(".json").read_text(encoding="utf-8-sig"))

        a, b = load(original, "rev13"), load(restored, "po")
        if (a["screen"], a["locale"]) != (b["screen"], b["locale"]):
            raise ValueError(f"{scene}: capture both games at the same resolution and in the same language")

        def node(label, reference, actual, fields):
            name = f"{scene}/{label}"
            pairs.append(name)
            for field in fields:
                if field not in reference or field not in actual:
                    failures.append(f"{name}.{field} missing")
                elif field == "rect":
                    if any(abs(x - y) > tolerance for x, y in zip(reference[field], actual[field], strict=True)):
                        failures.append(f"{name}.rect: {reference[field]} -> {actual[field]}")
                elif reference[field] != actual[field]:
                    failures.append(f"{name}.{field}: {reference[field]!r} -> {actual[field]!r}")

        if scene == "jackson":
            for role in ("frontGrid", "backGrid", "groundWindow", "ground", "leftPocket", "backpack", "rightPocket", "return", "cash", "tablet"):
                fields = {"return": ("rect", "visible", "sprite", "interactable"),
                          "cash": ("rect", "visible", "text", "textColor")}.get(role, ("rect",) if role == "tablet" else ("rect", "visible"))
                node(role, a[role], b[role], fields)
            for prefix, capture in (("rev13", a), ("po", b)):
                if not capture["stock"]:
                    failures.append(f"{prefix}/{scene} has no stock after arrival")
            continue
        node("window", a["window"], b["window"], ("rect", "sprite", "imageColor", "visible"))
        node("viewport", a["viewport"], b["viewport"], ("rect", "visible"))
        for group, fields in {"texts": ("rect", "text", "fontSize", "font", "textColor"),
                              "buttons": ("rect", "interactable", "sprite"),
                              "toggles": ("rect", "interactable", "allowed")}.items():
            if len(a[group]) != len(b[group]):
                failures.append(f"{scene}/{group}: {len(a[group])} -> {len(b[group])}")
            for i, (left, right) in enumerate(zip(a[group], b[group])):
                node(f"{group}[{i}]", left, right, fields)
    return pairs, failures


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rev13", type=Path, help="directory containing rev13-*.json/png")
    parser.add_argument("po", type=Path, help="directory containing po-*.json/png")
    parser.add_argument("--tolerance", type=float, default=1.0, help="per-edge tolerance in screen pixels")
    args = parser.parse_args()
    pairs, failures = compare(args.rev13, args.po, args.tolerance)
    for failure in failures:
        print(failure)
    print(f"{len(pairs)} controls or scene regions compared, {len(failures)} differences")
    raise SystemExit(bool(failures))
