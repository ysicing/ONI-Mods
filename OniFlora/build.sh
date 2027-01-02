#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
managed="${ONI_MANAGED:-$HOME/Library/Application Support/Steam/steamapps/common/OxygenNotIncluded/OxygenNotIncluded.app/Contents/Resources/Data/Managed}"
references=()
for name in Assembly-CSharp Assembly-CSharp-firstpass 0Harmony Newtonsoft.Json netstandard \
  UnityEngine UnityEngine.CoreModule \
  UnityEngine.UIModule UnityEngine.UI Unity.TextMeshPro; do
  references+=("-r:$managed/$name.dll")
done
resources=()
for catalog in translations/*.json; do
  resources+=("-resource:$catalog,OniFlora.${catalog##*/}")
done
mkdir -p build/OniFlora
# 固定使用 NuGet 的 net48 版本。离线构建可指定同版 DLL，安装包自带依赖。
python3 - <<'PY'
import hashlib
import io
import os
from pathlib import Path
import urllib.request
import zipfile

target = Path("build/OniFlora/PLib.dll")
cached = Path("../OniKit/build/OniKit/PLib.dll")
source = Path(os.environ.get("ONI_PLIB", target if target.is_file() else cached))
if source.is_file():
    data = source.read_bytes()
elif "ONI_PLIB" in os.environ:
    raise SystemExit(f"Missing ONI_PLIB: {source}")
else:
    url = "https://api.nuget.org/v3-flatcontainer/plib/4.25.0/plib.4.25.0.nupkg"
    with urllib.request.urlopen(url, timeout=30) as response:
        with zipfile.ZipFile(io.BytesIO(response.read())) as package:
            data = package.read("lib/net48/PLib.dll")
if hashlib.sha256(data).hexdigest() != "28d17ee798b06211d08688402a2d710ae6f73b55f9734e599b305732dcab9d70":
    raise SystemExit("Expected PLib 4.25.0 (net48). Check ONI_PLIB or remove build/OniFlora/PLib.dll.")
if source != target or not target.exists():
    target.write_bytes(data)
PY
references+=("-r:build/OniFlora/PLib.dll")
python3 -B art/compile.py build/OniFlora/anim/assets
mcs -langversion:7.2 -target:library -optimize+ -out:build/OniFlora/OniFlora.dll \
  "${resources[@]}" "${references[@]}" src/*.cs
cp mod.yaml mod_info.yaml LICENSE PLib-LICENSE.txt build/OniFlora/

if [[ "${1:-}" == test ]]; then
  tmp=$(mktemp -d)
  trap 'rm -rf "$tmp"' EXIT
  cp build/OniFlora/PLib.dll "$tmp/"
  mcs -langversion:7.2 -target:exe -out:"$tmp/FloraTests.exe" "${resources[@]}" "${references[@]}" src/*.cs tests/FloraTests.cs
  # 仅链接所需程序集，避免 Unity 自带的 mscorlib 覆盖本机 Mono 运行时。
  for name in Newtonsoft.Json UnityEngine.SharedInternalsModule UnityEngine.CoreModule UnityEngine 0Harmony Assembly-CSharp Assembly-CSharp-firstpass; do
    ln -s "$managed/$name.dll" "$tmp/$name.dll"
  done
  mono "$tmp/FloraTests.exe" "$tmp"
fi
