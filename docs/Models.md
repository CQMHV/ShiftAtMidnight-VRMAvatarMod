# Local avatar files / 本地模型文件

[English guide](../README.md) · [中文说明](../README.zh-CN.md)

## Single file / 直接使用

Open the game folder containing `ShiftAtMidnight.exe` and drop a self-contained VRM 1.0 file into `ShiftAtMidnight-VRMAvatarMod/Models/`. All profiles for that installation share this directory. Subdirectories are scanned. With no manifest, the ID is `vrm.` followed by the lowercase SHA-256 digest of the complete file. Renaming the file leaves this ID unchanged. Editing or re-exporting it usually changes the ID.

打开 `ShiftAtMidnight.exe` 所在的游戏目录，把贴图内嵌的 VRM 1.0 文件放到 `ShiftAtMidnight-VRMAvatarMod/Models/`。同一份游戏的所有配置档共用此目录，支持子目录。没有清单时，模组根据整份文件内容生成 ID。改文件名不影响自动 ID，重新导出通常会改变它。

## Custom ID / 自定义标识

```text
ShiftAtMidnight-VRMAvatarMod/Models/
├── Solo.vrm
└── NightClerk/
    ├── Avatar.vrm
    └── avatar.json
```

```json
{
    "id": "studio.night-clerk",
    "model": "Avatar.vrm"
}
```

- Use one VRM per manifest directory. Store the JSON as UTF-8 without a BOM, up to 64 KiB. A manifest applies only to its own directory.
- `id` is required. Use 3–96 characters, with at least two dot-separated segments. Use lowercase ASCII letters, digits and internal hyphens. Empty segments and leading or trailing hyphens are invalid.
- `model` is optional. If present it must match the filename exactly, including case. Paths and URLs are not accepted.
- Duplicate local IDs are excluded from selection. The same ID on two computers selects each player's local file. No file transfer or content comparison takes place for custom IDs.

每份清单和一个 VRM 放在同一文件夹。使用 UTF-8 无 BOM 文本，清单上限为 64 KiB，只作用于当前目录。`id` 必填，长度为 3 至 96 个字符。至少有一个点号，各段可用小写英文字母、数字和段内短横线。不能出现空段。`model` 可以省略，填写时须与文件名大小写完全一致，不接受路径或网址。

若多个文件共用一个本地 ID，冲突文件都无法选择。修正后点击“重新扫描”。两台电脑上相同的自定义 ID 只代表双方约定，模组不会比较内容或传输模型。请避免在 ID 中包含个人信息。

## Model limits / 模型支持范围

The loader reads the binary glTF container and VRMC_vrm 1.0 humanoid mapping. Use triangle lists, normals, embedded PNG/JPEG textures, the first UV set and at most four influences per vertex. It reads the base color and alpha settings, including those of MToon materials, and renders them using the game's URP/Lit shader.

The mod animates mapped finger joints and simulates embedded VRMC_springBone 1.0 chains with sphere and capsule colliders. For automatic blinking, we recommend binding blink or both blinkLeft and blinkRight. For speech, bind aa, ih, ou, ee and oh. The reader uses VRM 1.0 preset morphTargetBinds with dense or sparse position and normal deltas. Use a trusted local model. External resources, compressed geometry, sparse base geometry, rotated texture transforms, additional UV sets, custom expressions and special MToon effects are unsupported. A thumbnail alone does not guarantee the body can be loaded.

加载器读取 VRM 1.0 的人形骨骼映射。推荐使用三角形列表、法线、内嵌 PNG 或 JPEG 贴图、第一组 UV，每顶点最多四个骨骼权重。模型主色、主贴图、透明和双面设置由游戏的 URP/Lit 渲染。模组自动驱动已映射的指骨，并模拟模型中 VRMC_springBone 1.0 的弹簧链、球形和胶囊碰撞体。自动眨眼建议绑定 blink 或同时绑定 blinkLeft 和 blinkRight。语音口型使用 aa、ih、ou、ee 和 oh。读取器支持 VRM 1.0 预设表情的 morphTargetBinds，可使用稠密或稀疏的位置和法线差值。只使用可信模型。暂不支持外部资源、压缩网格、稀疏基础几何、旋转纹理变换、额外 UV 通道、自定义表情和 MToon 特效。能看到缩略图只表示元数据可读。

## Automatic expression matching / 自动表情匹配

Explicit VRM bindings take priority. If no blink is bound, the mod looks for `vrc.blink` first, then `まばたき`. Missing vowels are matched individually. Matching uses whole names in mesh `extras.targetNames`, ignoring case. The mod never edits the VRM.

优先使用 VRM 已绑定的表情。没有眨眼绑定时，先找 `vrc.blink`，再找 `まばたき`。缺少的元音逐个匹配。模组读取网格 `extras.targetNames` 中的完整名称，忽略大小写，不修改 VRM 文件。

| VRM | aa | ih | ou | ee | oh |
| --- | --- | --- | --- | --- | --- |
| VRChat | vrc.v_aa | vrc.v_ih | vrc.v_ou | vrc.v_e | vrc.v_oh |
