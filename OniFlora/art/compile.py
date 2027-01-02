"""编译朝暮花、种子与生态温室的游戏动画。"""

import math
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

# 复用仓库的 KAnim 编码器。只有源码构建需要它，游戏中无需安装 OniKit。
sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "OniKit" / "art"))
from compile import write_kanim


def effects(frame, night):
    parts = []
    if not night:
        radius = 43 + 3 * math.sin(frame * math.pi / 5)
        parts.append(f'<circle cx="48" cy="40" r="{radius}" fill="url(#halo)"/>')
    for index, x in enumerate((15, 78, 66) if not night else (39, 53, 47)):
        t = ((frame + 3 * index) % 10) / 10
        x += 4 * math.sin(t * math.tau + index)
        y = (29 - 23 * t) if not night else (22 - 17 * t)
        alpha = math.sin(t * math.pi)
        fill, stroke = ("#ffda6e", "#fff8bc") if night else ("#4dc5fa", "#e4ffff")
        parts.append(
            f'<circle cx="{x}" cy="{y}" r="{2 + t * 3.5}" opacity="{alpha}" '
            f'fill="{fill}" fill-opacity=".6" stroke="{stroke}" stroke-width="1.8"/>'
        )
    return "".join(parts)


def compile_art(output, seed):
    name = "oniflora_dawnbloom" + ("_seed" if seed else "")
    folder = output / name
    folder.mkdir(parents=True, exist_ok=True)
    size = 80 if seed else 200
    bounds = (size, size)
    target = "seed" if seed else "day"
    icon = f'<use xlink:href="#{target}"/>'
    sprites = {"ui": (icon, 184, 184), target: (icon, *bounds)}
    states = {"ui": [["ui"]]}
    if seed:
        states["object"] = [["seed"]]
    else:
        from plants import juvenile

        for i, stage in enumerate(("seedling", "leafing", "budding")):
            sprites[stage] = (juvenile("DawnBloom", i), *bounds)
            states[stage] = [[stage]]
        states["place"] = states["idle_full"] = [["day"]]
        sprites["night"] = ('<use xlink:href="#night"/>', *bounds)
        sprites["wilt"] = ('<use xlink:href="#wilt"/>', *bounds)
        states["wilt"] = [["wilt"]]
        for phase in ("day", "night"):
            states[phase] = []
            for i in range(10):
                symbol = phase + str(i)
                sprites[symbol] = (effects(i, phase == "night"), *bounds)
                states[phase].append([phase, symbol])

    ns = "http://www.w3.org/2000/svg"
    ET.register_namespace("", ns)
    ET.register_namespace("xlink", "http://www.w3.org/1999/xlink")
    model = ET.parse(Path(__file__).with_name("DawnBloom.svg"))
    cols = 2 if seed else 5
    rows = (len(sprites) + cols - 1) // cols
    slot = 196
    sheet = [
        (
            f'<svg xmlns="{ns}" xmlns:xlink="http://www.w3.org/1999/xlink" '
            f'width="{cols * slot}" height="{rows * slot}">'
        ),
        ET.tostring(model.find("{*}defs"), encoding="unicode"),
    ]
    for i, (art, _, _) in enumerate(sprites.values()):
        x, y = i % cols * slot + 2, i // cols * slot + 2
        sheet.append(f'<svg x="{x}" y="{y}" width="192" height="192" viewBox="0 0 96 96">{art}</svg>')
    sheet.append("</svg>")
    subprocess.run(
        ["rsvg-convert", "-o", str(folder / (name + ".png"))], input="".join(sheet).encode(), check=True
    )
    write_kanim(folder, name, sprites, states, cols, rows, (slot, slot), bounds)


def greenhouse(output):
    name = "oniflora_greenhouse"
    folder = output / name
    folder.mkdir(parents=True, exist_ok=True)
    frame = '<use xlink:href="#case"/>'
    light = '<use xlink:href="#light"/>'
    # 目录图标展示植物。建筑本体只画玻璃、灯和水面，植株由游戏分别播放动画。
    icon = frame + light + '<g transform="translate(102 49)"><use xlink:href="#day"/></g>'
    bounds = (600, 600)
    sprites = {"ui": (icon, 184, 184), "case": (frame, *bounds), "light": (light, *bounds)}
    states = {"ui": [["ui"]], "place": [["case"]], "idle": [["case"]], "off": [["case"]], "on": []}
    for i in range(12):
        key = f"ripple{i}"
        pieces = []
        for x, delay in ((62, 2), (78, 9), (221, 7), (239, 0)):
            t = (i + delay) % 12 / 12
            pieces.append(f'<circle cx="{x + 3 * math.sin(t * math.tau)}" cy="{256 - 47 * t}" '
                          f'r="{2 + 3 * t}" opacity="{math.sin(t * math.pi)}" fill="#bfffee" '
                          'fill-opacity=".4" stroke="#e5fff8" stroke-width="2"/>')
        sprites[key] = ("".join(pieces), *bounds)
        states["on"].append([key, "light", "case"])
    defs = "".join(ET.tostring(ET.parse(Path(__file__).with_name(f)).find("{*}defs"), encoding="unicode")
                   for f in ("EcoGreenhouse.svg", "DawnBloom.svg"))
    sheet = ['<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" '
             'width="1552" height="1552">', defs]
    for i, (art, _, _) in enumerate(sprites.values()):
        x, y = i % 4 * 388 + 2, i // 4 * 388 + 2
        sheet.append(f'<svg x="{x}" y="{y}" width="384" height="384" viewBox="0 0 300 300">{art}</svg>')
    sheet.append("</svg>")
    subprocess.run(["rsvg-convert", "-o", str(folder / (name + ".png"))],
                   input="".join(sheet).encode(), check=True)
    write_kanim(folder, name, sprites, states, 4, 4, (388, 388), bounds)


if __name__ == "__main__":
    from plants import compile_all

    output = Path(sys.argv[1])
    for seed in (False, True):
        compile_art(output, seed)
    compile_all(output, write_kanim)
    greenhouse(output)
