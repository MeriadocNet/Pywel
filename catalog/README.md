# 帕卫尔本地数据目录

此目录由本机 Steam 版《红色沙漠》构建号 27464221 生成。工具只读取游戏资源，生成目录时不需要任何存档。名称、说明和图标来自本地安装的游戏，相关权利归 Pearl Abyss 所有。请保留在个人电脑上使用。若分享编辑器代码，请排除生成的游戏数据和图标，使用者可以在自己的安装目录中重新提取。

| 文件 | 本机条数 | 内容 |
| --- | ---: | --- |
| items.json | 7,073 | 中英文物品名称、说明、分类、堆叠上限、强化上限、插槽数和图标路径 |
| equipment.json | 1,453 | 按强化等级索引的装备数值、齿轮固定加成和可确认的被动效果等级 |
| icons | 5,125 | 7,051 种物品共用的 WebP 缩略图，最长边 96 像素。其余 22 种没有可用图标 |
| quests.json | 1,173 | 任务名、内部名称、类型与章节或分组 |
| missions.json | 6,872 | 目标名、所属任务、子目标与关联阶段 |
| stages.json / stages-en.json | 53,321 | 以相同编号索引中英文阶段名，未提供本地化文本时保留内部标识 |
| knowledge.json / knowledge-en.json | 6,839 | 以相同编号索引中英文知识名 |
| research.json | 6 所 / 44 项 | 从据点表的研究记录匹配项目、知识、前置分支、线索和双语说明 |
| kuku.json | 6 类 / 31 项 | 从嘟嘟鸟知识组与制作配方表提取材料路径、物品编号、制作地点及中英文用量说明 |
| strongholds.json | 1,120 | 地点知识与据点的双向映射，含 101 个遗迹标记和 517 个初始敌对事件 |
| royal.json | 4 地 | 各地 27 种商品、供货额度及特定任务订单 |
| points.json | 11,219 | 按场景编号和 UUID 索引的地图图层、X、Y、Z 坐标与内部名称 |
| nexus.json | 259 | 可通过唯一内部标识配对的阿比斯痕迹场景与知识编号 |

## 重新生成

在包含 Editor、catalog 和 vendor 的项目根目录执行以下 PowerShell 命令。需要 Windows x64 和 .NET 10 SDK。首次还原依赖可能需要联网。将第一行改为本机游戏根目录。脚本先生成到临时目录，仅在成功后更新上述文件。建议先关闭编辑器。

~~~powershell
$game = 'D:\SteamLibrary\steamapps\common\Crimson Desert'
.\prepare.ps1 -CoreOnly
$stage = Join-Path $env:TEMP ("PywelCatalog-" + [Guid]::NewGuid().ToString('N'))
dotnet run --project .\catalog\tools\Catalog.csproj -c Release -- $game $stage
if ($LASTEXITCODE -eq 0) {
    Copy-Item -Path "$stage\*.json" -Destination .\catalog -Force
    New-Item -Path .\catalog\icons -ItemType Directory -Force | Out-Null
    Copy-Item -Path "$stage\icons\*.webp" -Destination .\catalog\icons -Force
}
~~~

从 1.0.0 升级且已生成其他目录时，可在项目根目录单独更新 `catalog/equipment.json`。将 `$game` 设为本机游戏路径。

~~~powershell
dotnet run --project .\catalog\tools\Catalog.csproj -c Release -- $game .\catalog --equipment-only
~~~

预览表使用物品、状态和增益效果数据。每个物品的数组从强化 +0 开始，空对象表示该等级没有可展示的数值。当前版本的 190 种阿比斯齿轮中，有 107 种可显示固定数值或效果等级，其余使用物品说明或编号。效果等级不能直接换算为百分比。

## 数据来源与适用范围

- 物品、任务、知识和场景定义读取自资源组 0008，名称和说明读取自 0032 的 zho-cn 与 0020 的 eng 语言包，图标读取自 0012。少数内部记录没有中文名称，编辑器可按原始标识搜索。
- 工具使用项目 vendor 下的 [CDSE 1.12.0](https://github.com/geonuz/crimson-desert-save-editor/tree/4d82239e88740faf481f9e5dd9ded4aa24c6e26f) 资源读取代码。相关授权和依赖说明见 [LICENSES.md](../vendor/LICENSES.md)。读取客户端表的版本要求与该代码一致。更新游戏后若表结构发生变化，先保留当前目录。
- [场景表结构和野外痕迹的名称匹配](https://github.com/geonuz/crimson-desert-save-editor/blob/4d82239e88740faf481f9e5dd9ded4aa24c6e26f/src/CDSE.Tools/MapCatalogBuilder.cs)采用该项目记录的对应关系。另有 46 个岛屿场景按去掉阶段后缀后的唯一岛屿标识匹配。259 个匹配结果均落在该版本的阿比斯痕迹场景与知识列表中。未逐一在游戏中验证。5 个异空间和 2 个住宅场景缺少可直接匹配的标识，未将其绑定到具体知识。
- 物品表的堆叠上限来自客户端静态数据。实际可写数量还受容器容量、物品实例和存档结构限制。无强化上限记录时 maxEnchant 为 null。任务和目标可能关联多条阶段记录，名称索引本身不会推进剧情或发放奖励。
