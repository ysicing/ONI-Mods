"""绘制气囊、花卉、苔藓和水草的原生动画帧。图层尺寸以一格 96 个绘图单位计。"""

import math
import subprocess

# 叶片、阴影、花心
COLORS = {
    "OxygenPod": ("#7be7dc", "#177497", "#c9fcff"),
    "RescueBloom": ("#ff8363", "#bd3458", "#fff2b1"),
    "CarbonLily": ("#a5e45d", "#328878", "#f7a1e1"),
    "SunTwin": ("#ffc652", "#dd5950", "#fffbd0"),
    "MoonTwin": ("#9985fa", "#474382", "#c7fffc"),
    "RoamingMoss": ("#7fdfb8", "#21757b", "#c5ff7d"),
    "WaterLily": ("#53dbc4", "#26708d", "#ffe7a0"),
    "OxygenGrass": ("#7bea87", "#118690", "#bdffff"),
    "SaltAlgae": ("#e3a6fb", "#725099", "#d4f6ff"),
    "GermMoss": ("#59e7df", "#285e9c", "#e5ffa2"),
    "CloudBloom": ("#86e7df", "#4658a1", "#fff4a9"),
}
INK = "#2b223c"
LINK_FRAMES = 48
GLOW = """<defs>
  <radialGradient id="sun">
    <stop stop-color="#fffde4"/><stop offset=".25" stop-color="#ffe294" stop-opacity=".72"/>
    <stop offset="1" stop-color="#ffcb58" stop-opacity="0"/>
  </radialGradient>
  <radialGradient id="moon">
    <stop stop-color="#f1ffff"/><stop offset=".25" stop-color="#9affed" stop-opacity=".72"/>
    <stop offset="1" stop-color="#53ebff" stop-opacity="0"/>
  </radialGradient>
</defs>"""


def path(d, fill, width=3, stroke=INK):
    return f'<path d="{d}" fill="{fill}" stroke="{stroke}" stroke-width="{width}"/>'


def oval(x, y, rx, ry, fill, width=3, stroke=INK):
    return f'<ellipse cx="{x}" cy="{y}" rx="{rx}" ry="{ry}" fill="{fill}" stroke="{stroke}" stroke-width="{width}"/>'


def group(art, transform):
    return f'<g transform="{transform}">{art}</g>'


def leaf(x, y, angle, scale, color="#57bf93", long=1):
    blade = path("M0 0Q-22-15-9-31L-6-27Q-6-38 1-42Q19-20 0 0Z", color)
    blade += path("M0-3L-1-24M-1-11L-7-18", "none", 2, "#285965")
    blade += path("M5-25L6-20", "none", 3, "#dbffce")
    return group(blade, f"translate({x} {y}) rotate({angle}) scale({scale} {scale * long})")


def glint(x, y, r):
    return group(
        path("M0-6L2-2L6 0L2 2L0 6L-2 2L-6 0L-2-2Z", "#fffcd5", 0), f"translate({x} {y}) scale({r})"
    )


def twin_glow(direction, t):
    # 朝株画完整条弧。两株的动画可能在不同帧启动，分开画会在格界截断光点。
    sign = (1, -1)[direction]
    t += direction * 0.21
    pulse = 0.5 - 0.5 * math.cos(math.tau * t)

    def point(u, drift=0):
        bend = 4 * u * (1 - u)
        distance = sign * (17 + 62 * u)
        offset = (9 + 3 * pulse + drift) * bend
        return distance, 3 - offset

    # 用稀薄的光雾勾出路径，光点接近花瓣时淡出，不留固定端点。
    mist = []
    for i in range(1, 16):
        u = i / 16
        x, y = point(u)
        color = "sun" if u < 0.5 else "moon"
        mist.append(oval(x, y, 8, 8, f"url(#{color})", 0))
    art = f'<g opacity="{0.025 + 0.23 * pulse**2}">{"".join(mist)}</g>'
    for phase, reverse, size in ((0, False, 2.15), (0.37, True, 1.85), (0.68, False, 1.05)):
        progress = (t + phase) % 1
        brightness = math.sin(math.pi * progress) ** 1.4
        color = "moon" if reverse else "sun"
        drift = -3.2 if reverse else 2.6
        for lag, scale in ((0.095, 0.32), (0.046, 0.5), (0, 1)):
            u = progress - lag
            if u < 0:
                continue
            x, y = point(1 - u if reverse else u, drift)
            r = size * scale
            art += f'<g opacity="{brightness * scale}">'
            art += oval(x, y, 5 * r, 5 * r, f"url(#{color})", 0)
            art += oval(x, y, r, r, "#efffff" if reverse else "#ffffdf", 0)
            if lag == 0:
                art += glint(x, y, 0.43 * r * brightness**3)
            art += "</g>"
    return group(art, "translate(96 48)"), 400, 200


def twin_states(sprites, states, sun):
    # link1 向右，link2 向左，link3 叠加两侧光效。
    if sun:
        for d in range(2):
            for frame in range(LINK_FRAMES):
                sprites[f"glow{d}_{frame}"] = twin_glow(d, frame / LINK_FRAMES)
    for mask in range(4):
        directions = [d for d in range(2) if mask & (1 << d)]
        states[f"link{mask}"] = (
            [["icon"] + [f"glow{d}_{frame}" for d in directions] for frame in range(LINK_FRAMES)]
            if sun and mask
            else [["icon"]]
        )


def bubbles(t, top=0):
    art = ""
    for i, x in enumerate([17, 73, 57]):
        f = (t + i / 3) % 1
        r = 1.8 + 3 * f
        art += (
            f'<g opacity="{math.sin(f * math.pi)}">'
            + oval(x + 3 * math.cos(f * math.tau), top + 29 - 23 * f, r, r, "#8be7ff", 1.5, "#ebffff")
            + "</g>"
        )
    return art


def flower(x, y, color, center, n=6, scale=1, opened=True):
    shape = ""
    for i in range(n):
        angle = (360 / n * i) if opened else -42 + 84 * i / (n - 1)
        shape += group(
            path("M0 1Q-18-12 0-26Q17-13 0 1Z", color) + path("M0-17L-2-12", "none", 2.5, "#fff9e3"),
            f"rotate({angle})",
        )
    shape += oval(0, 0, 10, 10, center) + oval(-3, -3, 3, 2, "#ffffff", 0)
    return group(shape, f"translate({x} {y}) scale({scale})")


# 每一簇的着生高度、叶尖倾角、大小和孢子囊。大叶之间留出露出茎蔓的空隙。
WALL_TUFTS = (
    ((86, 75, 0.61, False), (70, 12, 1.02, True), (43, 43, 0.48, False), (30, 45, 0.74, False)),
    ((79, 32, 0.59, False), (57, 63, 1.07, False), (42, 17, 0.84, False), (14, 64, 0.42, False)),
    ((86, 46, 0.97, False), (66, 8, 0.49, False), (43, 3, 0.86, True)),
    ((85, 14, 0.78, False), (63, 74, 0.49, False), (42, 58, 0.85, False), (20, 26, 0.44, False)),
)


def moss_tuft(x, y, angle, size, capsule=False, opened=1):
    light, dark, accent = COLORS["RoamingMoss"]
    # 大叶在展开时向外翻，苔垫和新叶留在贴墙的一侧。
    tuft = path("M-14 2Q-17-6-10-8Q-12-16-3-14Q7-20 9-11Q19-9 15 0Q7 8-14 2Z", dark, 2.8)
    tuft += path("M-11-3Q-11-12-5-10Q1-18 6-9Q14-10 13-4Q5-8 0-3Q-3-7-11-3", "#45b788", 0)
    tilt = angle * opened
    if size >= 0.8 and not capsule:
        tuft += leaf(-2, -5, tilt - 29, 0.66, "#349e86", 1.14)
    if capsule:
        stalk = "M6-6Q33-10 27-33"
        bud = path(stalk, "none", 5) + path(stalk, "none", 2, "#b3ed84")
        bud += oval(26, -33, 7, 8, accent, 2.5) + oval(24, -36, 2.4, 2.4, "#fffde0", 0)
        bud += path("M20-26L24-26L28-29L28-24Z", "#abed68", 1.7)
        tuft += group(bud, f"rotate({tilt * 2 - 7} 6 -6)")
    blade = path("M0 0Q-15-8-9-23L-5-20Q-5-30 5-35C4-24 21-12 0 0Z", light, 2.7)
    blade += path("M0-2Q7-10 4-22Q14-9 0-2", "#35ac88", 0)
    blade += path("M0-2Q-2-14 1-21M0-9L-5-15", "none", 2, "#236552")
    blade += path("M1-26L3-29", "none", 3.2, "#e0ffb5")
    if size > 0.64:
        tuft += group(blade, f"translate(3 -3) rotate({tilt})")
    else:
        tuft += leaf(5, -4, tilt + 9, 0.64, "#a1f1a0")
    if angle > 45 and size > 0.7:
        tuft += leaf(3, -3, tilt + 34, 0.58, "#44ba9a")
    if size <= 0.68 or capsule:
        tuft += path(
            "M-13 1Q-14-9-6-9Q-5-18 5-15Q10-14 10-8Q22-11 21-2Q20 5 9 5Q-5 9-13 1Z", "#369981", 2.4
        )
        tuft += path("M-11-2Q-10-8-5-7Q-3-15 3-13Q9-11 6-7Q-2-6-1 0Q-8-4-11-2", "#7de29b", 0)
        tuft += oval(0, -10, 2.1, 1.8, "#e6ff9e", 0) + oval(13, -4, 3.5, 2.7, "#aeeb73", 0)
    else:
        tuft += path("M-7 2Q-1-10 9-4Q5 4-7 2Z", "#45b383", 2)
    return group(tuft, f"translate({x} {y}) scale({size * opened})")


def moss_runner(bottom, top):
    # 刚冒头时只有圆润的芽尖，避免把整段苔垫的起伏压缩成锯齿。
    length = bottom - top
    if length < 35:
        shoot = path("M-7 100Q-7 0 6 0Q20 4 18 100", "#236c69", 2.4)
        shoot += path("M6 67Q4 10 10 18Q18 29 14 86", "#65ca9c", 0)
        return group(shoot, f"translate(0 {top}) scale(1 {length / 100})")
    # 两端在格界对齐，交界处不描横线。
    inner = "M-7 100Q-10 89-5 80T-8 56Q-11 44-6 39T-7 0"
    outer = "18 0Q17 8 22 16Q28 27 17 34Q10 41 20 46Q28 51 20 63Q24 76 15 81Q18 86 18 100"
    root = path(inner + "L" + outer + "Z", "#17565c", 0) + path(inner + "M" + outer, "none", 2.4)
    root += path("M5 6Q21 14 17 27Q15 19 6 23ZM7 65Q18 54 17 61Q16 68 7 65", "#318875", 0)
    root += oval(14, 29, 1.8, 2, "#b0e878", 0) + oval(16, 72, 2.6, 2, "#6cb874", 0)
    if top > 0:
        root += path("M-7 1Q0-16 10-5Q16-6 18 1", "#17565c", 2.4)
    if bottom < 96:
        root += path("M-7 99Q-2 113 9 106Q17 109 18 99", "#17565c", 2.4)
    return group(root, f"translate(0 {top}) scale(1 {length / 100})")


def moss_wall(style, links, growth=1):
    # 下接为 1，上接为 2。失去相邻苔垫时，把对应的一端收回成独立的新梢。
    tufts = WALL_TUFTS[style]
    bottom = 97 if links & 1 else tufts[0][0]
    top = -1 if links & 2 else tufts[-1][0]
    # 前七成时间让茎尖沿实际长度爬升。各簇在茎尖经过后展开，最上方一簇在末帧长成。
    climb = 0.7
    length = bottom - top
    tip = bottom - length * min(1, growth / climb)
    art = moss_runner(bottom, tip)
    if links & 2 and style in (0, 2):
        art += moss_tuft(17, 9, 71, 0.42)
    for i, (y, angle, size, capsule) in enumerate(reversed(tufts)):
        arrival = climb * (bottom - y) / length
        opened = min(1, (growth - arrival) / (1 - climb))
        if opened > 0:
            x = 12 if i % 2 else 17
            art += moss_tuft(x, y, angle, size, capsule, opened)
    return art


def moss_floor(corner=None):
    art = ""
    if corner is not None:
        art = moss_runner(83, -1 if corner else 40)
        if corner:
            art += moss_tuft(17, 15, 48, 0.53)
        art += moss_tuft(15, 43, 27, 0.72) + moss_tuft(18, 65, 57, 0.56)
        art += path("M4 79Q15 69 32 74Q53 71 64 92Q58 102 36 96Q21 99 4 89Z", "#18545c")
        art += moss_tuft(39, 86, 49, 0.75) + moss_tuft(25, 82, -3, 0.91, True)
        return art + moss_tuft(50, 92, 65, 0.58)
    art += path("M3 87Q6 72 19 75Q38 55 64 75Q82 72 91 88Q75 96 36 92Q13 95 3 87Z", "#18545c")
    art += moss_tuft(17, 84, -14, 0.72) + moss_tuft(59, 81, 44, 0.79)
    art += moss_tuft(31, 82, -5, 1.12, True) + moss_tuft(75, 87, 49, 0.52)
    art += moss_tuft(49, 89, 72, 0.55)
    return art


def moss_states(sprites, states):
    def add(symbol, art):
        if side == "right":
            art = group(art, "translate(96 0) scale(-1 1)")
        # 岩壁轮廓会偏离格线，给苔根留出伸入石缝的余量。只扩展绘图边界，保持原有比例。
        sprites[symbol] = (group(art, "translate(9.6 9.6) scale(.8)"), 250, 250)
        return [symbol]

    for side in ("left", "right"):
        for name, joined in (("foot_", False), ("corner_", True)):
            states[name + side] = [add(name + side, moss_floor(joined))]
        for style in range(len(WALL_TUFTS)):
            name = f"wall_{side}{style}_"
            for links in range(4):
                pose = name + str(links)
                states[pose] = [add(pose, moss_wall(style, links))]
            # 只给自下而上的新芽播放一次。末帧衔接静止姿态，读档时不重复萌发。
            frames = []
            for frame in range(1, 12):
                symbol = f"bud_{side}{style}_{frame}"
                frames.append(add(symbol, moss_wall(style, 1, frame / 12)))
            states["grow_" + name + "1"] = frames + [[name + "1"]]
        # 兼容旧存档暂停时保留的动画名称。
        states["wall_" + side] = [[f"wall_{side}0_0"]]


def cloud_bloom(stage, active=False, t=0):
    # 花冠和根系各占一格，中段弯茎承托两层叶片。幼株先抽叶，再从节间抽出花茎。
    base = oval(48, 282, 38, 4, "#332440", 0)
    for x, angle, size in ((47, -69, .84), (48, 57, .97), (51, 16, .7)):
        base += leaf(x, 282, angle, size, "#8bd692")
    if stage == 0:
        return base
    stem = "M48 277C22 223 73 195 50 153"
    if stage > 1:
        stem += "S32 107 49 78"
    art = path(stem, "none", 14) + path(stem, "none", 8, "#3c9e88")
    art += path("M43 262Q37 243 46 225M53 196Q57 185 54 172", "none", 2.4, "#daffb7")
    for x, y, angle, width, length in ((43, 260, 41, 1.06, 1.42), (41, 245, -29, 1.03, 1.5),
                                       (55, 202, 33, .95, 1.41), (52, 175, -43, 1.02, 1.48),
                                       (50, 162, 25, .93, 1.42)):
        art += leaf(x, y, angle, width, "#52b6a2" if angle < 0 else "#8fdaa2", length)
    if stage == 1:
        return art + base
    art += leaf(41, 131, -42, .87, "#59cbab", 1.3) + leaf(41, 124, 49, .96, "#83db9e", 1.48)
    art += leaf(43, 94, -56, .71) + leaf(46, 95, 56, .72)
    pulse = math.sin(t * math.tau)
    if stage == 2 or not active:
        bud = path("M0 0C-22-4-26-27-3-50Q24-33 18-13Q14-3 0 0Z", "#666ac2")
        bud += path("M-15-29Q7-18 0 0Q-21-3-15-29Z", "#92e5dd", 2.5)
        bud += path("M1-45Q9-39 11-32", "none", 3, "#f6eaff")
        art += group(bud, "translate(49 80) scale(.75)" if stage == 2 else "translate(49 80) rotate(28)")
    else:
        # 由深到浅叠放的云瓣，露出三枚金色花药。气泡从花心上升，根部的暗色小泡收拢。
        corolla = ""
        for angle, size, color in ((-53, .94, "#766dcb"), (52, .91, "#7062b9"), (-24, 1.08, "#a4baf8"),
                                   (24, 1, "#94dff9"), (0, 1.12, "#e5f9ff")):
            petal = path("M0 0Q-19-13-12-31C-18-42-2-51 4-42Q18-42 13-28Q20-15 0 0Z", color)
            petal += path("M-5-32Q-6-38-1-38", "none", 3, "#fffefa")
            corolla += group(petal, f"rotate({angle + pulse * angle * .03}) scale({size})")
        for x, y in ((-13, -24), (10, -27), (-2, -33)):
            corolla += path(f"M0 0L{x} {y}", "none", 3)
            corolla += oval(x, y, 5, 6, "#ffca64", 2.4)
        corolla += path("M-32-22Q-20-23-15-11Q-6-19 1-9Q10-20 17-12L31-22Q28 1 7 4L-3 8Q-27 5-32-22Z", "#74dedc")
        corolla += path("M-19-11L-14-6M7-3L13-7", "none", 3, "#eaffdf")
        art += group(corolla, f"translate(48 {81 + pulse * 1.4})") + bubbles(t)
        for side in (-1, 1):
            f = (t + side * .25) % 1
            art += oval(48 + side * (40 - 20 * f), 246 + 25 * f, 5 - 4 * f, 5 - 4 * f, "#907b97", 1.8)
    return art + base


def juvenile(kind, stage):
    if kind == "CloudBloom":
        return cloud_bloom(stage)
    light, dark, accent = COLORS.get(kind, ("#71d4f7", "#2483ab", "#ffeb87"))
    if kind in ("RoamingMoss", "GermMoss"):
        art = ""
        for i, x in enumerate((48, 29, 64, 15, 79)[:1 + 2 * stage]):
            y = 81 if i else 76 - 4 * stage
            art += oval(x, y, 12, 10, dark if i % 2 else light, 2.4)
            art += leaf(x, y - 3, 23 if i % 2 else -22, .34, accent if stage == 2 else light)
        return art
    if kind in ("OxygenGrass", "SaltAlgae"):
        return "".join(leaf(48 + i * 8, 91, i * 15, .65, light if i % 2 else dark,
                            .85 + stage * .53 - abs(i) * .12) for i in range(-stage, stage + 2))
    y = 186 if kind == "WaterLily" else 90
    art = oval(48, y, 17 + stage * 7, 3, "#32263d", 0)
    color = light if kind in ("CarbonLily", "WaterLily") else "#74dba2"
    art += leaf(48, y, -57, .53 + stage * .19, color) + leaf(49, y, 47, .62 + stage * .16, "#53b895")
    if stage == 0:
        return art
    if kind == "WaterLily":
        for x in (39, 55):
            art += path(f"M{x} 182Q{x - 6} 145 48 91", "none", 3, dark)
        y = 90
        art += oval(48, y, 17 + 9 * stage, 5, color)
    art += leaf(47, y, -20, .81, color) + leaf(49, y, 28, .72, "#a2e293")
    if stage == 2:
        art += path(f"M48 {y}Q57 60 46 49", "none", 7)
        art += path(f"M48 {y}Q57 60 46 49", "none", 3, "#69cea0")
        if kind == "OxygenPod":
            art += oval(46, 42, 13, 17, light) + oval(42, 36, 3, 5, accent, 0)
        else:
            petal = accent if kind in ("WaterLily", "CarbonLily") else light
            art += flower(46, 48, petal, dark, 4, .82, False)
            art += path("M46 53Q31 52 31 39L43 46L47 40L51 46L61 40Q60 52 46 53Z", color, 2)
    return art


def draw(kind, active=True, t=0, variant=-1):
    if kind == "CloudBloom":
        return cloud_bloom(3, active, t)
    light, dark, accent = COLORS[kind]
    pulse = math.sin(math.tau * t)
    green = "#60cf9d"
    if not active and kind in ("SaltAlgae", "GermMoss", "WaterLily"):
        light, dark = "#9aaeb8", "#526786"
    art = oval(48, 89, 35, 4, "#302341", 0)
    if kind in ("OxygenPod", "RescueBloom", "SunTwin", "MoonTwin"):
        art += leaf(45, 88, -57, 0.98) + leaf(50, 89, 58, 0.91)
        art += path("M47 86Q57 65 47 42", "none", 9) + path("M47 86Q57 65 47 42", "none", 4, green)
    if kind == "OxygenPod":
        amount = max(0, variant) / 8
        scale = 0.62 + 0.38 * amount
        body = path("M0 2Q-30 0-30-26Q-31-49-8-63L-10-73L10-73L8-63Q35-43 29-20Q24 2 0 2Z", dark)
        body += oval(0, -31, 24, 26, light, 2)
        body += oval(-3, -35, 17, 19, accent, 0)
        body += path("M-18-36Q-17-46-9-48M-18-28L-17-25", "none", 5, "#ffffff")
        body += path("M-12-69L12-69M-11-63L11-63", "none", 4)
        for i in range(4):
            body += oval(22, -18 - i * 8, 3, 3, "#ecff99" if amount * 4 > i else dark, 1.2)
        art += group(body, f"translate(48 78) scale({scale})")
    elif kind == "RescueBloom":
        if active:
            art += flower(48, 40, light, accent, 7, 1.28 + 0.035 * pulse)
            art += oval(48, 40, 17, 17, dark)
            art += path("M44 29H52V36H59V44H52V51H44V44H37V36H44Z", accent, 0)
            art += glint(12, 20, 0.9) + glint(84, 28, 1 + 0.3 * pulse)
        else:
            art += flower(48, 59, light, dark, 4, 1, False)
            art += path("M48 70Q27 69 25 49L45 56L51 47L55 57L71 48Q69 70 48 70Z", green)
    elif kind == "CarbonLily":
        for angle in (-72, -41, 43, 74):
            art += leaf(48, 86, angle if active else angle * 0.38, 1.03, light if angle > 0 else dark)
        art += flower(48, 60 if active else 64, accent, "#ffe992", 6 if active else 4, 0.83, active)
        if active:
            for i in (0, 1, 2):
                f = (t + i / 3) % 1
                art += oval(12 + 32 * i, 31 + 18 * f, 5 - 3 * f, 5 - 3 * f, "#807187", 1.8)
    elif kind in ("SunTwin", "MoonTwin"):
        if kind == "SunTwin":
            art += flower(48, 37, light, dark, 9, 1.23)
            art += oval(48, 37, 12, 12, accent)
            art += glint(48, 37, 1.1)
        else:
            art += flower(48, 37, light, dark, 5, 1.25)
            art += oval(48, 37, 17, 17, dark)
            art += path("M56 25Q35 27 46 40Q51 45 61 40Q48 60 36 42Q31 27 56 25Z", accent, 0)
            art += glint(56, 33, 0.74)
    elif kind == "RoamingMoss":
        floor = moss_floor()
        if variant in (0, 1):
            floor += leaf(64, 88, 69, 0.56, dark)
        return group(floor, "translate(96 0) scale(-1 1)") if variant == 1 else floor
    elif kind == "GermMoss":
        for i, (x, y, size) in enumerate(
            ((22, 76, 16), (43, 63, 20), (63, 69, 18), (77, 81, 12), (48, 80, 14))
        ):
            art += oval(x, y, size, size * 0.86, light if i % 2 else dark)
            art += leaf(x, y - 4, i * 28 - 50, 0.41, light)
            art += oval(x - 4, y - 5, 3.5, 2.5, accent if active else light, 0)
        if active:
            for i in range(5):
                art += glint(
                    16 + i * 16, 39 + 12 * math.cos(i * 2.4), 0.9 + 0.46 * math.sin(t * math.tau + i)
                )
    elif kind == "WaterLily":
        art = ""
        for x in (32, 46, 56, 69):
            art += path(f"M48 92Q{x} 112 {x} 147T{x - 6} 184", "none", 4, dark)
        art += leaf(50, 170, -45, 0.75, light) + leaf(48, 166, 45, 0.69, dark)
        art += oval(48, 89, 44, 7, dark) + oval(46, 85, 37, 6, light)
        for i in (-1, 1):
            art += leaf(48, 86, i * (62 + 6 * pulse if active else 21), 1.02, light)
        art += flower(
            48,
            64 if active else 71,
            accent if active else light,
            "#ff9562",
            7 if active else 4,
            1 + 0.05 * pulse,
            active,
        )
        if active:
            art += bubbles(t, 42)
    elif kind == "OxygenGrass":
        if variant == 1:
            light, dark = "#efce5a", "#bc833c"
        for i in range(5):
            angle = (i - 2) * 13 + (3 * pulse if active else 0)
            art += leaf(
                30 + i * 9,
                90,
                angle if active else angle * 0.52,
                0.88,
                light if i % 2 == 0 else dark,
                (2 - 0.3 * abs(i - 2)) if active else 1.1,
            )
        if active:
            art += bubbles(t)
    elif kind == "SaltAlgae":
        for i in range(3):
            branch = path(
                "M0 0Q-14-18-6-30L-18-39L-16-53L-5-43L-1-64L7-60L6-37L16-44L16-34L6-23L9 0Z",
                light if i != 1 else dark,
            )
            branch += path("M0-5L-1-25", "none", 3, "#ffd3fa")
            art += group(
                branch,
                f"translate({32 + i * 16} 89) rotate({(i - 1) * 26 + 4 * pulse}) scale(.85 {1.18 if i == 1 else 0.8})",
            )
        if active:
            for i in range(4):
                y = 32 + 48 * ((t + i * 0.25) % 1)
                art += group(
                    path("M0-6L6 0L0 7L-6 0Z", accent, 2), f"translate({12 if i % 2 else 85} {y})"
                )
    if kind not in ("WaterLily", "GermMoss", "RoamingMoss"):
        art += leaf(48, 91, -78, 0.52, green) + leaf(48, 91, 77, 0.56, green)
    return art


def compile_species(root, kind, name, encode, seed=False):
    folder = root / name
    folder.mkdir(parents=True, exist_ok=True)
    light, dark, accent = COLORS[kind]
    tiles = 1 if seed else {"WaterLily": 2, "CloudBloom": 3}.get(kind, 1)
    bounds = (80, 80) if seed else (200, 200 * tiles)
    if seed:
        icon = (
            leaf(42, 49, -48, 0.87, light) + oval(52, 57, 27, 28, dark) + oval(48, 54, 20, 23, light, 2)
        )
        icon += path("M32 47Q55 44 55 75", "none", 4, dark) + oval(43, 39, 6, 4, accent, 0)
    else:
        icon = draw(kind, variant=6 if kind == "OxygenPod" else -1)
    sprites = {"ui": (icon, 184, 184)}
    states = {"ui": [["ui"]]}

    def add(symbol, art):
        sprites[symbol] = (art, *bounds)
        states[symbol] = [[symbol]]

    if seed:
        add("object", icon)
    else:
        add("idle", draw(kind, False))
        for i, stage in enumerate(("seedling", "leafing", "budding")):
            add(stage, juvenile(kind, i))
        add("icon", icon)
        states["idle_full"] = states["place"] = [["icon"]]
        if kind in ("SunTwin", "MoonTwin"):
            twin_states(sprites, states, kind == "SunTwin")
        elif kind in ("OxygenPod", "RoamingMoss"):
            prefix, count = {
                "OxygenPod": ("pod", 9),
                "RoamingMoss": ("spread", 4),
            }[kind]
            for i in range(count):
                add(prefix + str(i), draw(kind, variant=i))
            if kind == "RoamingMoss":
                moss_states(sprites, states)
        else:
            if kind == "OxygenGrass":
                add("yellow", draw(kind, False, variant=1))
            states["active"] = []
            for i in range(10):
                symbol = "f" + str(i)
                sprites[symbol] = (draw(kind, t=i / 10), *bounds)
                states["active"].append([symbol])
    cols = 2 if seed else max(4, math.ceil(math.sqrt(len(sprites) * tiles)))
    rows = math.ceil(len(sprites) / cols)
    # 高株按格保留相同的纵向采样密度，避免在游戏里把花冠和细茎拉糊。
    slot = 196
    slot_height = 192 * tiles + 4
    sheet = [
        f'<svg xmlns="http://www.w3.org/2000/svg" width="{cols * slot}" height="{rows * slot_height}" stroke-linejoin="round" stroke-linecap="round">'
    ]
    if kind == "SunTwin" and not seed:
        sheet.append(GLOW)
    for i, (art, w, h) in enumerate(sprites.values()):
        width = 192 if w == 400 else 96
        height = 96 * tiles
        if h == 184 and tiles > 1:
            # 图标从纹理格中央取正方形，完整植株按高度居中。
            art = group(art, f"translate(48 {height / 2}) scale({1 / tiles}) translate(-48 {-height / 2})")
        sheet.append(
            f'<svg x="{i % cols * slot + 2}" y="{i // cols * slot_height + 2}" width="192" height="{192 * tiles}" viewBox="0 0 {width} {height}" preserveAspectRatio="none">{art}</svg>'
        )
    sheet.append("</svg>")
    subprocess.run(
        ["rsvg-convert", "-o", str(folder / (name + ".png"))], input="".join(sheet).encode(), check=True
    )
    encode(folder, name, sprites, states, cols, rows, (slot, slot_height), bounds)


def compile_all(root, encode):
    for kind in COLORS:
        name = "oniflora_" + kind.lower()
        compile_species(root, kind, name, encode)
        compile_species(root, kind, name + "_seed", encode, True)
