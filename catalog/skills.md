# 技能树数据 · Skill tree data

Pywel 1.4.0 从本机 Steam 版《红色沙漠》读取技能树和中英文说明。下列统计基于客户端构建号 `27471360`。生成时使用游戏资源、本地知识目录和 CDSE 技能定义，无须读取存档。游戏文本和图标的权利归 Pearl Abyss 所有。请在本地生成这些资源，分享源码时排除生成的数据和图标。

## 本体与未知征途 · Base game and Charting the Unknown

表中每格按 **本体 / 启用 DLC 后的总数** 列出。节点数只统计图上可编辑的节点，条目数还包括关联技能。等级数是各条目的等级上限之和。

Each pair shows **base game / total with DLC**. Visible nodes are editable on the tree. Skill counts include linked abilities. Ranks sum the level caps of all entries.

| 角色 / Character | owner | player | tree | 可编辑节点 / Nodes | 技能条目 / Skills | 等级 / Ranks |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 克里夫 / Kliff | 0 | 1 | 50 | 47 / 48 | 106 / 117 | 196 / 207 |
| 翁卡 / Oongka | 1 | 6 | 51 | 46 / 47 | 86 / 97 | 166 / 177 |
| 德米安 / Damiane | 2 | 4 | 52 | 44 / 45 | 86 / 97 | 168 / 179 |
| 合计 / Total | | | | **137 / 140** | **278 / 311** | **530 / 563** |

本体有 137 个可编辑节点、2 个隐藏共享条目和 139 个关联技能。未知征途为每名角色增加一个「极意」节点和 10 个关联技能，共新增 33 项。在技能树左上角点击 **DLC · 极意** 可定位当前角色的节点。搜索 `DLC` 可列出该角色新增的 11 项技能。

在极意详情里可以单独或批量习得、遗忘 **10 项共享极意条件**。这些条件是另外的知识记录，三名角色共用，名称可能沿用克里夫对应的技能名。角色的一键满级和重置只处理该角色的专属技能，保留共享条件。满足条件和提升技能等级是独立操作。每次批量修改均可一次撤销。本体模式隐藏额外节点和条件，保留存档中已有的 DLC 记录。

The DLC adds one Ascend node and ten linked skills per character. Select **DLC · Ascend** to focus the current hero’s node, or search for `DLC` to see their eleven new skills. The **ten shared Ascend requirements** are separate knowledge records. Learn or forget them individually or as one batch on the Ascend panel. Some labels use Kliff’s skill names for all three heroes. Maxing or resetting a character leaves these shared records intact. Each batch is one undo step. Base mode hides the extra skills and requirements and preserves existing DLC records.

## 数据约定

- `skill-tree.json` 中的 `characters` 包含角色名、角色编号 `player` 和各自的 `nodes`。节点的 `id` 只在该树内唯一。`key` 对应存档知识编号，`skill` 对应游戏技能编号。
- `x`、`y`、`branch`、`color` 和 `guides` 直接读取 `SkillTreeInfo`。坐标为界面绝对坐标，纵轴向下。引导线从 `parent` 节点中心经 `points` 到达当前节点，只描述布局。生成器会略过从已删除的 850 号节点通向克里夫 1650 号节点的引导线。
- 20 号分支的冥想和钓取道具位于原点，在克里夫和翁卡的表内重复出现。编辑器按知识编号各保留一条，统计时归入克里夫，批量编辑时两者均保留。冥想没有对应的图集区域，`icon` 为空。
- 克里夫 1050 号节点指向技能 1026，在当前知识表找不到匹配项。编辑器以 `key = 0` 保留展示节点，借用同名 BlackWolf 知识 40068 的法则之力名称及图标。该知识实际指向技能 1024，不能据此写入技能 1026。
- `skills` 以知识编号索引。`group` 和 `groupId` 来自知识分组，`direct` 标记该记录是否被技能树直接引用。`default` 为初始等级，`max` 为最高等级。`observe` 使用 CDSE 的观察记录类型，0 表示没有可用观察操作。
- `dlc` 标记 DLC 独有技能。`gates` 列出该技能的共享极意条件，顶层 `ascend` 汇总去重后的条件编号。生成器从游戏的学习途径中提取这些编号，并检查它们是否同时出现在三名角色的技能树中。编辑器只接受已核实、属于 DLC 的单级条件。
- `levels` 从第一级开始。`description` 和 `descriptionEn` 分别来自简体中文和英文知识文本，包含知识链接和默认键鼠按键的替换结果。`items` 和 `requires` 分别列出首条学习途径的物品消耗及关联知识，二元组依次为编号与数量或等级。`grants` 是该级授予的技能和等级。`routes` 保留所有学习途径，含观察、物品学习和其他知识带来的解锁。`conditions` 是游戏条件编号，`requires` 包含共用条件，`unlocks` 为解锁来源。编辑技能不会扣除材料或推进任务。
- 工具通过 `KnowledgeInfo` 的图标符号查询 `StringInfo` 与 UI 图集 XML，在对应 DDS 中裁切纹理。两个目录分别引用 189 / 212 张可复用的透明 WebP，最长边 144 像素。图标路径均相对于当前模式的资源根目录。

## 重新生成 · Regeneration

在项目根目录执行下列命令，将游戏路径换成本机的安装目录。首次构建、更新游戏、安装或移除 DLC 后都应使用完整的 [prepare.ps1](../prepare.ps1)。脚本总会生成本体资源，检测到 `dlc\dlc_01\0008\0.pamt` 时还会生成一套包含 DLC 的完整目录。

Run the following command from the source root, replacing the game path with your local installation. Run it again after updates or DLC installation or removal. It builds `catalog/` for the base game and, if the DLC is installed, `expansion/catalog/` for the combined game.

~~~powershell
$game = 'D:\SteamLibrary\steamapps\common\Crimson Desert'
.\prepare.ps1 -GamePath $game
~~~

如果只修改了技能生成器，且游戏文件未变、对应目录中已存在 `knowledge.json` 和 `knowledge-en.json`，可以单独重建两套技能树。以下脚本将 `PYWEL_BASE_ONLY` 限于当前进程，并在完成后恢复原值。

For a generator-only change, rebuild the trees separately with the script below. This requires up-to-date bilingual knowledge catalogs for the same game build and restores your previous environment setting on exit.

~~~powershell
$project = 'catalog\tools-skills\SkillTree.csproj'
$root = (Get-Location).Path
$previous = $env:PYWEL_BASE_ONLY
try {
    $env:PYWEL_BASE_ONLY = '1'
    dotnet run --project $project -c Release -- $game $root
    if ($LASTEXITCODE) { throw 'Base skill tree build failed.' }
    if (Test-Path -LiteralPath (Join-Path $game 'dlc\dlc_01\0008\0.pamt') -PathType Leaf) {
        $env:PYWEL_BASE_ONLY = '0'
        dotnet run --project $project -c Release -- $game (Join-Path $root 'expansion')
        if ($LASTEXITCODE) { throw 'DLC skill tree build failed.' }
    }
} finally {
    $env:PYWEL_BASE_ONLY = $previous
}
~~~

生成器会校验角色与树的对应关系、记录边界、引导线端点、知识分组、等级上限、初始等级和逐级授予列表。解析方式参考 CDSE.Core 及 CDSE.Tools 的 SkillCatalogBuilder、KnowledgeCatalogBuilder。编译流程见[项目编译说明](../README.md#编译与发布)。
