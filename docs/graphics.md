# Pywel 游戏优化 · Game optimization

## 离线预览 · Offline preview

无需安装或运行跑分软件。指定游戏目录后，打开「游戏优化」，核对显卡，选择估算分辨率与偏好。默认按刷新率、处理器与显卡性能、内存及显存预算选择目标帧率，也可手动指定 30 / 60 / 90 / 120 FPS。自动分辨率依次取游戏配置、主显示器或 1920 × 1080。**显存用量和预算仅为估算，目标 FPS 不代表实测或保证帧率。** 这些选择不会切换显卡、改变输出分辨率或设置帧率上限。

No benchmark software is needed. Select the game folder, open **Graphics**, check the GPU and choose a resolution and preference. Auto selects a target based on refresh rate, CPU and GPU performance, RAM and VRAM budget. You can also choose 30, 60, 90 or 120 FPS. Auto uses the game resolution, then the primary display, then 1920 × 1080. **VRAM use and budget are estimates. Target FPS is a planning input, with no measured or guaranteed frame rate.** These choices leave the active GPU, output resolution and frame cap unchanged.

### 自动目标与不可达提示 / Estimated targets and limits

**目标帧率 → 自动** 旁显示当前硬件、估算分辨率和偏好下的目标。手动指定帧率时仍显示同一组硬件的自动推荐。若连最低的 30 FPS 档也未通过估算，按钮会提示「30 FPS 难达」。这是一套档位估算规则，实际表现还与场景、驱动和后台负载有关。

**Auto** shows the estimated target for the selected hardware, resolution and preference, even when a manual target is active. **30 FPS unlikely** means even the lowest target failed the estimate. Actual performance depends on scenes, drivers and background activity.

| 限制 / Limit | 估算依据 | What the check uses |
|---|---|---|
| GPU | 参考成绩或型号分档，结合输出分辨率、实际渲染比例和帧生成开销。 | Score or model tier, output resolution, internal render scale and frame generation overhead. |
| CPU | 单线程成绩或处理器代际，以及可用线程数。 | Single-thread score or processor generation, capped by available threads. |
| 显存 / VRAM | 降低特效、纹理和画质并尝试支持的 DLSS 缩放后，预计用量仍超出预算才报不足。容量未知时另行说明。 | Final estimated use after quality reductions and supported DLSS fallback scales. Unknown capacity is shown separately. |
| 内存 / RAM | 参考 Windows 版 16 GB 要求，为硬件保留空间留出余量。 | The 16 GB Windows requirement with a tolerance for hardware reservations. |

Windows 硬件基准参见 [Steam 系统需求](https://store.steampowered.com/app/3321460/CRIMSON_DESERT/) 和 [Pearl Abyss 配置说明](https://crimsondesert.pearlabyss.com/en-Us/News/Notice/Detail?_boardNo=62)。各档位的估算与降档规则由编辑器实现。

Pywel uses the [Windows requirements](https://store.steampowered.com/app/3321460/CRIMSON_DESERT/) and [publisher’s specifications](https://crimsondesert.pearlabyss.com/en-Us/News/Notice/Detail?_boardNo=62) as reference points. Target tiers and fallback rules are editor estimates.

若出现「预估无法达成」，先检查所有列出的原因。刷新率不足单独提示。编辑器优先尝试当前分辨率下的更低帧率，再按原宽高比尝试更小的分辨率。只有通过重新估算的组合才会显示「预览建议档位」。点击后只刷新预览。如需调整输出分辨率，请在游戏中自行选择。

If a target appears out of reach, check each listed limit. Refresh-rate warnings are independent. Pywel tries lower frame rates at the current resolution first, then smaller resolutions at the same aspect ratio. **Preview alternative** only appears for a combination that passes a fresh estimate. It refreshes the preview. Change the output resolution in the game if needed.

### 跑分来源 / Score sources

优先匹配本机已有的成绩，包括「文档」中的 CPU-Z 17.01 单线程文本报告和「文档」下 `3DMark` 文件夹中的 Steel Nomad DX12 或 Time Spy 图形分。**联网查询默认关闭**。开启后，Pywel 获取下列公开页面，在本机匹配型号，不上传硬件标识、跑分文件或存档。没有匹配成绩时，按硬件规格估算。

Pywel prefers matching CPU-Z 17.01 single-thread reports in Documents and Steel Nomad DX12 or Time Spy graphics scores in `Documents\3DMark`. **Online lookup is off by default.** When enabled, Pywel fetches the public pages below and matches models locally without uploading hardware IDs, benchmark files or saves. Missing scores fall back to hardware estimates.

[CPU-Z](https://valid.x86.fr/bench/1) · [UL 3DMark](https://benchmarks.ul.com/compare/best-gpus) · [NVIDIA DLSS](https://www.nvidia.com/en-us/geforce/technologies/dlss/)

## 应用与恢复 · Apply and restore

先在游戏内保存一次设置，完全退出游戏后重新检测。展开「画质设置对比」，核对后点「一键优化」并确认。Pywel 依据游戏自带的 Windows 预设，仅调整指定画质项，如纹理、阴影、模拟和光追，并切换到自定义。配置或预设无法识别时禁止写入。预览后配置有变，请重新检测。

Save settings in the game once, exit fully and detect again. Review **Settings comparison**, then choose **Optimize** and confirm. Pywel uses the game's Windows presets to adjust selected options such as textures, shadows, simulation and ray tracing, switching to Custom. Unrecognized settings or presets block writes. Refresh the preview if settings change.

- 配置 · Settings — `%LOCALAPPDATA%\Pearl Abyss\CD\save\user_engine_option_save.xml`
- 备份 · Backups — `%LOCALAPPDATA%\PywelEditor\GraphicsBackups\`

应用或恢复前会自动备份当前配置，不改动游戏存档。回退时按时间选择备份（最多显示最近 50 份），点「恢复配置」并确认。**恢复会替换整份 XML，覆盖备份后改过的其他选项。**

Pywel backs up current settings before writing and leaves game saves untouched. Choose a timestamp from the latest 50 backups, select **Restore** and confirm. **Restoring replaces the entire XML file, including other options changed since that backup.**

## 原生 DLSS · Native DLSS

以下是 Pywel 的推荐条件。还需检测到相应游戏组件，并受 CPU、显卡性能、内存和专用显存预算限制。共享内存不计入显存，Pywel 不修改系统设置。

Pywel checks for the corresponding game files and considers CPU and GPU performance, RAM and dedicated VRAM. Shared memory is excluded. Pywel leaves system settings unchanged.

- **DLSS 4.5** — RTX 20 系列及以上，驱动 ≥ 591.74。光线重建还需开启光追。
  RTX 20 series or newer with driver 591.74 or later. Ray Reconstruction also requires ray tracing.
- **帧生成 · Frame Generation** — RTX 40 系列及以上，确认已开启硬件加速 GPU 计划，目标 ≥ 90 FPS。
  RTX 40 series or newer with hardware-accelerated GPU scheduling confirmed on and a target of at least 90 FPS.
- **动态多帧生成 · Dynamic Multi Frame Generation** — 还需 RTX 50 系列、驱动 ≥ 595.97、目标 120 FPS 和至少 120 Hz。
  Also requires RTX 50 series, driver 595.97 or later, a 120 FPS target and at least 120 Hz.

驱动要求参考 [NVIDIA DLSS 4.5 FAQ](https://www.nvidia.com/en-us/geforce/forums/game-ready-drivers/13/584406/nvidia-dlss-45-FAQ/)。该功能还需游戏和驱动实际支持。
The driver check follows NVIDIA’s DLSS 4.5 FAQ. Availability also depends on game and driver support.

## 可选 DLSS 5 模组 · Optional DLSS 5 mod

**非官方，仅限离线游玩，尚未实机验证游戏能否加载。** 画质优化不会安装模组。安装器要求 GeForce RTX 50 系列、驱动 ≥ 615.00 和游戏原生 DLSS 超分辨率组件。

**Unofficial and for offline play only. In-game loading is unverified.** Optimization does not install the mod. The installer requires a GeForce RTX 50 series GPU, driver 615.00 or later and the game's native DLSS Super Resolution files.

1. 完全退出游戏，点「安装或管理 DLSS 5」。检查 `bin64` 中的现有文件、冲突和下载量。同名文件校验一致则保留，不一致则阻止安装。
   Exit the game and choose **Install or manage DLSS 5**. Review existing files in `bin64`, conflicts and download size. Matching files stay in place. A conflicting file blocks installation.
2. 离线安装时，点「选择组件文件夹」，选择直接存放下表所列解压文件的目录，也可放在编辑器的 `tools\dlss5` 下。ReShade 可用原名 `ReShade64.dll`。确认下载量为零。
   For offline installation, use **Choose component folder** and select a folder containing the extracted files below, or put them directly in the editor's `tools\dlss5` folder. Pywel also accepts `ReShade64.dll` under its original name. Check that the download size is zero.
3. 点「安装 DLSS 5」后，**只有再点「确认安装」才会下载缺失组件并安装**。下载独立于联网查分开关。Pywel 校验下载包和组件，仅提取所需文件，不运行 ReShade 安装程序。
   Choose **Install DLSS 5**. **Only Confirm install starts installation and any required downloads**, independently of online score lookup. Pywel verifies packages and files, extracting only the required components without running ReShade Setup.

卸载时，Pywel 只删除本程序记录为新增且校验仍一致的组件，保留原有文件。安装后可在游戏内开启原生 DLSS，按 Home 打开 ReShade 检查 RenoDX 是否加载。

Uninstall removes only files Pywel recorded as newly added and can still verify. Pre-existing files stay in place. To check loading yourself, enable native DLSS in the game and press Home to look for RenoDX in ReShade.

### 固定版本与来源 · Pinned versions and sources

ReShade 来自官网。RenoDX 和 NVIDIA DLSS NR 来自 RankFTW/rhi-repo 社区镜像。下表为解压后的文件哈希。

ReShade comes from its official site. RenoDX and NVIDIA DLSS NR come from the RankFTW/rhi-repo community mirror. Hashes apply to the extracted files.

| 版本下载 · Version download | 安装文件 · Installed file | SHA-256 |
| --- | --- | --- |
| [ReShade 6.8.0 · Add-on](https://reshade.me/downloads/ReShade_Setup_6.8.0_Addon.exe) | `dxgi.dll` | `0CEE63F9C9F13F3AC909C5B4903F4DBB4B719A7AB3B4F13B0DEAF83C814B94F7` |
| [RenoDX DLSS5 10.8.0](https://github.com/RankFTW/rhi-repo/releases/download/renodx-dlss5-10.8.0/renodx-dlss5_10.8.0.zip) | `renodx-dlss5.addon64` | `79871879324053D49931A9F8C1865FCB83E8146DF4A56B146D7A8A14CC7E70FE` |
| [NVIDIA DLSS NR 310.9.16.0](https://github.com/RankFTW/rhi-repo/releases/download/dlssnr-310.9.16-nvidia/nvngx_dlssnr_310.9.16-nvidia.zip) | `nvngx_dlssnr.dll` | `2BC19BC09A7B89DD44F73E2AC0108FCC586E2154BDD0830F242F4F040E28789F` |
