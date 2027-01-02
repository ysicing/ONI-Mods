# ONI-Mods

ysicing 的《缺氧》（Oxygen Not Included）模组合集。两个模组都适用于「眼冒金星」（Spaced Out!）U60-766861，可独立安装，也可以一起使用。

| 模组 | 版本 | 主要功能 | 许可证 |
| --- | --- | --- | --- |
| [OniStart · 开局管理](OniStart/README.md) | 0.8.0 | 自定义星群、手选 23 种星球特质，单页选人、编辑队员特质和保存预设，设置兴趣初始属性的固定值或随机范围，调整打印舱候选人、补给包和刷新规则 | [Apache-2.0](OniStart/LICENSE) |
| [OniKit · 基地工具箱](OniKit/README.md) | 0.6.0 | 框选收集与气液消除、快速施工、12 种工程胶囊、固定传送点和悬浮水球、28 种资源建筑（含双罐蓄能站、双向通风、空气净化器、净水器和分体空调）、11 种灯光与艺术建筑 | [Apache-2.0](OniKit/LICENSE) |

## 游戏内入口

- **OniStart** 在选星页点「选择星球特质」，在选人页直接加人、改特质或载入队伍预设。主菜单「模组 → OniStart → 选项」可开启高级编辑、保存开局模板和设置打印舱规则。进入殖民地后设置锁定。
- **OniKit** 进入殖民地后，在原版建造栏的「通风」选胶囊，在「实用」选元素收集和快速施工。可直接搜索工具名称，选中建筑即可调整参数。顶部工具箱和 **F8**（被占用时用 **Shift+F8**）仍可使用。在主菜单的 **模组 → OniKit → 选项** 中调整模块开关、研究要求和库存目标。

两个模组的界面都[自动跟随游戏语言](OniStart/README.md#界面语言)，支持简体中文、繁體中文、English、한국어 和 Русский，其他语言使用英文。

## 构建与安装

从源码构建需要 Bash、Mono（`mcs`）和本机游戏程序集。OniKit 还需要 Python 3.8+ 和 `rsvg-convert`（librsvg）。[OniKit 构建脚本](OniKit/README.md#构建)会下载并打包 PLib。脚本默认使用 macOS 的 Steam 安装路径。其他平台可将 `ONI_MANAGED` 设为包含 `Assembly-CSharp.dll` 的目录。

在仓库根目录执行所需模组的命令。

| 模组 | 构建并测试 | 要复制的文件夹 |
| --- | --- | --- |
| OniStart | `./OniStart/build.sh test` | `OniStart/build/OniStart/` |
| OniKit | `./OniKit/build.sh test` | `OniKit/build/OniKit/` |

退出游戏，将生成的整个模组文件夹复制到游戏用户数据目录的 `mods/Local/` 下，在「模组」页启用并重启游戏。

其他安装路径、模组冲突和预设配置见 [OniStart 使用说明](OniStart/README.md)。建筑图鉴、自动补货和升级注意事项见 [OniKit 使用说明](OniKit/README.md)。
