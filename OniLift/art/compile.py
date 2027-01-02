"""复用仓库的 KAnim 编码器，移动轿厢使用独立的五帧门动画。"""

from pathlib import Path
import subprocess
import sys
import xml.etree.ElementTree as ET

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "OniKit" / "art"))
from compile import write_kanim


def render(path, defs, pictures, width, height, padding):
    stride = width * 2 + padding * 2
    sheet = ['<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" '
             f'width="{stride * len(pictures)}" height="{height * 2 + 2 * padding}">', defs]
    for i, art in enumerate(pictures):
        sheet.append(f'<svg x="{stride * i + padding}" y="{padding}" width="{width * 2}" height="{height * 2}" '
                     f'viewBox="0 0 {width} {height}">{art}</svg>')
    sheet.append("</svg>")
    subprocess.run(["rsvg-convert", "-o", str(path)], input="".join(sheet).encode(), check=True)


def cabin(frame):
    # 两扇门往外收进侧柱。玻璃保留透明度，运行时能看到真实乘客。
    door = (f'<g transform="translate(18 0) scale({1 - frame / 4} 1) translate(-18 0)">'
            '<use xlink:href="#door"/></g>') if frame < 4 else ""
    return '<use xlink:href="#cage"/>' + door + f'<g transform="translate(128 0) scale(-1 1)">{door}</g>'


def build(output):
    model = ET.parse(Path(__file__).with_name("Lift.svg"))
    defs = ET.tostring(model.find("{*}defs"), encoding="unicode")
    name = "onilift_cabin"
    folder = output / name
    folder.mkdir(parents=True, exist_ok=True)
    sprites = {f"door{i}": (cabin(i), 400, 600) for i in range(5)}
    states = {"idle": [["door0"]], "open": [["door4"]],
              "opening": [["door1"], ["door2"], ["door3"]], "closing": [["door3"], ["door2"], ["door1"]]}
    render(folder / (name + ".png"), defs, [s[0] for s in sprites.values()], 128, 192, 2)
    write_kanim(folder, name, sprites, states, 5, 1, (260, 388), (400, 600))

    for kind, height in (("station", 192), ("shaft", 64)):
        name = "onilift_" + kind
        folder = output / name
        folder.mkdir(parents=True, exist_ok=True)
        body = f'<use xlink:href="#{kind}"/>'
        bounds = (400, height * 200 // 64)
        icon = body + cabin(0) if kind == "station" else body
        scale = 184 / max(bounds)
        sprites = {"ui": (icon, bounds[0] * scale, bounds[1] * scale),
                   "place": (icon, *bounds), "idle": (body, *bounds)}
        if kind == "station":
            for state, color in (("on", "#7fffc6"), ("off", "#938988"), ("blocked", "#ff6755")):
                lamp = f'<circle cx="64" cy="16" r="6" fill="{color}"/>'
                sprites[state] = (body + lamp, *bounds)
        states = {k: [[k]] for k in sprites}
        render(folder / (name + ".png"), defs, [s[0] for s in sprites.values()], 128, height, 2)
        write_kanim(folder, name, sprites, states, len(sprites), 1, (260, height * 2 + 4), bounds)


if __name__ == "__main__":
    build(Path(sys.argv[1]))
