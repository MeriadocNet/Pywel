# 帕卫尔地表底图与高度

底图和高度表从本机《Crimson Desert》PC 版安装目录生成。编辑器可以离线显示，不会请求在线地图服务。底图覆盖本体地表，未绘制独立的空中、地下或扩展区域。地形和纹理的原始权利归 Pearl Abyss 所有。这些文件仅供本地使用。

首次构建请按[项目编译说明](../README.md#编译与发布)运行 `prepare.ps1`。若只需更新地图，在项目根目录运行以下命令，将 `$game` 换成本机游戏目录。第一项生成底图、缩略图和两份高度数据，第二项生成地点与区域标记。

~~~powershell
$game = 'D:\SteamLibrary\steamapps\common\Crimson Desert'
dotnet run --project .\world\tools\GroundTiles.csproj -c Release -- $game .\world
dotnet run --project .\world\tools-nodes\Nodes.csproj -c Release -- $game .\world
~~~

## 坐标与文件

世界坐标采用 X 向东、Z 向北、Y 表示海拔。两张图均以左上角为原点，宽和高各覆盖 12,000 个游戏世界单位。

- `pywel.webp` 是 5,034 × 5,034 的地形图，`pywel-thumb.webp` 是同一范围的 512 × 512 缩略图。
- `u = (X + 13550) / 12000`，`v = (4300 - Z) / 12000`。只在 `0 ≤ u,v < 1` 时查询高度。
- `height.bin` 按行存储 1,024 × 1,024 个小端有符号 16 位整数。索引为 `floor(v * 1024) * 1024 + floor(u * 1024)`，字节偏移为该索引乘以 2。值为地表 Y 的估算值，`-32768` 表示水面或无法确定高度。

## 生成与校验

1. 从游戏归档组 `0012` 的 `ui/texture/image/worldmap` 读取地形边界、道路和山脊距离场。取 DDS 的最高分辨率层，以 LZ4 展开已压缩的数据，拼接 16 × 16 块时去除各边 1 个像素的重复边缘。通过地表水位与道路参照点拟合世界坐标，保留约 0.4194 像素/世界单位的原始比例。
2. 从归档组 `0015` 的 `leveldata/rootlevel/terrain` 读取 `height16f` 和 `heighttable`。每块地形占 1,024 × 1,024 世界单位，取 512 × 512 个无符号高度样本，以 `heightOffset + heightRange * sample / 65535` 还原 Y。对多个采样间距的坡度计算阴影，叠加水系和道路。颜色与明暗为编辑器绘图风格。
3. 在每个高度单元格的中心附近取 3 × 3 个地形样本的中位数并四舍五入，再标记水域。与本机游戏数据中的篝火坐标核对，海拔绝对误差中位数约 0.37，90% 分位数约 4.56。

高度表的单元格边长约 11.7 个世界单位。悬崖、桥梁、屋顶、洞穴、水边等位置可能与实际落脚点有明显差异。高度表无法判断碰撞体、禁入区域或剧情限制。修改坐标前应保留可恢复的原档。

归档索引与场景记录的格式参考 [CDSE 归档读取实现](https://github.com/geonuz/crimson-desert-save-editor/tree/4d82239e88740faf481f9e5dd9ded4aa24c6e26f/src/CDSE.Core/Archives) 和 [场景目录生成实现](https://github.com/geonuz/crimson-desert-save-editor/blob/4d82239e88740faf481f9e5dd9ded4aa24c6e26f/src/CDSE.Tools/MapCatalogBuilder.cs)。
## 地点标记

`nodes.json` 记录 1,106 个有效地点的知识编号与 `[X,Y,Z]` 坐标。组 `0008` 中 `knowledgeinfo` 记录名称后的第 22 字节偏移量处为对应的 `factionnode` 编号。读取该节点名称后偏移量 43 处的三个小端单精度浮点数作为地图标记，剔除零向量和范围外的点位。坐标表示地点的标记位置，并不保证角色可以在此处站立。空中地点以水平投影显示。

`regions.json` 提供 142 个自然区域知识编号与代表点。通过 `regioninfo` 中类型为 8 的记录关联知识编号和 `Bitmap_Region_Nature` 的区域编号，在每个区域内选择离几何中心最近的一个 10 米栅格，并取其地形高度。两张知识表不重叠。代表点适合展示区域和操作知识状态，部分位于海湾或河口，无法作为安全的传送目的地。

## 地图迷雾编码

本机存档的 `FogSaveData._fogRLESaveData` 用 `_lengthList` 和 `_codeList` 进行游程编码。展开为 1,520,768 字节时，对应 3,488 × 3,488 个二进制格子。每行占 436 字节，按最低有效位在前排列。列号为 `floor((X+23584)/10)`，行号为 `floor((16416-Z)/10)`，从 0 开始。对应位为 1 表示迷雾已揭开。旧版本存档的尺寸可能不同。
