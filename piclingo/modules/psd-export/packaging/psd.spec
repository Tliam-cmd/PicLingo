# Standalone PSD worker; writes runtime state to the user data directory via PICLINGO_PSD_HOME.
from pathlib import Path
from PyInstaller.utils.hooks import collect_submodules

root = Path(SPECPATH).parent
datas = [(str(root / 'config.json'), '.'), (str(root / 'adapters'), 'adapters'), (str(root / 'photoshop'), 'photoshop')]
analysis = Analysis([str(root / 'service.py')], pathex=[str(root)], datas=datas,
                    hiddenimports=collect_submodules('fontTools.ttLib.tables'),
                    excludes=['tkinter', 'pytest', 'matplotlib', 'scipy', 'pandas', 'numpy'], noarchive=False)
archive = PYZ(analysis.pure)
executable = EXE(archive, analysis.scripts, [], exclude_binaries=True, name='PicLingoPSD',
                 console=True, debug=False, strip=False, upx=False)
collection = COLLECT(executable, analysis.binaries, analysis.datas, strip=False, upx=False, name='PicLingoPSD')
