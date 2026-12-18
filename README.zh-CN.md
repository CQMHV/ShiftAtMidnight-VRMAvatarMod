# ShiftAtMidnight-VRMAvatarMod

[English](README.md) · [模型文件规范](docs/Models.md) · [游玩说明](docs/Play.txt) · [更新日志](CHANGELOG.md)

这是《Shift At Midnight》Windows x64 专用换装模组。按 **F8** 选择自己的 VRM 1.0 模型，也可以为缺少模型的队友设置本地回退外观。

**验证情况与已知限制。** 预览版已实机测试第三人称移动、手势、弹簧骨骼物理和多人宠物同步。游戏端沿用 URP/Lit，未实现完整 MToon 光照及描边、自定义表情、视线和节点约束。

## 游戏版本

不同游戏版本共用一个 Windows x64 游玩包。模组不会因版本号未知而拒绝加载，未验证的版本仍可能有功能异常。请查看[兼容性与实测记录](docs/Compatibility.md)，也可以[反馈成功或失败的测试结果](https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/issues/new?template=compatibility.yml)。

反馈时请注明游戏菜单中的版本、模组版本和实测项目。新版模组会在 `BepInEx/LogOutput.log` 中输出 `[Compatibility]` 版本信息。提交前请删除账号、玩家名、模型 ID 和个人路径，不要上传完整日志、模型或游戏文件。

## 安装和选模

菜单跟随游戏语言，支持全部九种语言。请将 `VRMAvatarMod.Localization.json` 与模组 DLL 放在同一目录。

1. 选择一种安装方式。使用模组管理器时，安装 Thunderstore 包并以模组模式启动一次游戏。手动安装时，先关闭游戏，确认已安装 BepInEx 6 IL2CPP 和 [ShiftAtMidnightLocalizationAPI 1.0.0](https://thunderstore.io/c/shift-at-midnight/p/Ice_Box_Studio_SAM/ShiftAtMidnightLocalizationAPI/)。从 GitHub 的 Windows 游玩包或 Thunderstore 压缩包中，只复制 `BepInEx` 和 `ShiftAtMidnight-VRMAvatarMod` 两个文件夹到 `ShiftAtMidnight.exe` 所在目录，遇到同名文件夹时选择合并。
2. 在游戏目录下打开 `ShiftAtMidnight-VRMAvatarMod/Models/`，放入自带贴图的 VRM 1.0 文件。同一份游戏的不同配置档共用这个目录。游玩包不含模型。
3. 进入游戏后按 **F8 → 我 → 玩家模型 → 选中模型 → 使用这个模型**。更换文件后点“重新扫描”。

按 **F8 → 我 → 宠物模型 → 选中模型 → 设为宠物模型** 给自己的宠物换装。选中队友或“全局回退”后，可分别设置玩家模型和宠物模型的回退。缺少队友的宠物模型时，依次使用该队友的宠物回退、全局宠物回退、游戏原版。明确选择“游戏原版”会跳过全局回退。

优先采用游戏分配的玩家编号。没有编号时，模组在本机用保存的宠物名匹配唯一的场景宠物。无法确认归属时，先用全局宠物回退，再用游戏原版。

打开 **F8 → 老鼠与蟑螂**，可分别选择两类模型。老鼠被拿起或扔出后也沿用同一模型。场景中可能同时出现很多只，建议使用轻量模型。

打开 **F8 → 怪物**，可分别设置森林怪、尖叫娃娃和变异体的模型。选装 CombatMod 后，宠物会在攻击时扑击，倒地和获救时使用玩家动作。单独设置变异体外观需要 CombatMod 1.2.0 或更高版本。

在“老鼠死亡后”和“蟑螂死亡后”中，默认沿用活着时的模型，也可指定其他 VRM 或选择游戏原版。老鼠会侧躺，蟑螂会留下正面或背面的压扁图案，可用拖把清理。房主会同步死亡外观设置，以及已确认的老鼠掉落物网络编号和尺寸。

联机默认跟随 Steam 大厅房主。队友可开启**屏蔽房主设置**，让怪物、老鼠和蟑螂都使用自己的选择。退出房间后开关自动关闭，重进同一房间也会重新跟随房主。跟随房主不会覆盖你保存的模型选择。每种生物分别判断。房主未同步或本机缺少对应模型时，先用自己的选择，再用游戏原版。房主明确选择原版时直接显示原版。

进入班次并关闭菜单后，按 **F5** 依次切换背后、正面、第一人称。滚轮调整距离，按住 **Alt** 移动鼠标环视。打开 **F8 → 视角与表情** 可调整镜头位置，开启“记住视角”后下次启动会沿用当前视角。

自动眨眼和语音口型默认开启，可在 **F8 → 视角与表情** 中分别关闭。自己的模型按游戏发送的语音音量张嘴，队友模型按收到的游戏语音估算元音口型。模组不会单独开启麦克风、保存音频或额外发送语音数据。语音口型尚待实机验证。

```text
游戏目录/
├── ShiftAtMidnight.exe
├── BepInEx/
└── ShiftAtMidnight-VRMAvatarMod/
    └── Models/
        └── Avatar.vrm
```

直接使用文件时，内容相同的模型会得到相同的自动 ID。改名不影响 ID。如需自定义标识，可以给每个模型单独建一个子目录，旁边放一份 [avatar.json](docs/Models.md)。

## 联机如何显示

默认开启“同步标识”。模组在 Steam 大厅成员数据中写入本局玩家编号、宠物网络编号和对应的模型 ID，或清除标记。房主还会分享老鼠、蟑螂和怪物的模型 ID。不会发送宠物名或模型文件。队友需要安装同一版本的模组，并在自己电脑上准备好对应模型。

| 情况 | 本地显示 |
| --- | --- |
| 对方明确选择游戏原版 | 原版 |
| 对方的模型 ID 在本地可用 | 本地相同 ID 的模型 |
| 缺少模型，指定了个人回退 | 使用个人选项。明确选择原版或指定模型不可用时显示原版 |
| 缺少模型，个人设置为跟随全局 | 全局回退。不可用时显示原版 |
| 没有匹配到队友身份 | 全局回退。不可用时显示原版 |

关闭同步后，不再向其他玩家公布自己的模型 ID。其他玩家仍可能按自己的全局回退设置显示你。个人回退和 Steam ID 的对应关系只保存在本地配置 `BepInEx/config/shiftatmidnight.vrmavatarmod.json` 中。

若 F8 无反应，检查目录层级和 `BepInEx/LogOutput.log`。分享配置档前请检查其中是否包含个人设置。卸载时通过管理器移除模组，或退出游戏后移除手动安装的插件目录。

## 构建与测试

使用 PowerShell 7、.NET 9 SDK 和 .NET 6 目标框架引用包。完整构建需要本地游戏已生成的 BepInEx 互操作程序集和 `plugins/ShiftAtMidnightLocalizationAPI/ShiftAtMidnightLocalizationAPI.dll`。测试环境为 Unity 6000.0.69f1 和 BepInEx 6.0.0-be.788。

```powershell
# 无需游戏和任何私人模型即可执行测试
dotnet run --project tests/CoreTests.csproj -c Release

# 编译并测试，通过后生成游玩包和 SHA-256 校验文件
./build.ps1 -Package
```

脚本依次使用 `-BepInEx` 参数、`SATM_BEPINEX` 环境变量和 Windows Steam 游戏库定位依赖。若有多个副本或安装路径特殊，可指定 `-BepInEx 'D:\Games\ShiftAtMidnight\BepInEx'`。

加上 `-TestVrm 'D:\Models\Avatar.vrm'` 可额外检查本地模型。`-Package` 在 `artifacts/packages/` 生成手动安装包，三段式正式版本还会生成使用相同 DLL 的 Thunderstore 包，各附 SHA-256 校验文件。打包不含模型和游戏依赖。GitHub 草稿只上传手动安装包及其校验文件，源码由 GitHub 自动提供。

### 维护者

推送前运行 `./check.ps1`。GitHub Actions 会检查受跟踪文件、PowerShell 语法和锁定的 NuGet 依赖，再运行独立测试。完整编译使用本地游戏引用。

创建草稿前，在 [CHANGELOG.md](CHANGELOG.md) 中将 `Unreleased` 下准备发布的内容移到对应版本，标题格式如 `## [0.1.0] - 2026-12-15`。版本号须与 `Directory.Build.props` 一致，不加 `v`。可运行 `./Get-ReleaseNotes.ps1 -Version 0.1.0` 预览正文。对应版本缺失、重复或正文为空时，脚本会在编译前停止。

只有准备上传时才运行 `./build.ps1 -Draft`。需登录 GitHub CLI，工作区干净且当前提交与 GitHub main 一致。脚本将对应版本的正文用作发布说明，编译、测试后将游玩包和校验文件上传至指向该提交的**发布草稿**。标签为 `v` 加上版本号，含连字符的版本标为预发布。手动发布前请检查说明和校验值，并与队友实机验证。

代码采用 [AGPL-3.0-only](LICENSE)。模型的许可独立于模组。
