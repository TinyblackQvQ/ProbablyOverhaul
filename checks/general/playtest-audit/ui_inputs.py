"""Run the offline UI-route and shop transaction checks against an installed REV13 game.
--stage-unity-check builds the two packages under dist/playtest-audit/ui-input/Mods.
Enable these packages in the existing test installation and launch it with
-po-input-check. Its log ends with [PO.InputCheck] COMPLETE or FAILED.
"""
from pathlib import Path
from xml.etree import ElementTree as ET
import argparse
import os
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[3]
SUITE = ROOT/'checks/general/playtest-ui'


def _default_game_dir():
    env_value = os.environ.get('GAME_DIR', '').strip()
    if env_value:
        return Path(env_value)
    dotenv = ROOT/'.env'
    if dotenv.is_file():
        for raw in dotenv.read_text(encoding='utf-8-sig').splitlines():
            line = raw.strip()
            if not line or line.startswith('#') or '=' not in line:
                continue
            key, value = line.split('=', 1)
            if key.strip() != 'GAME_DIR':
                continue
            value = value.strip()
            if len(value) >= 2 and value[0] == value[-1] and value[0] in ('"', "'"):
                value = value[1:-1]
            else:
                value = value.split('#', 1)[0].strip()
            if value:
                return Path(value)
    return None


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--game', type=Path, default=_default_game_dir(), help='Game install directory (defaults to GAME_DIR from env or repo .env)')
    parser.add_argument('--stage-unity-check', action='store_true')
    parser.add_argument('--stage-rev13-views', action='store_true', help='Build only the standalone REV13 screen capture package')
    args = parser.parse_args()
    if args.game is None:
        parser.error('Missing --game; pass --game or set GAME_DIR in the environment or repository .env.')
    game = args.game.resolve()
    managed = game/'Probably Stolen_Data/Managed'
    game_property = '-p:GameDir='+str(game)
    def build(project, *extra):
        subprocess.run(['dotnet','build',str(project),'-m:1','-c','Release','-v:q',game_property,*extra],cwd=ROOT,check=True)
    if args.stage_rev13_views:
        build(SUITE/'PO.Rev13Views.csproj')
        package = ROOT/'dist/playtest-audit/rev13-views/Mods/Rev13Views'
        package.mkdir(parents=True,exist_ok=True)
        assembly = 'ProbablyOverhaul.Rev13Views.dll'
        shutil.copy2(ROOT/'dist/bin/PO.Rev13Views/Release/netstandard2.1'/assembly, package/assembly)
        manifest = ET.Element('Manifest')
        for key,value in {'ID':'tinyblack.qa.rev13views','Name':'REV13 view capture','ModVersion':'0.1.0','Author':'PO QA',
                          'Description':'Runtime captures of the original certificate and Jackson shop.'}.items():
            ET.SubElement(manifest,key).text=value
        ET.SubElement(ET.SubElement(manifest,'Assemblies'),'Assembly').text=assembly
        caps = ET.SubElement(manifest,'Capabilities')
        for cap in ('reflection-external','files'):
            ET.SubElement(caps,'Capability').text=cap
        ET.ElementTree(manifest).write(package/'manifest.xml',encoding='utf-8',xml_declaration=True)
        print(package,flush=True)
        return
    build(SUITE/'PO.InputOffline.csproj')
    runner = ROOT/'dist/bin/PO.InputOffline/Release/net10.0/ProbablyOverhaul.Validation.dll'
    subprocess.run(['dotnet',str(runner),str(managed),str(ROOT)],cwd=ROOT,check=True)
    if not args.stage_unity_check:
        return

    stage = ROOT/'dist/playtest-audit/ui-input/Mods'
    build(ROOT/'mod/ProbablyOverhaul.Mod.csproj','-p:ModPackageDir='+str(stage/'ProbablyOverhaul'))
    build(SUITE/'PO.InputCheck.csproj')
    package = stage/'PO.InputChecks'
    package.mkdir(parents=True,exist_ok=True)
    probe = ROOT/'dist/bin/PO.InputCheck/Release/netstandard2.1/ProbablyOverhaul.ScenePrototype.dll'
    shutil.copy2(probe,package/probe.name)
    manifest = ET.Element('Manifest')
    for key, val in {'ID':'tinyblack.po.uiinputs','Name':'PO Input Checks','ModVersion':'0.1.0','Author':'PO QA','Description':'Raycast, pointer, layout and checkout tests for a temporary QA world.'}.items():
        ET.SubElement(manifest,key).text = val
    ET.SubElement(ET.SubElement(manifest,'Prerequisites'),'Mod').text = 'tinyblack.probablyoverhaul'
    ET.SubElement(ET.SubElement(manifest,'Assemblies'),'Assembly').text = probe.name
    capabilities = ET.SubElement(manifest,'Capabilities')
    for capability in ('reflection-external','files'):
        ET.SubElement(capabilities,'Capability').text = capability
    ET.ElementTree(manifest).write(package/'manifest.xml', encoding='utf-8',xml_declaration=True)
    print(stage,flush=True)


if __name__=='__main__':
    main()
