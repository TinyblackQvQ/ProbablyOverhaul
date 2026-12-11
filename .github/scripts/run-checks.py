"""Validate and run the registered ProbablyOverhaul checks without guessing entry points."""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time

ROOT = Path(__file__).resolve().parents[2]
MANIFEST = ROOT / "checks/suites.json"
LANES = {"public", "performance", "managed", "managed-performance", "installed", "parity", "manual"}
GAME_LANES = {"managed", "managed-performance"}
EXTERNAL_LANES = {"installed", "parity", "manual"}
NAME = re.compile(r"[a-z0-9-]+(?:/[a-z0-9-]+)?(?::[a-z0-9-]+)?")
SCENES = {"host", "opening", "shop", "dispatch-performance"}
KEYS = {"id", "module", "lane", "driver", "path", "args", "reason", "case", "game_json", "timeout"}


def load_manifest():
    suites = json.loads(MANIFEST.read_text(encoding="utf-8"))
    if not isinstance(suites, list) or not suites:
        raise ValueError("Suite manifest must be a nonempty JSON array.")
    ids, modules = set(), set()
    for row in suites:
        if not isinstance(row, dict) or set(row) - KEYS:
            raise ValueError(f"Unknown suite fields: {row!r}")
        name, module, lane, driver = (row.get(k) for k in ("id", "module", "lane", "driver"))
        if not isinstance(name, str) or not NAME.fullmatch(name) or name in ids:
            raise ValueError(f"Invalid or duplicate suite ID: {name!r}")
        if not isinstance(module, str) or not re.fullmatch(r"[a-z0-9-]+/[a-z0-9-]+", module):
            raise ValueError(f"Invalid module: {module!r}")
        directory = ROOT / "checks" / module
        if not directory.is_dir() or lane not in LANES:
            raise ValueError(f"Unknown module or lane: {name}.")
        if module == "general/temp-parity" and lane != "parity":
            raise ValueError(f"Version-pinned checks must use the manual parity lane: {name}.")
        if driver == "external":
            if lane not in EXTERNAL_LANES or not row.get("reason") or "path" in row:
                raise ValueError(f"Declare how {name} is run manually.")
        elif driver in {"project", "python"}:
            if lane in EXTERNAL_LANES:
                raise ValueError(f"Use an external entry with instructions for {name}.")
            path = Path(row["path"])
            suffix = {"project": ".csproj", "python": ".py"}[driver]
            resolved = (ROOT / path).resolve()
            if path.is_absolute() or resolved.suffix != suffix or not resolved.is_file() or not resolved.is_relative_to(directory.resolve()):
                raise ValueError(f"Invalid entry path for {name}: {path}.")
        elif driver == "validation":
            if lane not in GAME_LANES or not any(directory.glob("*.cs")) or "path" in row:
                raise ValueError(f"Invalid shared validation suite: {name}.")
        else:
            raise ValueError(f"Unknown suite driver: {name}.")
        if "case" in row and (driver != "validation" or module != "general/scenes" or row["case"] not in SCENES):
            raise ValueError(f"Invalid scene case for {name}.")
        if row.get("game_json") and (driver != "project" or lane not in GAME_LANES):
            raise ValueError(f"Game assemblies cannot be exposed by a public suite: {name}.")
        arguments = row.get("args", [])
        if not isinstance(arguments, list) or arguments not in ([], ["--performance"]):
            raise ValueError(f"Unexpected arguments for {name}.")
        if arguments and (module != "core/components" or lane != "performance"):
            raise ValueError(f"Unexpected performance probe: {name}.")
        timeout = row.get("timeout", 600)
        if not isinstance(timeout, int) or not 1 <= timeout <= 1800:
            raise ValueError(f"Invalid timeout for {name}.")
        ids.add(name)
        modules.add(module)

    tracked = subprocess.check_output(["git", "ls-files", "-z", "checks"], cwd=ROOT, text=True)
    actual = {"/".join(Path(f).parts[1:3]) for f in tracked.split("\0") if len(Path(f).parts) >= 4}
    if actual != modules:
        raise ValueError(f"Suite coverage drift: unregistered={sorted(actual-modules)}; no tracked files={sorted(modules-actual)}.")
    return suites


def command(row, options):
    driver = row["driver"]
    if driver == "python":
        return [sys.executable, row["path"]]
    args = ["-c", "Release"]
    if row["lane"] in GAME_LANES:
        args.append(f"-p:ManagedDir={options.managed_dir.resolve()}")
    if options.restore_source is not None:
        args += [f"-p:RestoreSources={options.restore_source.resolve()}", "-p:RestoreAdditionalProjectSources="]
    if driver == "project":
        if row.get("game_json"):
            args.append("-p:UseGameJson=true")
        if row.get("args"):
            args += ["--", *row["args"]]
        return [options.dotnet, "run", "--project", row["path"], *args]
    return [options.dotnet, "build", "checks/Validation.csproj", "-m:1", "-t:RunChecks",
            f'-p:CheckSuite={row["module"]}', f'-p:CheckCase={row.get("case", "")}', *args]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--lane", action="append", choices=sorted(LANES), default=[])
    parser.add_argument("--suite", action="append", default=[])
    parser.add_argument("--managed-dir", type=Path)
    parser.add_argument("--restore-source", type=Path, help="Optional local NuGet feed for offline validation.")
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--summary", type=Path)
    parser.add_argument("--list", action="store_true")
    parser.add_argument("--validate", action="store_true")
    options = parser.parse_args()

    try:
        suites = load_manifest()
        missing = set(options.suite) - {s["id"] for s in suites}
        if missing:
            raise ValueError(f"Unknown suite IDs: {sorted(missing)}.")
        selected = [s for s in suites if not (options.lane or options.suite)
                    or s["lane"] in options.lane or s["id"] in options.suite]
        if options.validate:
            print(f"Validated {len(suites)} entries across {len({s['module'] for s in suites})} directories.")
        if options.list:
            for row in selected:
                print(f'{row["id"]}\t{row["lane"]}\t{row.get("path") or row.get("reason") or "checks/Validation.csproj"}')
        if not (options.lane or options.suite):
            if not (options.list or options.validate):
                parser.error("Choose --lane, --suite, --list or --validate.")
            return 0
        if options.list:
            return 0
        if any(s["lane"] in GAME_LANES for s in selected):
            if not options.managed_dir or not (options.managed_dir / "Assembly-CSharp.dll").is_file():
                raise ValueError("Game-dependent lane requires --managed-dir with Assembly-CSharp.dll; checks did not run.")
        results = []
        for row in selected:
            label = row["id"]
            if row["driver"] == "external":
                results.append((label, "not-run", row["reason"]))
                print(f"NOT RUN {label}: {row['reason']}", flush=True)
                continue
            print(f"=== Running suite: {label} ===", flush=True)
            started = time.monotonic()
            try:
                process = subprocess.run(command(row, options), cwd=ROOT, timeout=row.get("timeout", 600), check=False)
                status, detail = ("passed", "") if process.returncode == 0 else ("failed", f"exit {process.returncode}")
            except subprocess.TimeoutExpired:
                status, detail = "failed", "timed out"
            except OSError as error:
                status, detail = "failed", str(error)
            results.append((label, status, detail or f"{time.monotonic() - started:.1f}s"))
        summary = ["| Suite | Status | Detail |", "| --- | --- | --- |"]
        for label, status, detail in results:
            summary.append(f"| {label} | {status} | {detail.replace('|', '/').replace(chr(10), ' ')} |")
        report = "\n".join(summary) + "\n"
        print(report, end="")
        if options.summary:
            with options.summary.open("a", encoding="utf-8") as output:
                output.write(report)
        return int(any(status != "passed" for _, status, _ in results))
    except (ValueError, TypeError, KeyError, OSError, subprocess.CalledProcessError) as error:
        print(error, file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
