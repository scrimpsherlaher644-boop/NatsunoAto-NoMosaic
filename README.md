# NatsunoAto-NoMosaic

> 18+ / NSFW。本项目仅包含 BepInEx 插件源代码，**不含任何游戏文件、素材或反编译产物**，使用前请自备正版游戏。

《ナツノアト ～年上幼なじみとの田舎暮らし～》的运行时去码插件（BepInEx 6 / IL2CPP）。

- 只改内存里的材质参数，**不修改任何游戏文件**，删除 DLL 即完全还原
- 不涉及破解、不绕过任何 DRM
- 适配 Unity 2022.3.22f1 + URP，**只适用于旧体验版**（`_PixelSize` 属性版本，见下）

---

## ⚠️ 适用版本

| 游戏版本 | 是否适用 | 说明 |
|---|---|---|
| 旧体验版（材质 `mosaic` / `mosaicsimple`，`_PixelSize` = 21.9 / 26.0） | ✅ 适用 | 本插件 v1.2.0 为它编写，H 场景马赛克可去除 |
| 正式版 1.0.13 | ❌ 不适用 | 见下方说明 |

**正式版 1.0.13 实测（2026-12-25）：本插件无效，也没有任何运行时去码的办法。**

- 正式版把着色器属性改成了 `_BlockRatio`（默认 0.011），材质变成 `mosaicdanmen` / `mosaicpenis` / `mosaicpussy`。本插件按 `_PixelSize` 匹配，正式版日志会一直是 `mosaic=0`。
- 更关键的是：正式版 H 场景是 `MediaDisplayManager` 播放的**预渲染 webm 视频**（`StreamingAssets\Videos\Display\<事件>\*.webm`），马赛克已经烘在视频像素里。
- 实测把 `_BlockRatio` 压到 0.0001（材质 + 每帧 MaterialPropertyBlock 双写）、禁用全部 7 个 mosaic 材质 Renderer、关闭 `MosaicDisplayScaleDriver`，画面上的码均无变化；游戏里也不存在第二套马赛克实现。
- 结论：正式版的马赛克**不可能**通过插件或改内存去掉（换无码源视频 / AI 逐帧重绘都不算"去码"）。

---

## 原理（旧体验版）

旧体验版的马赛克不是视频里烘死的，也不是贴图，而是**运行时用一个自定义着色器画出来的**：

| 项 | 值 |
|---|---|
| 着色器 | `Custom/MosaicCensorSimple` |
| 属性 | `_PixelSize`(Range)、`_TintColor`(Color)、`_TintStrength`(Range) |
| 材质 | `mosaic`（`_PixelSize` = 21.9）、`mosaicsimple`（26.0） |

`_PixelSize` 是**屏幕像素块大小**，21.9 表示画面按 21.9×21.9 像素一格降采样。把它压到 `1` 就是逐像素，视觉上等于没有马赛克。同时把 `_TintStrength` 置 0，避免遮罩区域被染色。

### 为什么不能简单地"改材质值"

这条踩了很久，写在最前面：

1. **游戏每帧会重写 `_PixelSize`**。在 `Update` 或定时器里改，只能抢到偶尔一帧，表现是"马赛克闪一下又恢复原样"。
2. 正确做法是挂钩 `UniversalRenderPipeline.Render`（两个重载都要挂），在**每帧渲染开始前**写入，晚于游戏自身逻辑，值才压得住。
3. **必须用 `Resources.FindObjectsOfTypeAll<Material>()` 全局枚举**。目标材质常挂在 `visible = false` 的渲染器上，只遍历场景内可见 `Renderer` 会漏掉，日志里表现为 `renderers=9000+` 但 `mosaic=0`。
4. **绝对不要用 `renderer.materials`**。它每次调用都会实例化一份材质副本，实测每 2 秒泄漏 108 个材质，长时间游玩会吃穿内存。用 `sharedMaterials`。
5. **不要高频全场景遍历**。上万材质 + 九千渲染器的扫描单次要几百毫秒，每 2 秒跑一次就是稳定卡顿。现在的策略是：材质列表为空才重扫，且至少间隔 15 秒。

---

## 环境要求

- 游戏：ナツノアト ～年上幼なじみとの田舎暮らし～（Unity 2022.3.22f1，IL2CPP，.NET 6）
- [BepInEx 6.0.0-be.785](https://github.com/BepInEx/BepInEx)（IL2CPP x64 版本）
- .NET SDK 8.x（编译用；只装运行时不够，`net6.0` 目标必须用 SDK 编译）

## 安装 BepInEx

1. 下载 BepInEx 6 IL2CPP x64，解压到游戏根目录（`winhttp.dll`、`doorstop_config.ini`、`BepInEx\` 与 `NatsunoAto.exe` 同级）。
2. 启动一次游戏再退出。`BepInEx\interop\` 会自动生成——**这一步不能跳过**，编译需要里面的程序集。
3. 把本项目的 `NatsunoAtoNoMosaic.dll` 放进 `BepInEx\plugins\`。

## 编译

```powershell
git clone https://github.com/scrimpsherLaher644-boop/NatsunoAto-NoMosaic.git
cd NatsunoAto-NoMosaic
.\build.ps1 -GameDir "D:\Games\NatsunoAto"
```

`build.ps1` 会编译并把 DLL 复制到 `BepInEx\plugins\`。也可以手动：

```powershell
dotnet build .\src\NatsunoAtoNoMosaic.csproj -c Release -p:GameDir="D:\Games\NatsunoAto"
```

`GameDir` 默认值是 `C:\Games\NatsunoAto`，按自己路径覆盖即可。工程里所有程序集引用都来自 `$(GameDir)\BepInEx\core` 与 `$(GameDir)\BepInEx\interop`，**不会把游戏程序集打进产物**（`Private=false`）。

## 验证是否生效（旧体验版）

启动游戏，看 `BepInEx\LogOutput.log`：

```
[NoMosaic] URP Render hooks = 2
[NoMosaic] mat=mosaic shader=Custom/MosaicCensorSimple pixel=21.9
[NoMosaic] mat=mosaicsimple shader=Custom/MosaicCensorSimple pixel=26.0
[NoMosaic] sweep#5 materials=786 mosaic=2
```

- `URP Render hooks = 2` → 渲染入口挂钩成功
- `mosaic=2` → 找到了两颗遮罩材质

进入 H 场景后马赛克应当消失。

## 排错

| 现象 | 原因 | 处理 |
|---|---|---|
| 没有 `URP Render hooks` 这行 | 游戏不是 URP 渲染，或 BepInEx 版本不匹配 | 确认游戏版本与 BepInEx 版本 |
| 一直是 `mosaic=0` | ① 材质还没加载 / 不在当前场景 → 进入 H 场景后等 15 秒再查日志；② 装的是正式版 1.0.13（属性名已换） | ② 见上「适用版本」，本插件不适用正式版 |
| 改完闪一下又恢复 | 写入时机太早，被游戏覆盖 | 确认渲染入口挂钩数量是 2 |
| 每隔几秒卡一下 | 扫描频率过高 | 调大 `Pulse()` 里的 15 秒间隔 |

## 卸载

删除 `BepInEx\plugins\NatsunoAtoNoMosaic.dll`。游戏文件与存档均不受影响。

## 免责声明

- 本项目仅供个人学习与本地使用，请勿用于传播修改后的游戏内容。
- 不提供、不包含、不链接任何游戏本体或素材。请通过正规渠道（DLsite）购买。
- 使用者需自行承担所在地区法律法规带来的风险。

## License

MIT，见 [LICENSE](LICENSE)。

---

## 日本語

『ナツノアト ～年上幼なじみとの田舎暮らし～』のモザイクを実行時に無効化する BepInEx 6 プラグインです。

**※ 旧体験版（`_PixelSize` 版）専用です。製品版 1.0.13 では属性が `_BlockRatio` に変わり、H シーンはモザイクが焼き込まれた webm 動画（`StreamingAssets\Videos\Display\`）になったため、本プラグインは無効です（実測で確認済み）。**

ゲーム本体・素材・逆コンパイル成果物は一切含みません。正規版をご用意ください。

シェーダー `Custom/MosaicCensorSimple` の `_PixelSize`（モザイクのブロックサイズ、既定 21.9 / 26.0）を毎フレーム描画直前に `1` へ上書きします。ゲーム側が毎フレーム値を戻すため、`UniversalRenderPipeline.Render` にフックする必要があります。

導入：BepInEx 6（IL2CPP x64）をゲーム直下に置き、一度起動して `BepInEx\interop` を生成 → `NatsunoAtoNoMosaic.dll` を `BepInEx\plugins\` に入れる。

## English

A BepInEx 6 plugin that removes the runtime mosaic in *Natsuno Ato* by forcing the shader property `_PixelSize` to `1` right before each frame is rendered.

**Note: targets the old trial build (`_PixelSize`) only. The retail build 1.0.13 renamed the property to `_BlockRatio` and its H scenes are pre-rendered webm videos with the mosaic baked into the pixels — this plugin does nothing there (verified).**

The game rewrites this property every frame, so patching `UniversalRenderPipeline.Render` is required — writing from `Update` only lands on a single frame and looks like a flicker.

No game assets are included. You must own a legitimate copy.
