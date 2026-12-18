# 帕卫尔与未知征途地图

Pywel 从本机游戏归档生成地表图、缩略图、地形高度和可交互标记。底图不依赖联网服务。空中、海底、洞穴与室内地点按水平位置投影到同一张地图上，编辑器不会为这些空间生成独立楼层或计算可通行路线。地形和纹理的权利归 Pearl Abyss 所有，生成文件仅供本地使用。

## 选择地图

安装「未知征途」后，编辑器保留本体地图与包含 DLC 的扩展地图。使用底部的内容模式按钮切换，切换前先保存或撤销当前修改。

- **仅本体**使用原地图。新场景点、地点知识及传送点不会出现在本体操作中。
- **未知征途**使用连续的帕卫尔大陆与周边海域地图。点击「海域总览」移至海岛区域并启用地区图层。「仅 DLC 标记」筛选显示和搜索结果，范围操作与画笔仍会处理选区内勾选类别的全部传送点。
- 两种模式都能缩放、拖动、搜索、设定目的地、查看地形高度，以及使用范围、画笔与 SVG 蒙版编辑迷雾。水下、海上和缺少可靠地形的位置不提供角色自动贴地。见[地表高度](./ground.md)。

## 本地生成

首次构建或切换游戏版本时，请按[项目编译说明](../README.md#编译与发布)运行 `prepare.ps1`。它会为本体和已安装的 DLC 分别生成完整资源并记录游戏版本。若只需重建当前游戏版本的地图，在项目根目录运行以下命令。请把 `$game` 换成本机游戏目录。

~~~powershell
$game = 'D:\SteamLibrary\steamapps\common\Crimson Desert'
$prior = $env:PYWEL_BASE_ONLY
try {
    foreach ($mode in 'base', 'expansion') {
        if ($mode -eq 'base') {
            $env:PYWEL_BASE_ONLY = '1'
            $target = '.\world'
        } else {
            if (!(Test-Path -LiteralPath (Join-Path $game 'dlc\dlc_01\0008\0.pamt'))) { break }
            $env:PYWEL_BASE_ONLY = '0'
            $target = '.\expansion\world'
        }
        dotnet run --project .\world\tools\GroundTiles.csproj -c Release -- $game $target
        if ($LASTEXITCODE) { throw 'GroundTiles failed.' }
        dotnet run --project .\world\tools-nodes\Nodes.csproj -c Release -- $game $target
        if ($LASTEXITCODE) { throw 'Nodes failed.' }
    }
} finally { $env:PYWEL_BASE_ONLY = $prior }
~~~

独立生成命令只更新地图文件。物品、场景和知识目录仍需由对应版本的 Catalog 生成。

## 坐标与文件

世界坐标 X 向东增加，Z 向北增加，Y 表示海拔。底图 `pywel.webp` 和 512 × 512 的缩略图 `pywel-thumb.webp` 采用同一范围，左上角为原点。

| 模式 | 输出目录 | 地形图像素 | 左上角 X / Z | 地图边长 | 归一化坐标 u / v |
| --- | --- | --- | --- | --- | --- |
| 仅本体 | `world` | 5,034 × 5,034 | −13550 / 4300 | 12,000 | `(X + 13550) / 12000` / `(4300 - Z) / 12000` |
| 未知征途 | `expansion/world` | 7,168 × 7,168 | −14830 / 4940 | 21,600 | `(X + 14830) / 21600` / `(4940 - Z) / 21600` |

在 `0 ≤ u,v < 1` 时，`height.bin` 提供选点预览高度。这张粗表按行存储 1,024 × 1,024 个小端有符号 16 位整数，字节偏移量为 `2 * (floor(v * 1024) * 1024 + floor(u * 1024))`。每个样本取中心附近 3 × 3 个地形样本的中位数并四舍五入。`−32768` 表示水面或缺少高度。移动角色时使用精细的 `ground.bin`。

## 底图与标记

1. 从游戏归档组 `0012` 的 `ui/texture/image/worldmap` 读取地形边界、道路和山脊距离场。拼接 DDS 的最高分辨率层时，每边去除 1 个重复像素。本体使用 16 × 16 块，约 0.4194 像素/世界单位。扩展图使用 25 × 25 块，原点为 X = −19456、Z = 8192，比例为 `12750 / 30720`。
2. 从归档组 `0015` 的 `leveldata/rootlevel/terrain` 读取地形并计算阴影。扩展模式会分别为地形元数据和高度样本查找 DLC 覆盖文件，未被覆盖的文件沿用本体。
3. `nodes.json` 记录地点知识编号与 `[X,Y,Z]`。在组 `0008` 的 `knowledgeinfo` 名称后偏移 22 字节读取对应的 `factionnode` 编号，再取节点名称后偏移 43 字节的三个小端浮点数。扩展模式会保留海底遗迹和水下洞穴的低海拔坐标。
4. `regions.json` 以接近区域中心的区内格子作为代表点。自然区域使用 `regioninfo` 类型 8 与 `Bitmap_Region_Nature`。扩展地图还会将 `Bitmap_Region` 两个独立的游程编码平面合成为 16 位区域编号，对应类型 7 的海域。代表点可能位于水下。
5. 在本机 Steam 构建 `27471360`，两种模式分别生成 1,106 / 1,246 个地点和 142 / 164 个区域。扩展图的显示范围更大，会包含一些额外的共用地点。「仅 DLC 标记」可筛出 139 个专属地点（含 64 个洞穴）、16 个专属区域和 710 个场景点，其中有 27 处阿比斯痕迹和 29 处阿比斯标石。痕迹使用知识记录，标石使用场景发现记录。

归档索引与场景记录的格式参考 [CDSE 归档读取实现](https://github.com/geonuz/crimson-desert-save-editor/tree/4d82239e88740faf481f9e5dd9ded4aa24c6e26f/src/CDSE.Core/Archives) 和 [场景目录生成实现](https://github.com/geonuz/crimson-desert-save-editor/blob/4d82239e88740faf481f9e5dd9ded4aa24c6e26f/src/CDSE.Tools/MapCatalogBuilder.cs)。

## 地图迷雾编码

存档的 `FogSaveData._fogRLESaveData` 通过 `_lengthList` 和 `_codeList` 保存游程编码。展开为 1,520,768 字节时，对应 3,488 × 3,488 个二进制格子。每行占 436 字节，按最低有效位在前排列。列号为 `floor((X+23584)/10)`，行号为 `floor((16416-Z)/10)`，从 0 开始。对应位为 1 表示迷雾已揭开。

| 模式 | 画笔和蒙版可写范围（格） | 起始列 / 行 | 含渲染边缘的预览（格） |
| --- | --- | --- | --- |
| 仅本体 | 1,200 × 1,200 | 1003 / 1212 | 1,224 × 1,224 |
| 未知征途 | 2,160 × 2,160 | 875 / 1148 | 2,184 × 2,184 |

两种模式共用存档中的迷雾网格。对 3,488 × 3,488 的存档，「揭开本体迷雾」只修改本体地图范围内的格子，保留范围外的海域。扩展模式的「揭开全部迷雾」会在确认后处理整个存档网格。旧版 2,048 × 2,048 网格不提供局部编辑，仅支持确认后全图揭开。揭开迷雾不会自动解锁地点或传送点。
