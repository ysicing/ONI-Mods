# ONI-Mods

ysicing 的《缺氧》（Oxygen Not Included）模组合集。每个模组独立维护，使用说明、构建脚本和许可证都在对应目录中。

| 模组 | 功能 | 游戏版本 | 许可证 |
| --- | --- | --- | --- |
| [OniStart · 开局管理](OniStart/) | 自定义星群和世界特质，保存开局队伍预设，调整打印舱候选人、补给包和刷新规则 | 眼冒金星 · U60-766861 | [Apache-2.0](OniStart/LICENSE) |

## 构建与安装

构建 OniStart 需要 Bash、Mono 和本机安装的游戏。可在仓库根目录执行以下命令。

```bash
./OniStart/build.sh test
```

退出游戏后，将生成的 `OniStart/build/OniStart` 整个文件夹复制到游戏用户数据目录下的 `mods/Local/`，在模组页启用并重启。在「选择一个目的地」页面按 **F6** 为本局选择星球特质，按 **F7** 调整开局人数、起始星特质、无限重抽和打印间隔。

其他安装路径、模组冲突和预设配置见 [OniStart 使用说明](OniStart/README.md)。
