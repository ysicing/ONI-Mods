#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
managed="${ONI_MANAGED:-$HOME/Library/Application Support/Steam/steamapps/common/OxygenNotIncluded/OxygenNotIncluded.app/Contents/Resources/Data/Managed}"
references=()
for name in Assembly-CSharp Assembly-CSharp-firstpass 0Harmony Newtonsoft.Json netstandard \
  UnityEngine UnityEngine.CoreModule UnityEngine.IMGUIModule UnityEngine.ImageConversionModule UnityEngine.InputLegacyModule \
  UnityEngine.TextRenderingModule UnityEngine.UIModule UnityEngine.UI Unity.TextMeshPro; do
  references+=("-r:$managed/$name.dll")
done
resources=()
for catalog in translations/*.json; do
  resources+=("-resource:$catalog,OniKit.${catalog##*/}")
done
mkdir -p build/OniKit
python3 art/compile.py build/OniKit/anim/assets
mcs -langversion:7.2 -target:library -optimize+ -out:build/OniKit/OniKit.dll \
  "${resources[@]}" "${references[@]}" src/*.cs
cp mod.yaml mod_info.yaml LICENSE build/OniKit/

if [[ "${1:-}" == test ]]; then
  tmp=$(mktemp -d)
  trap 'rm -rf "$tmp"' EXIT
  mcs -langversion:7.2 -target:exe -out:"$tmp/KitTests.exe" "${resources[@]}" "${references[@]}" src/*.cs tests/KitTests.cs
  # 仅链接所需程序集，避免 Unity 自带的 mscorlib 覆盖本机 Mono 运行时。
  for name in Newtonsoft.Json UnityEngine.SharedInternalsModule UnityEngine.CoreModule UnityEngine 0Harmony Assembly-CSharp Assembly-CSharp-firstpass; do
    ln -s "$managed/$name.dll" "$tmp/$name.dll"
  done
  mono "$tmp/KitTests.exe" "$tmp"
fi
