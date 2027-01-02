"""由原创图像和矢量部件生成独立菜单、预览和分层运行状态，尺寸以每格 200 个动画单位计。"""
from pathlib import Path
from struct import pack
import json
import subprocess
import sys
import xml.etree.ElementTree as ET


def integer(*values):
    return pack("<" + "I" * len(values), *values)


def floats(*values):
    return pack("<" + "f" * len(values), *values)


def string(text):
    raw = text.encode("utf-8")
    return integer(len(raw)) + raw


def symbol_id(name):
    # Klei 的符号编号采用不区分大小写的 SDBM。
    value = 0
    for char in name.lower():
        value = (value * 65599 + ord(char)) & 0xffffffff
    return value


def drawing(element):
    return "".join(ET.tostring(child, encoding="unicode") for child in element)


def write_kanim(folder, name, sprites, states, columns, rows, slot, bounds, *, fit_layers=False):
    # 图集坐标从左上起算。每格留两像素，防止缩放时采到旁边的图层。
    table = integer(len(sprites))
    build = b"BILD" + integer(10, len(sprites), len(sprites)) + string(name)
    for index, (symbol, (_, width, height)) in enumerate(sprites.items()):
        code = symbol_id(symbol)
        table += integer(code) + string(symbol)
        build += integer(code, code, 0, 0, 1)
        x, y = index % columns, index // columns
        u, v = 2 / slot[0], 2 / slot[1]
        if symbol == "ui":
            scale = min((slot[0] - 4) / width, (slot[1] - 4) / height)
            u, v = (1 - width * scale / slot[0]) / 2, (1 - height * scale / slot[1]) / 2
        build += integer(0, 1, 0) + floats(0, 0, width, height, (x + u) / columns,
            (y + v) / rows, (x + 1 - u) / columns, (y + 1 - v) / rows)
    (folder / (name + "_build.bytes")).write_bytes(build + table)

    frames = [frame for sequence in states.values() for frame in sequence]
    anim = b"ANIM" + integer(5, sum(map(len, frames)), len(frames), len(states))
    for state, sequence in states.items():
        anim += string(state) + integer(symbol_id(state)) + floats(5) + integer(len(sequence))
        for frame in sequence:
            w, h = sprites["ui"][1:] if state == "ui" else bounds
            y = 0 if state == "ui" else -h / 2
            if fit_layers:
                # 排气口的气流越过机身边缘。扩大裁剪框，保留原建筑锚点。
                w = max(sprites[s][1] for s in frame)
                h = max(sprites[s][2] for s in frame)
            anim += floats(0, y, w, h) + integer(len(frame))
            for symbol in frame:
                code = symbol_id(symbol)
                anim += integer(code, 0, code, 0) + floats(1, 1, 1, 1)
                # 仪表动画与机身使用同一个原点，挂点不再叠加半个机身的高度。
                anim += floats(1, 0, 0, 1, 0, 0 if symbol.endswith("_target") else y, 0)
    (folder / (name + "_anim.bytes")).write_bytes(anim + integer(max(map(len, frames))) + table)


def stained_glass(sprites, states, bounds):
    # 预设花纹只存灰度，游戏按所选颜色着色。自绘模式的九块玻璃独立着色。
    patterns = [
        "M0 16H64M0 48H64M16 0V16M48 16V48M16 48V64",
        "M0 32 32 0 64 32 32 64Z M17 32 32 17 47 32 32 47Z",
        "M0 8 32 24 64 8M0 40 32 56 64 40M32 24V56",
        "M16 0h32l16 32-16 32H16L0 32ZM0 32H64",
        "M32 0Q0 0 0 32T32 64T64 32T32 0ZM32 0V64M0 32H64",
        "M0 0 64 64M32 0 64 32M0 32 32 64M0 64 64 0M0 32 32 0M32 64 64 32",
        "M0 16H64M0 32H64M0 48H64M16 0V64M32 0V64M48 0V64",
        "M32 3 40 24 61 32 40 40 32 61 24 40 3 32 24 24Z",
        "M0 0H64V64H0ZM8 8H56V56H8ZM16 16H48V48H16Z",
        "M0 48Q32 8 64 48M0 32Q32-8 64 32M0 64Q32 24 64 64",
        "M0 32Q0 2 32 32Q62 0 64 32Q62 64 32 32Q0 64 0 32Z",
        "M0 0 32 32 0 64M64 0 32 32 64 64M32 0V64",
        "M0 16H48V48H16V32H32M0 0H64V64H0Z",
        "M32 0Q0 32 32 64Q64 32 32 0ZM0 32Q32 0 64 32Q32 64 0 32Z",
        "M0 20H64M0 44H64M20 0V64M44 0V64",
        "M0 0Q64 0 64 64Q0 64 0 0ZM0 64Q0 0 64 0Q64 64 0 64Z",
        "M0 0V64M16 0V64M32 0V64M48 0V64M64 0V64",
        "M0 20q16-20 32 0t32 0M0 44q16-20 32 0t32 0",
        "M0 10 32 0 64 10V54L32 64 0 54ZM0 10 32 32 64 10M32 32V64",
        "M0 0H32V32H0ZM32 32H64V64H32Z",
    ]
    for index, path in enumerate(patterns, 1):
        symbol = "style" + str(index)
        art = '<rect width="64" height="64" fill="#909096"/>'
        art += f'<path d="{path}" fill="none" stroke="#4d4d52" stroke-width="5"/>'
        art += f'<path d="{path}" transform="translate(0 2)" fill="none" stroke="#dbdbde" stroke-width="2"/>'
        sprites[symbol] = (art, *bounds)
        states[symbol] = [[symbol]]
    cells = []
    for i in range(9):
        x, y = i % 3 * 64 / 3, i // 3 * 64 / 3
        symbol = "cell" + str(i)
        sprites[symbol] = (f'<rect x="{x}" y="{y}" width="21.45" height="21.45" fill="#aaaab0"/>', *bounds)
        cells.append(symbol)
    states["mosaic"] = [cells]


def assemble(icon, model):
    width, height = [int(model.get("data-" + axis, "1")) for axis in ("width", "height")]
    bounds = (200 * width, 200 * height)
    iw, ih = map(float, icon.get("viewBox").split()[2:])
    scale = 184 / max(iw, ih)
    # 界面按原图比例裁掉槽位留白，场景各层共享同一锚点和占地。
    ui = f'<svg width="{64*width}" height="{64*height}" viewBox="0 0 {iw} {ih}" preserveAspectRatio="xMidYMid meet">{drawing(icon)}</svg>'
    sprites = {"ui": (ui, iw * scale, ih * scale)}
    states = {"ui": [["ui"]]}
    light = model.find("./{*}g[@data-light]")
    body = "".join(ET.tostring(node, encoding="unicode") for node in model if node is not light)
    body = f'<g class="shell">{body}</g>'
    sprites["place"] = (body, *bounds)
    sprites["off"] = (f'<g opacity=".93">{body}</g>', *bounds)
    states.update(place=[["place"]], off=[["off"]], idle=[["off"]])
    if model.get("id") == "Wall":
        states.update(on=[["place"]], working=[["place"]])
        stained_glass(sprites, states, bounds)
        return sprites, states, bounds

    overlay = []
    if light is not None:
        sprites["glow"] = (f'<g class="shell">{drawing(light)}</g>', *bounds)
        overlay = ["glow"]
    sprites["on"] = (body, *bounds)
    states["on"] = [overlay + ["on"]]
    states["working"] = [overlay + ["on"]]
    return sprites, states, bounds


def resource_art(kind, spec):
    from base64 import b64encode
    from struct import unpack

    directory = Path(__file__).with_name("resources")
    bounds = (spec["w"] * 200, spec["h"] * 200)
    width, height = (n * .32 for n in bounds)
    sw, sh = spec["width"], spec["height"]
    scale = min(width / sw, height / sh)
    x = (width - sw * scale) / 2
    y = height - sh * scale

    def picture(name, menu=False):
        data = (directory / (name + ".png")).read_bytes()
        iw, ih = unpack(">II", data[16:24])
        encoded = b64encode(data).decode("ascii")
        align = "xMidYMid" if menu else "xMidYMax"
        svg = (f'<image width="{width}" height="{height}" preserveAspectRatio="{align} meet" '
               f'xlink:href="data:image/png;base64,{encoded}"/>')
        return svg, iw, ih

    ui, iw, ih = picture(kind + "Icon", True)
    body = picture(kind)[0]
    ui_scale = 184 / max(iw, ih)
    transform = f'translate({x} {y}) scale({scale})'
    outline = (f'<path transform="{transform}" d="{spec["outline"]}" fill="#5ab8f5" fill-opacity=".32" '
               f'stroke="#d6f5ff" stroke-width="5" stroke-linejoin="round" stroke-dasharray="14 10"/>')
    sprites = {
        "ui": (ui, iw * ui_scale, ih * ui_scale),
        "place": (f'<g opacity=".35">{body}</g>' + outline, *bounds),
        "body": (body, *bounds),
    }
    idle = "body"
    if kind == "Stock":
        empty = picture("StockEmpty")[0]
        shapes = ("M3 43 11 18 47 5 62 7 69 32 35 47 10 46Z",
                  "M3 39 15 16 41 3 54 7 67 34 58 46 14 47Z")
        for i in range(4):
            sx, sy = 86 + 80 * (i % 2), 246 + 161 * (i // 2) + 10 * (i % 2)
            empty += (f'<path transform="{transform} translate({sx} {sy}) scale({1.035 if i % 2 else 1.22})" '
                      f'd="{shapes[i // 2]}" fill="#a0d6ff" fill-opacity=".1" stroke="#daf3ff" '
                      'stroke-width="4" stroke-linejoin="round" stroke-dasharray="8 7"/>')
        sprites["empty"] = (empty, *bounds)
        idle = "empty"
    # 底座指示灯单独分层，空柜和蓝图不显示已装满的货架。
    def lamp(color, opacity):
        return (f'<rect x="{width/2 - 5}" y="{height - 9}" width="10" height="3.4" rx=".7" '
                f'stroke="#261c27" stroke-width=".7" fill="{color}" fill-opacity="{opacity}"/>', *bounds)

    sprites["off"] = lamp("#6b6575", 1)
    sprites["on"] = lamp("#ffd56e", 1)
    states = {"ui": [["ui"]], "place": [["place"]], "off": [["off", idle]],
              "idle": [["on", idle]], "on": [["on", idle]], "working": []}
    for index, strength in enumerate((.6, .84, 1, .78)):
        label = "pulse" + str(index)
        sprites[label] = lamp("#82ffac", strength)
        states["working"].append([label, "body"])
    if kind == "Fish":
        # 鱼食器的原生投料组件会查找并替换这些符号。
        for symbol in ("ball", "feedball", "algae"):
            sprites[symbol] = ('<circle cx="32" cy="55" r="3" fill="#eda744"/>', *bounds)
    return sprites, states, bounds


def hydro_battery(model):
    bounds = (800, 800)
    shell = '<use xlink:href="#station"/>'
    spark = '<use xlink:href="#spark"/>'
    icon = "".join(ET.tostring(child, encoding="unicode") for child in model if not child.tag.endswith("defs"))
    sprites = {"ui": (icon, 184, 184), "place": (f'<g opacity=".5">{icon}</g>', *bounds),
               "body": (shell, *bounds), "off": (f'<g opacity=".88">{shell}</g>', *bounds)}
    anchors = ["meter_target", "water_target", "logicmeter_target"]
    for name in anchors:
        sprites[name] = ("", *bounds)
    states = {"ui": [["ui"]], "place": [["place"]], "off": [["off"] + anchors],
              "idle": [["body"] + anchors], "on": [["body"] + anchors], "working": []}
    for i, intensity in enumerate((.25, .5, 1, .65)):
        lamp = "pulse" + str(i)
        sprites[lamp] = (f'<path d="M115 227 121 221 126 225 132 217 140 225" fill="none" '
                         f'stroke="#d9ffff" stroke-width="3" opacity="{intensity}"/>', *bounds)
        states["working"].append([lamp, "body"] + anchors)
    sprites["red"] = ('<circle cx="128" cy="122" r="13" fill="#f1635e"/>', *bounds)
    sprites["green"] = (spark, *bounds)
    states["logicmeter"] = [["red"], ["green"]]
    # 原版电池驱动 meter 和 logicmeter，右罐独立读取实际库存。
    for meter, x, color in (("meter", 36, "amber"), ("water", 168, "aqua")):
        states[meter] = []
        for level in range(11):
            symbol = meter + str(level)
            bars = "".join(f'<use xlink:href="#cell" x="{x}" y="{165 - 11 * i}"/>' for i in range(level))
            sprites[symbol] = (f'<g fill="url(#{color})">{bars}</g>', *bounds)
            states[meter].append([symbol])
    return sprites, states, bounds


def wild_planter(model):
    bounds = (200, 200)
    box = '<use xlink:href="#box"/>'
    shoot = '<use xlink:href="#shoot"/>'
    sprites = {"ui": (box + shoot, 184, 184), "place": (f'<g opacity=".6">{box + shoot}</g>', *bounds),
               "box": (box, *bounds), "shoot": (shoot, *bounds)}
    states = {"ui": [["ui"]], "place": [["place"]], "off": [["box"]], "idle": [["shoot", "box"]],
              "on": [["shoot", "box"]], "working": []}
    for frame, angle in enumerate((-6, -3, 2, 6, 3, -2)):
        name = "leaf" + str(frame)
        sprites[name] = (f'<g transform="rotate({angle} 31 30)">{shoot}</g>', *bounds)
        states["working"].append([name, "box"])
    return sprites, states, bounds


def algae_greenhouse(model):
    bounds = (600, 800)
    tank = '<use xlink:href="#tank"/>'
    lamp = '<use xlink:href="#lamp"/>'
    icon = "".join(ET.tostring(child, encoding="unicode") for child in model if not child.tag.endswith("defs"))
    sprites = {"ui": (icon, 138, 184), "place": (f'<g opacity=".6">{tank}</g>', *bounds),
               "tank": (tank, *bounds), "lamp": (lamp, *bounds)}
    states = {"ui": [["ui"]], "place": [["place"]], "off": [["tank"]], "idle": [["tank"]],
              "on": [["lamp", "tank"]], "working": []}
    for frame in range(12):
        name = f"bubbles{frame}"
        bubbles = ['<path d="M78 219H87L93 213L99 225L105 219H114" fill="none" '
                   'stroke="#9dffab" stroke-width="4" stroke-linecap="round" stroke-linejoin="round"/>']
        for x, delay in ((51, 0), (61, 7), (84, 3), (120, 9), (138, 5), (144, 1)):
            step = (frame + delay) % 12
            alpha = min(1, step / 2, (12 - step) / 3)
            dx = (0, 2, 3, 1, -2, -3)[step % 6]
            bubbles.append(f'<use xlink:href="#bubble" opacity="{alpha}" '
                           f'transform="translate({x + dx} {161 - step * 8}) scale({.6 + step * .06})"/>')
        sprites[name] = ("".join(bubbles), *bounds)
        states["working"].append([name, "lamp", "tank"])
    return sprites, states, bounds


def vent_frame(sprites, frame, color, bounds):
    # 四股气流错开喷出。沿弧线移动短线段，越靠近末端越淡。
    trails = []
    for angle, delay in ((-20, 0), (152, 3), (38, 6), (206, 9)):
        step = (frame + delay) % 12
        alpha = min(1, step / 3, (12 - step) / 5)
        trails.append(
            f'<g transform="rotate({angle})" opacity="{alpha}" stroke-dashoffset="{10 - step * 5}">'
            '<path d="M13 0Q26 -1 35 -6T57 -5" stroke="#efffff" stroke-width="3.2" stroke-dasharray="15 64"/>'
            '<path d="M17 5Q29 6 37 1T52 0" stroke="#a3efff" stroke-width="2" stroke-dasharray="9 64"/></g>')
    # 这层覆盖两格，图集槽位仍是一格，中心对准排气口。
    wind = "wind" + str(frame)
    sprites[wind] = ('<g transform="translate(32 32) scale(.5)" fill="none" stroke-linecap="round">'
                     + "".join(trails) + "</g>", 400, 400)
    arrows = []
    for step in (frame, (frame + 6) % 12):
        alpha = min(1, step / 3, (12 - step) / 3)
        arrows.append(f'<use xlink:href="#arrow" color="{color}" x="32" y="{44 - 2 * step}" opacity="{alpha}"/>')
    name = "working" + str(frame)
    sprites[name] = ("".join(arrows), *bounds)
    return [wind, name, "body"]


CONVERTERS = {
    "CarbonPurifier": "#798498", "ChlorinePurifier": "#a5df59", "OxygenPurifier": "#48c2eb",
    "NaturalGasPurifier": "#f29e4d", "HydrogenPurifier": "#ef88bb",
}


def appliance_art(kind, width, height):
    bounds = (200 * width, 200 * height)
    shell = f'<use xlink:href="#{kind}"/>'

    if kind in CONVERTERS:
        shell = f'<use xlink:href="#gasConverter" color="{CONVERTERS[kind]}"/>' + shell

    def draw(frame, color, speed=1):
        angle = (frame * 15) % 90
        offset = frame % 3 - 1
        if kind == "PressureVent":
            return "".join(f'<use xlink:href="#arrow" color="{color}" x="32" y="{y}"/>'
                           for y in (29, 39))
        if kind == "GasIntake":
            return (f'<use xlink:href="#rotor" transform="translate(32 32) scale(.5) rotate({angle})"/>'
                    f'<use xlink:href="#arrow" color="{color}" transform="translate(32 {32 + offset * 2}) rotate(180)"/>')
        if kind in CONVERTERS:
            if color == "#66606b":
                return ""
            # 普通档亮一段，强劲档亮三段，气流向机顶格栅收拢。
            bars = "".join(f"M{20 + i * 9} 81h6" for i in range(2 * speed - 1))
            flow = "".join(f"M{32 + i * 8} {1 + (frame + abs(i)) % 6}l{-2 * i} 6"
                           for i in range(-speed, speed + 1))
            return (f'<g stroke="{color}" stroke-linecap="round" fill="none">'
                    f'<path d="{bars}" stroke-width="3.2"/><path d="{flow}" stroke-width="2.6"/></g>')
        if kind in ("AirPurifier", "WaterPurifier") and color == "#66606b":
            return ""
        if kind == "WaterPurifier":
            level = frame // 2
            return (f'<use xlink:href="#waterFlow" y="{6 - 2 * frame}"/>'
                    f'<path d="M64 49Q74 63 64 64Q54 63 64 49Z" fill="{color}"/>'
                    f'<path d="M60 {87 - level * 8}h8" stroke="#99ffcf" stroke-width="4" stroke-linecap="round"/>')
        if kind == "AirPurifier":
            bars = "".join(f"M{26 + 6 * i} 53V{49 - 3 * i}" for i in range(speed))
            strokes = []
            for i in range(-speed, speed + 1):
                y = 14 - (frame * speed + abs(i)) % 6
                strokes.append(f"M{32 + i * 6} {y}l{i} {-4 - speed}")
            return (f'<g stroke="{color}" fill="none" stroke-linecap="round">'
                    f'<circle cx="32" cy="49" r="10.6" stroke-width="1.6"/>'
                    f'<path d="{bars}" stroke-width="3.5"/>'
                    f'<path d="{"".join(strokes)}" stroke-width="2.8"/></g>')
        if kind == "OutdoorUnit":
            return (f'<use xlink:href="#rotor" transform="translate(54 64) rotate({angle})"/>'
                    f'<rect x="105" y="81" width="4" height="12" rx="2" fill="{color}"/>')
        if kind == "FloorUnit":
            display, flow, offset = 'x="-68" y="56"', "floorFlow", -offset
        else:
            display, flow = "", "flow"
        air = "" if color == "#66606b" else (
            f'<use xlink:href="#{flow}" color="{color}" y="{offset * 2}" opacity="{.95 - .22 * (offset + 1)}"/>')
        return f'<use xlink:href="#display" {display} color="{color}"/>{air}'

    color = "#a1ffbd" if kind == "GasIntake" else "#88eafd"
    icon = shell + draw(0, color)
    scale = 184 / max(width, height)
    sprites = {"ui": (icon, width * scale, height * scale), "place": (icon, *bounds),
               "off": (shell + draw(0, "#66606b"), *bounds), "body": (shell, *bounds)}
    states = {"ui": [["ui"]], "place": [["place"]], "off": [["off"]], "idle": [["off"]]}
    sequences = {"working": color}
    if kind in ("IndoorUnit", "FloorUnit", "OutdoorUnit"):
        sequences["heating"] = "#ff9457"
    if kind == "AirPurifier":
        sequences = {"working": "#81ffc0", "medium": "#73eaff", "high": "#b4c4ff"}
    if kind in CONVERTERS:
        sequences = {"working": "#86ffb0", "high": "#ffdb66"}
    for speed, (action, tint) in enumerate(sequences.items(), 1):
        if kind == "PressureVent":
            states[action] = [vent_frame(sprites, i, tint, bounds) for i in range(12)]
            continue
        frames = []
        for i in range(6):
            name = action + str(i)
            sprites[name] = (draw(i, tint, speed), *bounds)
            frames.append([name, "body"])
        states[action] = frames
    # 原版排气口和泵的状态机使用这组过渡和循环名称。
    states.update(on=states["working"][:1], working_pre=states["working"][:1],
                  working_loop=states["working"], working_pst=states["working"][-1:], closed=states["off"])
    return sprites, states, bounds


def compile_art(output):
    namespace = "http://www.w3.org/2000/svg"
    ET.register_namespace("", namespace)
    ET.register_namespace("xlink", "http://www.w3.org/1999/xlink")
    sheet, models = (ET.parse(Path(__file__).with_name(filename)).getroot()
                     for filename in ("buildings.svg", "models.svg"))
    defs = ''.join(ET.tostring(root.find("{*}defs"), encoding="unicode") for root in (sheet, models))
    resources = json.loads((Path(__file__).with_name("resources") / "sprites.json").read_text())
    standalone = {"HydroBattery": hydro_battery, "AlgaeGreenhouse": algae_greenhouse,
                  "WildPlanter": wild_planter}
    appliances = {"PressureVent": (1, 1), "GasIntake": (1, 1), "IndoorUnit": (2, 1),
                  "FloorUnit": (1, 3), "OutdoorUnit": (2, 2), "AirPurifier": (1, 2), "WaterPurifier": (2, 2)}
    appliances.update({kind: (1, 2) for kind in CONVERTERS})
    appliance_defs = ET.parse(Path(__file__).with_name("Ventilation.svg")).getroot().find("{*}defs")
    icons = {icon.get("id"): icon for icon in sheet.findall("{*}svg")}
    for kind in sorted(icons.keys() | resources.keys() | appliances.keys() | standalone.keys()):
        name = "onikit_" + kind.lower()
        symbols = defs
        if kind in appliances:
            sprites, states, bounds = appliance_art(kind, *appliances[kind])
            symbols = ET.tostring(appliance_defs, encoding="unicode")
        elif kind in standalone:
            model = ET.parse(Path(__file__).with_name(kind + ".svg")).getroot()
            sprites, states, bounds = standalone[kind](model)
            symbols = ET.tostring(model.find("{*}defs"), encoding="unicode")
        elif kind in resources:
            sprites, states, bounds = resource_art(kind, resources[kind])
        else:
            model = models.find(f"./{{*}}g[@id='{kind}']")
            if model is None:
                raise ValueError("Missing model: " + kind)
            sprites, states, bounds = assemble(icons[kind], model)
        columns = 6 if len(sprites) > 12 else 3
        rows = (len(sprites) + columns - 1) // columns
        # 大型建筑的仪表和气泡分帧存储，单帧最高 320 px，整张图集保持在 2048 px 内。
        density = 2 if kind in standalone else 4
        w, h = (n * density // 5 + 4 for n in bounds)
        parts = [f'<svg xmlns="{namespace}" xmlns:xlink="http://www.w3.org/1999/xlink" width="{columns*w}" height="{rows*h}">', symbols]
        for i, (art, _, _) in enumerate(sprites.values()):
            x, y = (i % columns) * w + 2, (i // columns) * h + 2
            parts.append(f'<svg x="{x}" y="{y}" width="{w-4}" height="{h-4}" viewBox="0 0 {bounds[0]*.32} {bounds[1]*.32}">{art}</svg>')
        parts.append("</svg>")
        folder = output / name
        folder.mkdir(parents=True, exist_ok=True)
        subprocess.run(["rsvg-convert", "-o", str(folder / (name + ".png"))],
                       input="".join(parts).encode(), check=True)
        write_kanim(folder, name, sprites, states, columns, rows, (w, h), bounds,
                    fit_layers=kind == "PressureVent")


if __name__ == "__main__":
    compile_art(Path(sys.argv[1]))
