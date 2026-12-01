"""Run the offline UI-route and shop transaction checks against an installed REV13 game.
--stage-unity-check additionally builds the mouse/graphics probe. To run it, enable the
two staged mods in an independent player named "PO QA Input Verify" and launch with
-po-input-check. Its log ends with [PO.InputCheck] COMPLETE or FAILED.
"""
from pathlib import Path
from xml.etree import ElementTree as ET
import argparse
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[2]
SUITE = ROOT/'checks/playtest-ui'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--game', type=Path, default=Path('F:/Steam/steamapps/common/Probably Stolen'))
    parser.add_argument('--stage-unity-check', action='store_true')
    args = parser.parse_args()
    game = args.game.resolve()
    managed = game/'Probably Stolen_Data/Managed'
    game_property = '-p:GameDir='+str(game)
    def build(project, *extra):
        subprocess.run(['dotnet','build',str(project),'-m:1','-c','Release','-v:q',game_property,*extra],cwd=ROOT,check=True)
    build(SUITE/'PO.InputOffline.csproj')
    runner = ROOT/'dist/bin/PO.InputOffline/Release/net7.0/ProbablyOverhaul.Validation.dll'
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
