# ONI-Mods

ysicing 的《缺氧》（Oxygen Not Included）模组合集。三个模组都适用于「眼冒金星」（Spaced Out!）U60-766861，可独立安装，也可以一起使用。

| 模组 | 版本 | 主要功能 | 许可证 |
| --- | --- | --- | --- |
| [OniStart · 开局管理](OniStart/README.md) | 0.9.0 | 自定义星群、手选 23 种星球特质，单页选人、编辑队员特质和保存预设，设置兴趣初始属性的固定值或随机范围，调整打印舱候选人、补给包和刷新规则，统一或分组设置房间上限（默认 240 格，可调 120～480 格） | [Apache-2.0](OniStart/LICENSE) |
| [OniKit · 基地工具箱](OniKit/README.md) | 0.9.0 | 框选收集与气液消除、快速施工与造土块、12 种工程胶囊、固定传送点和悬浮水球、35 种资源建筑（含[自然种植盒](OniKit/README.md#自然种植盒)、温室藻类种植箱和五种专用气体净化器）、[自定义门的自动化信号](OniKit/README.md#门的自动化信号)、[小动物不再拥挤](OniKit/README.md#小动物不再拥挤)、制冰机扩展配方、瓶罐自动弹出、11 种灯光与艺术建筑 | [Apache-2.0](OniKit/LICENSE) |
| [OniFlora · 殖民地植物](OniFlora/README.md) | 0.4.0 | 8 种陆生和 4 种水生植株，分阶段生长，支持野生和家养、制氧储氧、伴生蔓延、净水、淡化和杀菌。生态温室可分层种植，供复制人观赏 | [Apache-2.0](OniFlora/LICENSE) |

## 游戏内入口

- **OniStart** 在选星页点「选择星球特质」，在选人页直接加人、改特质或载入队伍预设。主菜单「模组 → OniStart → 选项」可开启高级编辑、保存开局模板和设置打印舱规则。进入殖民地后设置锁定。
- **OniKit** 进入殖民地后，在原版建造栏的「通风」选胶囊，在「实用」选元素收集和快速施工。可直接搜索工具名称，选中建筑即可调整参数。顶部工具箱和 **F8**（被占用时用 **Shift+F8**）仍可使用。在主菜单的 **模组 → OniKit → 选项** 中调整模块开关、研究要求和库存目标。
- **OniFlora** 在打印舱旁查看三株成熟植物，通过探索和打印舱补给获得其他种子。三格高的云息花从根部吸碳、在花冠放氧。研究「基础耕种」后，在 **耕牧 → [生态温室](OniFlora/README.md#生态温室)** 建造并选择上下层植物。在主菜单的 **模组 → OniFlora → 选项** 中调整生长、补给、昼夜判定和各项处理速度。

三个模组的界面都[自动跟随游戏语言](OniStart/README.md#界面语言)，支持简体中文、繁體中文、English、한국어 和 Русский，其他语言使用英文。

## 构建与安装

从源码构建需要 Bash、Mono（`mcs`）和本机游戏程序集。OniKit 和 OniFlora 还需要 Python 3.8+ 和 `rsvg-convert`（librsvg）。[OniKit](OniKit/README.md#构建) 和 [OniFlora](OniFlora/README.md#构建和安装) 的构建脚本会自动打包 PLib。脚本默认使用 macOS 的 Steam 安装路径。其他平台可将 `ONI_MANAGED` 设为包含 `Assembly-CSharp.dll` 的目录。

在仓库根目录执行所需模组的命令。

| 模组 | 构建并测试 | 要复制的文件夹 |
| --- | --- | --- |
| OniStart | `./OniStart/build.sh test` | `OniStart/build/OniStart/` |
| OniKit | `./OniKit/build.sh test` | `OniKit/build/OniKit/` |
| OniFlora | `./OniFlora/build.sh test` | `OniFlora/build/OniFlora/` |

退出游戏，将生成的整个模组文件夹复制到游戏用户数据目录的 `mods/Local/` 下，在「模组」页启用并重启游戏。

其他安装路径、模组冲突和预设配置见 [OniStart 使用说明](OniStart/README.md)。建筑图鉴、自动补货和升级注意事项见 [OniKit 使用说明](OniKit/README.md)。
