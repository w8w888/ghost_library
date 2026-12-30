#!/bin/bash
# Builds everything into build/: the plugin DLL here, and the menu with the C# compiler that comes with Windows.
#   ./build.sh          ghost-library-windows.nar, ready to drop on SSP
#   ./build.sh tests    the test programs
# Needs WSL or Git Bash on Windows 10 or 11. First time only: python3 -m venv .tools && .tools/bin/pip install ziglang
set -e
cd "$(dirname "$0")"
c=/mnt/c; [ -d $c/Windows ] || c=/c            # Git Bash calls it /c
export MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL="*"      # and would turn /out: into a folder
python=.tools/bin/python; [ -e $python ] || python=.tools/Scripts/python.exe
net="$c/Windows/Microsoft.NET/Framework64/v4.0.30319"
version=$(tr -d "\r\n" < ../VERSION)
mkdir -p build
printf 'namespace GhostLibrary { static class Edition { public const string Version = "%s"; } }\n' "$version" > build/Version.cs
common=(/nologo /codepage:65001 /utf8output /optimize+ /warn:4 /platform:anycpu "/lib:C:\\Windows\\Microsoft.NET\\Framework64\\v4.0.30319\\WPF"
  /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.Web.Extensions.dll /r:System.Xml.dll
  /r:System.IO.Compression.dll /r:System.Windows.Forms.dll)
helper=(/resource:build\\shift_jis.dll,shift_jis.dll /resource:build\\shift_jis_version.dll,shift_jis_version.dll)
core=("${helper[@]}" build\\Version.cs app\\Text.cs app\\Tar.cs app\\Box.cs app\\Plain.cs app\\Charset.cs app\\Finder.cs app\\Pic.cs app\\Shell.cs app\\Balloon.cs app\\Library.cs app\\Measure.cs app\\Dates.cs app\\Ssp.cs)
ui=(app\\App.cs app\\Order.cs app\\Theme.cs app\\Tiles.cs app\\Window.cs /resource:app\\Theme.xaml,Theme.xaml /resource:app\\Window.xaml,Window.xaml
  /resource:app\\library.ico,library.ico /win32icon:app\\library.ico /win32manifest:app\\app.manifest)
cc() { $python -m ziglang cc -target x86-windows-gnu -Wall -Wextra "$@"; }
cc -Os -s -shared -o build/shift_jis.dll plugin/shift_jis.c
cc -Os -s -shared -DVERSION -o build/shift_jis_version.dll plugin/shift_jis.c
if [ "$1" = tests ]; then
  cc -O1 -shared -o build/old_shiori.dll tests/old_shiori.c
  cc -O1 -shared -DVERSION -o build/old_shiori_version.dll tests/old_shiori.c
  cc -O1 -o build/shift_jis_check.exe tests/shift_jis_check.c
  cc -O1 -DVERSION -o build/shift_jis_version_check.exe tests/shift_jis_check.c
  "$net/csc.exe" "${common[@]}" /out:build\\Survey.exe "${core[@]}" tests\\Survey.cs
  [ -f tests/Check.cs ] && "$net/csc.exe" "${common[@]}" /main:GhostLibrary.Check /out:build\\Check.exe "${core[@]}" "${ui[@]}" tests\\Check.cs
  "$net/csc.exe" "${common[@]}" /main:GhostLibrary.Drive /out:build\\Drive.exe "${core[@]}" tests\\Drive.cs
  exit 0
fi
cc -Os -s -shared -o build/ghost_library.dll plugin/ghost_library.c -luser32
"$net/csc.exe" "${common[@]}" /target:winexe /main:GhostLibrary.App /out:build\\GhostLibrary.exe "${core[@]}" "${ui[@]}"
$python -I - "$version" <<'P'
import sys, zipfile
files = {'install.txt': 'plugin/install.txt', 'descript.txt': 'plugin/descript.txt', 'readme.txt': 'plugin/readme.txt',
         'ghost_library.dll': 'build/ghost_library.dll', 'GhostLibrary.exe': 'build/GhostLibrary.exe'}
with zipfile.ZipFile('build/ghost-library-windows.nar', 'w', zipfile.ZIP_DEFLATED) as z:
    for name, path in files.items(): z.write(path, name)
print('Built build/ghost-library-windows.nar, version', sys.argv[1])
P
