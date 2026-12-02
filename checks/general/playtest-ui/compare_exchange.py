"""Compare the exchange sheet drawn by REV13 and PO in the two runtime view captures."""
from argparse import ArgumentParser
import json
from pathlib import Path


def compare(directory):
    def read(name):
        return json.loads((directory / f"{name}-exchange.json").read_text(encoding="utf-8-sig"))

    original, po = read("rev13"), read("po")
    for key in ("screen", "locale"):
        if original[key] != po[key]:
            raise ValueError(f"Capture {key} differs: {original[key]} / {po[key]}")
    for group in ("images", "texts"):
        expected, actual = original[group], po[group]
        if len(expected) != len(actual):
            raise ValueError(f"Visible {group}: expected {len(expected)}, got {len(actual)}")
        for i, (a, b) in enumerate(zip(expected, actual)):
            for key in ("sprite", "imageColor") if group == "images" else ("text", "font", "textColor"):
                if a[key] != b[key]:
                    raise ValueError(f"{group}[{i}] {key}: expected {a[key]!r}, got {b[key]!r}")
            if group == "texts" and abs(a["fontSize"] - b["fontSize"]) > .1:
                raise ValueError(f"{group}[{i}] font size: {a['fontSize']} / {b['fontSize']}")
            if max(abs(x-y) for x,y in zip(a["rect"], b["rect"])) > 1:
                raise ValueError(f"{group}[{i}] {a.get('sprite',a.get('text'))!r}: expected screen rect {a['rect']}, got {b['rect']}")
    print(f"Matched {len(po['images'])} images and {len(po['texts'])} labels at {po['screen']} ({po['locale']}).")


if __name__ == "__main__":
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    compare(parser.parse_args().directory)
