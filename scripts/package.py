"""Build the x64 app, package the selected runtime notices and produce a setup and portable zip."""
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import zipfile

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'artifacts'
PORTABLE = OUT / 'portable'
NSIS = shutil.which('makensis') or str(Path(os.environ.get('ProgramFiles(x86)', '')) / 'NSIS' / 'makensis.exe')


def run(*args):
    subprocess.run(args, cwd=ROOT, check=True)


def notices():
    assets = json.loads((ROOT / 'src/Desktop/obj/project.assets.json').read_text(encoding='utf-8-sig'))
    roots = [Path(p) for p in assets['packageFolders']]
    versions = {d['name'].lower(): d['version'].strip('[]').split(',')[0].strip()
                for frame in assets['project']['frameworks'].values()
                for d in frame.get('downloadDependencies', [])}
    for package, name, out in [
            ('microsoft.netcore.app.runtime.win-x64', 'LICENSE.TXT', 'DOTNET-LICENSE.txt'),
            ('microsoft.windowsdesktop.app.runtime.win-x64', 'LICENSE', 'DESKTOP-LICENSE.txt'),
            ('microsoft.netcore.app.runtime.win-x64', 'THIRD-PARTY-NOTICES.TXT', 'RUNTIME-NOTICES.txt')]:
        path = next(root / package / versions[package] / name for root in roots
                    if (root / package / versions[package] / name).is_file())
        shutil.copyfile(path, PORTABLE / out)


def main():
    PORTABLE.mkdir(parents=True, exist_ok=True)
    run('dotnet', 'run', '--project', 'src/SurvivalMode', '-c', 'Release', '--', '--self-test')
    run('dotnet', 'publish', 'src/Desktop', '-r', 'win-x64', '-c', 'Release', '--self-contained', 'true',
        '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true',
        '-p:EnableCompressionInSingleFile=true', '-o', str(PORTABLE))
    for name in ('README.md', 'START-AR.md'):
        shutil.copyfile(ROOT / name, PORTABLE / name)
    notices()
    run(NSIS, '/V2' if os.name == 'nt' else '-V2', 'installer/SurvivalMode.nsi')
    archive = OUT / 'SurvivalMode-Portable-x64.zip'
    with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED) as z:
        for name in ('SurvivalMode.exe', 'README.md', 'START-AR.md', 'DOTNET-LICENSE.txt',
                     'DESKTOP-LICENSE.txt', 'RUNTIME-NOTICES.txt'):
            z.write(PORTABLE / name, 'SurvivalMode/' + name)
    with (OUT / 'SHA256SUMS.txt').open('w', encoding='ascii', newline='\n') as sums:
        for file in (archive, OUT / 'SurvivalMode-Setup-x64.exe'):
            sums.write(hashlib.sha256(file.read_bytes()).hexdigest() + '  ' + file.name + '\n')


if __name__ == '__main__':
    main()
