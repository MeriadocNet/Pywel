# 技能树数据

本地目录取自 Steam 版《红色沙漠》2.07.01 主游戏。生成工具只读游戏资源、已有的中英文知识目录和随编辑器提供的 CDSE 技能定义，无须读取存档。游戏文本与图标的权利归 Pearl Abyss 所有。分享编辑器源码时请排除生成的游戏数据，由使用者从自己的安装目录提取。

## 数据范围

| 角色 | 编辑器 owner | 游戏角色编号 | 树编号 | 图上可编辑节点 | 全部技能条目 |
| --- | --- | --- | --- | --- | --- |
| 克里夫 | 0 | 1 | 50 | 47 | 106 |
| 翁卡 | 1 | 6 | 51 | 46 | 86 |
| 德米安 | 2 | 4 | 52 | 44 | 86 |

三个角色共有 137 个图上可编辑节点、2 个隐藏条目和 139 个由升级授予的关联技能，共 278 个知识编号、530 个等级。未安装扩展内容中的 33 条定义已排除。雅恩的 53 号树没有节点。

## 数据约定

- skill-tree.json 的 characters 包含角色名、角色编号 player 和各自的 nodes。节点的 id 只在该树内唯一。key 对应存档知识编号，skill 对应游戏技能编号。
- x、y、branch、color 和 guides 直接读取 SkillTreeInfo。坐标为界面绝对坐标，纵轴向下。每条引导线从 parent 节点中心开始，依次经过 points，连接到当前节点。游戏保留了一条从已删除的 850 号节点通向克里夫 1650 号节点的引导线，生成时已略过。引导线只描述布局。
- 20 号分支的冥想和钓取道具位于原点，在克里夫和翁卡的表内重复出现。编辑器按知识编号各保留一条，统一归属克里夫。冥想的图标没有对应图集区域，icon 为空。
- 克里夫 1050 号节点指向技能 1026，在当前知识表找不到匹配项。该节点保留为 key 等于 0 的展示节点，借用同名 BlackWolf 知识 40068 的法则之力名称及图标。该知识实际指向技能 1024，不可据此写入技能 1026。
- skills 以知识编号索引。group 和 groupId 来自知识分组，direct 标记该记录是否被技能树直接引用。default 为初始等级，max 为最高等级。observe 使用 CDSE 的观察记录类型，0 表示没有可用观察操作。
- levels 从第一级开始。description 与 descriptionEn 分别使用简体中文和英文知识文本，替换知识链接与游戏默认键鼠按键。items 和 requires 分别列出首条学习途径的物品消耗及关联知识，二元组依次为编号与数量或等级。grants 是该级授予的技能和等级。routes 保留所有学习途径，包括观察、物品学习和其他知识带来的解锁。conditions 是游戏条件编号，requires 包含共用条件，unlocks 为解锁来源。资料用于展示，不能据此自动扣除材料或改动其他任务知识。
- 图标路径从编辑器根目录算起。工具通过 KnowledgeInfo 的图标符号查询 StringInfo 与 UI 图集 XML，在对应 DDS 中裁切纹理，生成 189 个可复用的 144 像素透明 WebP。所有图上节点都有图标。

## 重新生成

首次构建请按[项目编译说明](../README.md#编译与发布)运行 `prepare.ps1`。已有 `catalog/knowledge.json` 和 `catalog/knowledge-en.json` 时可在项目根目录单独更新双语技能树。

~~~powershell
$project = 'catalog\tools-skills\SkillTree.csproj'
dotnet run --project $project -c Release -- 'D:\SteamLibrary\steamapps\common\Crimson Desert' (Get-Location).Path
~~~

生成器检查角色与树的对应关系、记录边界、引导线端点、知识分组、等级上限、初始等级和逐级授予列表，并检查完整目录能从树节点和授予关系推导得到。解析方式参考随项目提供的 CDSE.Core 及 CDSE.Tools 的 SkillCatalogBuilder、KnowledgeCatalogBuilder。当前版本按本地基础游戏验证，更新游戏或安装扩展内容后应重新核对数据布局。
