# PYWEL:Crimson Desert Save Editor&Graphics Tuning&Mod Management Toolbox<br>
存档修改·帧数优化·Mod管理工具箱

**Pywel 1.6.0-pre-release-1  ·  Windows x64  ·  English / 简体中文**

> [!WARNING]
> **Mod manager unfinished · Preview only / MOD 管理器尚未完成，仅供测试**<br>
> Stable 1.6.0 is planned after Pywel receives its Nexus SSO slug and the official sign-in flow has been integrated and tested.<br>
> 计划在向 Nexus 申请并取得 Pywel 的 SSO slug、接入并验证官方登录授权后发布 1.6.0 正式版。

Try a different loadout in a new slot, trace a route through the fog or use a backup to investigate a missing item. To tune performance, compare a suggested graphics profile with your current settings before applying it. Pywel supports the base game and Charting the Unknown. Save editing, backup recovery and local mod management work offline.

想试一套新装备，又想保留原来的进度？可以先另存一个槽位，在新档上试穿装备或沿路揭开迷雾。物品不见时，可用备份核对差额。想提高帧率时，可以先比较画质方案。Pywel 支持游戏本体与「未知征途」两种模式。存档编辑、备份恢复和本地 MOD 管理均可离线使用。

[Source / 项目源码](https://github.com/MeriadocNet/Pywel/tree/v1.6.0-pre-release-1) · [Release notes / 更新说明](https://github.com/MeriadocNet/Pywel/releases/tag/v1.6.0-pre-release-1)

<a name="section-index"></a>

**25 features / 25 个功能主题**　·　**41 screenshot pairs / 41 组中英文截图**

1. [Saves and backups / 槽位与备份](#section-1)
2. [World and progression / 地图与进度](#section-2)
3. [Inventory and companions / 物品与伙伴](#section-3)
4. [Friendship, skills and research / 好感度、技能与研究](#section-4)
5. [Territory, housing and save fields / 领地、家园与存档字段](#section-5)
6. [Graphics tuning / 帧率与画质](#section-6)
7. [Mod manager preview / MOD 管理器预览](#section-7)

## Getting started / 开始使用

Extract the full Windows x64 package to a writable folder outside the game directory and run CrimsonDesertEditor.exe. Keep your old backups folder when upgrading. Pywel needs the .NET 10 Desktop Runtime x64 and Microsoft Edge WebView2 Runtime. Pywel checks running processes, Windows installation records, Steam libraries and Epic manifests. If it finds several game folders, choose the one you play. No save is required to open Backups, Graphics or Mods.

将 Windows x64 版完整解压到游戏目录以外的可写文件夹，运行 CrimsonDesertEditor.exe。升级时保留旧版的 backups 文件夹及其子目录。运行需要 .NET 10 桌面运行时 x64 和 Microsoft Edge WebView2 运行时。编辑器会检查运行中的游戏、Windows 安装记录、Steam 库和 Epic 清单。找到多个游戏目录时，请选择实际游玩的那一份。无需读档即可使用备份列表、游戏优化和 MOD 管理器。

> **Before saving / 写档前须知**<br>
> Close the game and let cloud sync finish before writing saves. Keep a separate backup and test your first changes in an empty manual slot. Pywel recognizes SAVE v1 and v2. Only SAVE v2 supports writing and export. Tests used save copies including 2.07.03. In-game loading and native DLC progression still need verification.<br>
> 写档前请退出游戏，等云同步结束，另留一份独立备份。第一次修改建议先用空闲手动槽。编辑器可识别 SAVE v1、v2，仅支持写入和导出 SAVE v2。已在包括 2.07.03 在内的存档副本上测试，尚未验证游戏内读档及原生 DLC 进度档。

**Screenshots / 截图说明**<br>
These screenshots show the English and Simplified Chinese interfaces of 1.6.0-pre-release-1. The slot picker, backup list, recovery comparison and mod manager use sample data. Graphics examples use simulated hardware.<br>
截图来自 1.6.0-pre-release-1 的中英文界面。槽位选择、备份列表、物品找回和 MOD 页面使用演示数据，画质示例使用虚拟配置。<br>
Select either image for the original size. Click the expandable sections for more examples.<br>
点击任一截图可查看原图，展开图组可查看同一功能的更多示例。

<a name="section-1"></a>

## Saves and backups / 槽位与备份

<a name="saves"></a>

### 01  Keep the original slot / 保留原档，另存到新槽位

Press Ctrl+O to open the slot picker. Pywel separates autosaves from manual saves and lets you switch profiles. To try a different quest route, use Save to New Slot (Ctrl+Shift+S). Choose an empty manual slot on the same account and continue editing the new copy. The original slot stays intact.

Ctrl+S updates the current slot and normally keeps the name and time shown in the game’s Load menu. You can change that timestamp separately without advancing the world clock. Export creates an independent copy outside the game’s slot list.

按 Ctrl+O 打开槽位选择器，可切换账号，并分开查看自动存档和手动存档。想试另一条任务路线时，用「保存至新槽位」（Ctrl+Shift+S）选择同一账号下的空闲手动槽。保存成功后，编辑器切换到新档，原档保持不变。

Ctrl+S 写入当前槽位，默认保留游戏读档列表里的名称和时间。可以单独调整列表时间，世界时间不会跟着改变。「导出副本」适合在其他目录留档，导出的文件不会自动出现在游戏读档列表。

| English | 简体中文 |
| :-- | :-- |
| [![Save from Manual Save 01 to an empty Manual Save 04 · Demo slots](images/slots-en.png)](images/slots-en.png) | [![将手动存档 01 另存到空闲的手动存档 04 · 示例槽位](images/slots-zh.png)](images/slots-zh.png) |
| Save from Manual Save 01 to an empty Manual Save 04 · Demo slots | 将手动存档 01 另存到空闲的手动存档 04 · 示例槽位 |

<a name="backups"></a>

### 02  Find the backup made before a change / 按时间找回修改前的备份

Open Backups without loading a save. Filter automatic editor backups, Reward Guard copies and older snapshots by profile, slot, date or title. Compare Saved in game with Backup created to pick the right version, even when several copies have the same game timestamp.

Restore to the original slot or choose a different one. Before replacing an occupied slot, Pywel backs up its current pair. It checks save.save and lobby.save for mismatches after interrupted writes. A backup with no known profile can only go to an empty manual slot after you select the account.

If you add or recover an edition reward, Pywel can offer to install the optional Reward Guard plug-in. It makes a copy of a marked slot when the game starts and both files match. It cannot grant ownership. The game may still hide or remove rewards your edition does not support.

无需先读档，直接打开「备份列表」。按账号、槽位、日期或标题筛选编辑器自动备份、特典保护副本和旧版备份。多份副本的游戏时间相同时，再看「备份创建时间」，就能找到某次修改前的那一份。

可恢复到原槽，也可另选目标。覆盖已有槽位前会先备份原来的文件对。写入中断后会检查 save.save 与 lobby.save 是否匹配。无法识别原账号的旧备份需要先选择账号，且只能恢复到空闲手动槽。

添加或找回特典物品后，若未安装「特典保护」，编辑器会询问是否安装。插件在游戏启动时核对已标记槽位的两个文件，匹配后才留存副本。插件仅用于备份，无法授予特典使用权。游戏仍可能隐藏或移除当前版本不支持的物品。

| English | 简体中文 |
| :-- | :-- |
| [![The same backup has two different timestamps · Demo profile](images/backups-en.png)](images/backups-en.png) | [![对照同一份备份的两个时间 · 示例账号](images/backups-zh.png)](images/backups-zh.png) |
| The same backup has two different timestamps · Demo profile | 对照同一份备份的两个时间 · 示例账号 |

<details>
<summary>More screenshots / 更多截图（+1）</summary>

| English | 简体中文 |
| :-- | :-- |
| [![Choose an empty manual slot or review an existing destination · Demo profile](images/destinations-en.png)](images/destinations-en.png) | [![选择空闲手动槽，或查看已有目标槽位 · 示例账号](images/destinations-zh.png)](images/destinations-zh.png) |
| Choose an empty manual slot or review an existing destination · Demo profile | 选择空闲手动槽，或查看已有目标槽位 · 示例账号 |

</details>

<a name="history"></a>

### 03  Undo one step without losing later edits / 只撤掉中间的一步

Open History and disable one entry. Pywel replays the rest in their original order. Here, the inventory changed from 240 to 224 slots, the world clock advanced six hours, then the inventory grew to 232. Disabling the time change keeps both capacity edits and leaves 232 slots.

Restore the entry to include it again, or use Ctrl+Z and Ctrl+Y for the most recent change. If a later edit depends on a removed item, Pywel keeps the current state so you can resolve the dependency first.

在底部「操作记录」中取消任意一条，编辑器会按原顺序重新应用其他操作。图中先把背包从 240 格改为 224 格，再推进 6 小时，最后扩为 232 格。只取消中间的时间调整，两次容量修改仍然生效，背包保持 232 格。

点击「恢复」可以重新启用这一条。最近一步也可用 Ctrl+Z 撤销、Ctrl+Y 重做。如果后续操作依赖被取消的物品，编辑器会保留当前状态，便于先处理依赖项。

| English | 简体中文 |
| :-- | :-- |
| [![Two capacity changes remain active. The six-hour time change is disabled.](images/history-edits-en.png)](images/history-edits-en.png) | [![两次容量调整仍启用，推进 6 小时的记录已取消](images/history-edits-zh.png)](images/history-edits-zh.png) |
| Two capacity changes remain active. The six-hour time change is disabled. | 两次容量调整仍启用，推进 6 小时的记录已取消 |

[Back to contents / 返回目录](#section-index)

<a name="section-2"></a>

## World and progression / 地图与进度

<a name="map"></a>

### 04  Find a boss or plan a route / 寻找首领，规划路线

Search the map by name, resource or ID. Use the minimap to jump across Pywel, zoom into a cluster and filter by discovery status. First encounters and boss rematches have separate layers. The red arrow marks the player and the flag marks the destination.

Choose a point on land or edit X and Z to calculate ground height Y. Preview before moving. Terrain height cannot reliably locate bridge decks, upper floors or caves. Area controls offer 50, 100, 250 and 500 m radii. Enable, disable or invert Abyss Nexuses and Abyss Cressets independently of the fog. Activating a Cresset also completes its linked challenge. Use Complete waypoints to check older edits for missing records.

用地点名、资源名或编号搜索，在缩略图上快速移动，放大聚合标记，再按发现状态筛选。首领初次遭遇和复战点各有独立图层。红箭头表示玩家，旗帜表示目的地。

点击陆地或修改 X、Z 坐标，编辑器会按地形计算高度 Y。移动前先预览，桥面、楼层和洞穴可能与地形高度不同。范围模式可选 50、100、250 或 500 米，单独对阿比斯痕迹和阿比斯标石执行启用、禁用或反选，不改变迷雾。激活标石还会完成对应挑战。可用「补全传送点」检查旧档中缺失的关联记录。

| English | 简体中文 |
| :-- | :-- |
| [![Player coordinates and a 500 m selection](images/focusarea-en.png)](images/focusarea-en.png) | [![玩家坐标与 500 米范围选区](images/focusarea-zh.png)](images/focusarea-zh.png) |
| Player coordinates and a 500 m selection | 玩家坐标与 500 米范围选区 |

<details>
<summary>More screenshots / 更多截图（+1）</summary>

| English | 简体中文 |
| :-- | :-- |
| [![Separate layers for waypoints, bosses and rematches](images/overview-en.png)](images/overview-en.png) | [![独立切换传送点、地图首领和复战图层](images/overview-zh.png)](images/overview-zh.png) |
| Separate layers for waypoints, bosses and rematches | 独立切换传送点、地图首领和复战图层 |

</details>

<a name="fog"></a>

### 05  Edit map fog with a brush or SVG / 用画笔或 SVG 蒙版绘制迷雾

Switch between Cover, Shadow and Off to change how fog looks. Cover uses opaque gray and leaves markers visible. In Edit fog, Remove reveals terrain, Add hides it and Invert flips the selected cells. Set a brush radius from 10 to 1,000 m and optionally activate the chosen waypoint types along a stroke.

Import a solid monochrome SVG with a viewBox, up to 6 MiB per file. Move, resize and rotate each layer. Combine layers with Union, Subtract, Intersect or Exclude overlap. Compare with Original before applying. Each stroke counts once. Each merge records the masks at their final size and position.

「覆盖」「阴影」「不显示」只改变迷雾的显示效果。覆盖模式用不透明灰色遮住迷雾区域，地图点位仍然可见。进入「迷雾编辑」，用删除揭开地图，用添加恢复迷雾，或反相选区。画笔半径可设为 10 至 1,000 米，也可勾选「激活沿途传送点」并指定类型。

导入带 viewBox 的单色实心 SVG，每个文件不超过 6 MiB。图层可移动、缩放、旋转，并按并集、减去、交集或排除重叠组合。应用前可对照原图。一笔计一次操作，每次合并按蒙版最终位置和尺寸记录一次。

| English | 简体中文 |
| :-- | :-- |
| [![The included compass SVG positioned over the map](images/compass-en.png)](images/compass-en.png) | [![将随附的罗盘 SVG 放到地图上](images/compass-zh.png)](images/compass-zh.png) |
| The included compass SVG positioned over the map | 将随附的罗盘 SVG 放到地图上 |

<details>
<summary>More screenshots / 更多截图（+2）</summary>

| English | 简体中文 |
| :-- | :-- |
| [![Choose which waypoint types a stroke should activate](images/brush-en.png)](images/brush-en.png) | [![选择画笔沿途要激活的传送点类型](images/brush-zh.png)](images/brush-zh.png) |
| Choose which waypoint types a stroke should activate | 选择画笔沿途要激活的传送点类型 |

| English | 简体中文 |
| :-- | :-- |
| [![Subtracting a diamond from a circle](images/combined-en.png)](images/combined-en.png) | [![用圆形减去菱形，得到镂空选区](images/combined-zh.png)](images/combined-zh.png) |
| Subtracting a diamond from a circle | 用圆形减去菱形，得到镂空选区 |

</details>

<a name="quests"></a>

### 06  Preview a quest chain before completing it / 连线选择任务，先预览再完成

Open Quests and select a chapter. Each dot is a quest. Right-click a dot to inspect its details and branches. Hold the left mouse button on the first dot for about 0.3 seconds, then drag to the last one in the same group. Both endpoints are included.

The preview lists affected objectives and stages. Confirm once to record the whole range as one action. For a single stuck objective, switch to List and review the checkpoint actions available for that record.

在「任务」里选择章节。每个圆点代表一项任务，右键可查看详情与分支。在起点长按鼠标左键约 0.3 秒，再拖到同组的终点，首尾两项都会纳入选择。

确认前可以核对受影响的目标和阶段。整段完成只记一次操作。如果只有某个目标卡住，可切到列表，查看该条记录可用的检查点操作。

| English | 简体中文 |
| :-- | :-- |
| [![Quest tree and objectives for the selected quest](images/journal-en.png)](images/journal-en.png) | [![任务树与当前任务的目标清单](images/journal-zh.png)](images/journal-zh.png) |
| Quest tree and objectives for the selected quest | 任务树与当前任务的目标清单 |

<a name="knowledge"></a>

### 07  Fill gaps in the knowledge journal / 按分类补齐知识图鉴

Explore 13 main categories or open the separate hidden tree. Filter for learned, unlearned or newly marked entries. Drag along one branch to preview a range, or select a category or subcategory to learn, forget or maximize its entries in one operation.

Check the scope and affected count. A category action includes its descendants, even entries hidden by a search. DLC only narrows the scope. Clear new markers separately when the knowledge itself should stay unchanged.

展开知识树的 13 个大类，也可单独查看隐藏知识。按已习得、未习得或新标记筛选，沿同一分支拖动选取一段，也可直接选中大类或子类，批量习得、遗忘或升至满级。每次确认计一次操作。

先核对路径和影响数量。分类操作会包含下级条目，即使搜索暂时隐藏了它们。「仅未知征途」会缩小批量范围。如果只想整理图鉴，可以单独清除新标记，保留原有知识。

| English | 简体中文 |
| :-- | :-- |
| [![Selected knowledge entry and batch scope](images/knowledge-en.png)](images/knowledge-en.png) | [![单条知识详情和批量修改范围](images/knowledge-zh.png)](images/knowledge-zh.png) |
| Selected knowledge entry and batch scope | 单条知识详情和批量修改范围 |

[Back to contents / 返回目录](#section-index)

<a name="section-3"></a>

## Inventory and companions / 物品与伙伴

<a name="inventory"></a>

### 08  Find an item and make room for it / 搜索物品，调整背包空间

Search by Chinese or English name, a combination of keywords, #ID, item group or an item page link. Right-click for a larger picture. Switch between Inventory, Personal Storage and the Kuku Pot to see where an item is held and which destinations will accept it.

Use Adjust capacity to preview how many slots will remain free. The base inventory has 50 slots and the maximum is 240. The lower limit accounts for occupied positions. Story, experimental and unused items may be searchable even when a safe edit is unavailable. Check the risk prompt before adding one.

可用中文名、英文名、组合关键词、#编号、物品组或物品详情页链接搜索。右键查看大图。切换随身背包、个人仓库和嘟嘟鸟铁锅，就能查看物品所在位置和可放入的目标。

「调整容量」会预览修改后的剩余空间。随身背包基础为 50 格，上限为 240 格，最低值会考虑现有物品和最后一个占用的位置。剧情、实验性和废案物品也可在目录中检索，添加前请查看风险提示。

| English | 简体中文 |
| :-- | :-- |
| [![Inventory grid with quantities, categories and an item preview](images/bag-en.png)](images/bag-en.png) | [![物品格、分类筛选与数量预览](images/bag-zh.png)](images/bag-zh.png) |
| Inventory grid with quantities, categories and an item preview | 物品格、分类筛选与数量预览 |

<details>
<summary>More screenshots / 更多截图（+2）</summary>

| English | 简体中文 |
| :-- | :-- |
| [![208 occupied slots leave 16 free when capacity is set to 224](images/cap-preview-en.png)](images/cap-preview-en.png) | [![背包已用 208 格，预览调整到 224 格后还剩 16 格](images/cap-preview-zh.png)](images/cap-preview-zh.png) |
| 208 occupied slots leave 16 free when capacity is set to 224 | 背包已用 208 格，预览调整到 224 格后还剩 16 格 |

| English | 简体中文 |
| :-- | :-- |
| [![The Kuku Pot has its own contents and item filter](images/pot-en.png)](images/pot-en.png) | [![嘟嘟鸟铁锅有独立的物品栏与筛选条件](images/pot-zh.png)](images/pot-zh.png) |
| The Kuku Pot has its own contents and item filter | 嘟嘟鸟铁锅有独立的物品栏与筛选条件 |

</details>

<a name="storage"></a>

### 09  Transfer items and investigate losses / 调拨仓库货物，核对丢失物品

Storage places your inventory, warehouses and vehicle cargo in one view. Register a supported missing store, transfer part of a stack or load and unload a wagon or ship. Read-only locations remain visible for reference.

For missing gear, open Inventory → Recover items → Automatic. Review the current save’s history, recognized local logs and any matching backups. Check sales, crafting and ordinary use before replacing anything. Socket recovery only fills empty sockets on matching equipment. New replacements may lack the original dyes or inserted gear.

「仓储」把背包、多个仓库和载具货舱放在同一页。可登记支持的缺失仓库，按数量转移堆叠物品，或给马车、船只装卸货物。只读位置也可查看。

物品不见时，打开「背包 → 找回物品 → 自动」，对照当前存档的物品记录、可识别的本地日志和匹配的备份。先排除出售、制作和正常消耗，再决定是否补回。恢复镶嵌物只填充匹配装备的空插槽。重新创建的装备可能缺少原先的染色或镶嵌物。

| English | 简体中文 |
| :-- | :-- |
| [![Iron Ore falls from 21 to 15. Check why before restoring the difference. Sample data.](images/recovery-en.png)](images/recovery-en.png) | [![铁矿石从 21 份变为 15 份，先核对差异原因再补回。示例数据。](images/recovery-zh.png)](images/recovery-zh.png) |
| Iron Ore falls from 21 to 15. Check why before restoring the difference. Sample data. | 铁矿石从 21 份变为 15 份，先核对差异原因再补回。示例数据。 |

<details>
<summary>More screenshots / 更多截图（+2）</summary>

| English | 简体中文 |
| :-- | :-- |
| [![Select a store and a stack before choosing a transfer destination](images/freight-en.png)](images/freight-en.png) | [![选择仓库和堆叠物品，再指定转移目标](images/freight-zh.png)](images/freight-zh.png) |
| Select a store and a stack before choosing a transfer destination | 选择仓库和堆叠物品，再指定转移目标 |

| English | 简体中文 |
| :-- | :-- |
| [![Personal storage with a searchable item grid](images/warehouse-en.png)](images/warehouse-en.png) | [![个人仓库的物品网格与搜索栏](images/warehouse-zh.png)](images/warehouse-zh.png) |
| Personal storage with a searchable item grid | 个人仓库的物品网格与搜索栏 |

</details>

<a name="equipment"></a>

### 10  Customize gear and inspect NPC outfits / 定制装备，查找 NPC 服装

Edit supported weapons and armor in place or set their properties when adding them. Preview the refinement level, durability, sharpness, lock state and compatible Abyss Gear. Socket and refinement limits depend on the item.

The NPC outfits tab separates recorded clothing from shared visual parts and other gear. Search witches, bosses or story characters by name or ID. Some NPCs have no wearable item for their appearance. Cross-character equipment uses matching slots and can cause missing models or animation problems. Test it in a new slot.

可直接编辑已有的武器和盔甲，也能在添加时设置属性。预览强化等级、耐久度、锋利度、锁定状态和可用的阿比斯齿轮。强化上限与插槽数量按每件物品分别检查。

「NPC 服装」区分已记录的服装、共用外观部件和其他装备。可按名称或编号查找女巫、首领和剧情人物。部分 NPC 的外观没有对应的可穿戴物品。跨角色穿戴时需要匹配装备部位，可能出现模型缺失或动作异常，建议另开槽位测试。

| English | 简体中文 |
| :-- | :-- |
| [![Refinement, durability and three Abyss Gear sockets](images/gear-en.png)](images/gear-en.png) | [![强化、耐久度和三个阿比斯齿轮插槽](images/gear-zh.png)](images/gear-zh.png) |
| Refinement, durability and three Abyss Gear sockets | 强化、耐久度和三个阿比斯齿轮插槽 |

<details>
<summary>More screenshots / 更多截图（+1）</summary>

| English | 简体中文 |
| :-- | :-- |
| [![Separate shared visual parts from actual gear in the Witches category](images/outfits-en.png)](images/outfits-en.png) | [![在女巫分类中区分共用外观部件与装备](images/outfits-zh.png)](images/outfits-zh.png) |
| Separate shared visual parts from actual gear in the Witches category | 在女巫分类中区分共用外观部件与装备 |

</details>

<a name="party"></a>

### 11  Equip companions and manage vehicles / 管理坐骑、宠物、佣兵与载具

Switch between heroes, mounts, pets, mercenaries, wagons and ships. Add or remove eligible companions and vehicles, edit their supported attributes and change their equipment. When a mount or pet changes growth level, review the skills gained or lost together. Species passives remain read-only.

Edit a mercenary’s name, level, XP, skill points, HP and MP. Check work skills or copy a hero’s outfit and dyes to an eligible combat mercenary. Vehicles have individual parts and cargo. Check the removal preview for equipment returning to the bag. The editor may block removal of summoned companions, quest targets or vehicles carrying cargo. Golden Star appears under Experimental mounts where available.

在角色、坐骑、宠物、佣兵、马车和船只之间切换。可添加或移除符合条件的伙伴和载具，修改支持的属性与装备。调整坐骑或宠物的成长等级时，可先看同级有哪些技能会一起解锁或失去。种族固有被动仅供查看。

佣兵可修改姓名、等级、经验、技能点、生命值与 MP，查看工作技能。部分战斗佣兵还可套用玩家的装备外观和染色。载具可更换部件并管理货舱。删除前先核对有哪些装备会退回背包。召唤中、关联任务或载货的个体可能受到保护。符合条件时，可在「实验性坐骑」中找到黄金之星。

| English | 简体中文 |
| :-- | :-- |
| [![Hero equipment, companion roster and compatible items](images/loadout-en.png)](images/loadout-en.png) | [![角色装备、伙伴名册与可替换物品](images/loadout-zh.png)](images/loadout-zh.png) |
| Hero equipment, companion roster and compatible items | 角色装备、伙伴名册与可替换物品 |

<details>
<summary>More screenshots / 更多截图（+2）</summary>

| English | 简体中文 |
| :-- | :-- |
| [![Growth levels, linked skills and mount equipment](images/mount-en.png)](images/mount-en.png) | [![坐骑成长等级、关联技能和马具](images/mount-zh.png)](images/mount-zh.png) |
| Growth levels, linked skills and mount equipment | 坐骑成长等级、关联技能和马具 |

| English | 简体中文 |
| :-- | :-- |
| [![Golden Star in the experimental mount list](images/experimental-en.png)](images/experimental-en.png) | [![实验性坐骑列表中的黄金之星](images/experimental-zh.png)](images/experimental-zh.png) |
| Golden Star in the experimental mount list | 实验性坐骑列表中的黄金之星 |

</details>

[Back to contents / 返回目录](#section-index)

<a name="section-4"></a>

## Friendship, skills and research / 好感度、技能与研究

<a name="friendship"></a>

### 12  Manage friendship, daily interactions and journal entries / 修改好感度、每日互动与生活记录

In Life & Journal → Friendship & bonds, filter by witches, bosses, story characters, Greymanes and other groups. The catalog contains 4,566 base-game templates and 4,720 in DLC mode. Use Editable now to distinguish records available in your save.

Set friendship between 0 and 100, reset individual daily counters or replace an existing knowledge-sharing topic. If an ordinary NPC has not appeared yet, store a local preset. When that NPC appears, reopen the save and apply the preset to the correct instance.

Life & Journal also covers character HP and MP, equipment dyes, fishing records, tutorials, collections, camp ponds and insect storage. Open a recipe in the crafting manual to supply its missing materials. Creating a first fishing or dye record is experimental and limited to supported 2.07 saves.

在「生活与图鉴 → 好感度与羁绊」中按女巫、首领、剧情人物、灰鬃与佣兵等分类查找。本体目录有 4,566 个人物模板，DLC 模式下共有 4,720 个。选择「可直接编辑」即可筛出当前存档可用的记录。

好感度可设为 0 到 100。可以单独重置每日互动次数，或替换现有的知识分享话题。普通 NPC 还没出现时，先保存本地预设。等人物出现后重新读档，再把预设应用到对应个体。

「生活与图鉴」也可编辑角色生命值与 MP、装备染色、钓鱼纪录、教学提示、收藏、营地池塘和昆虫箱。打开制作手册中的配方，可以按差额补齐缺少的材料。首次建立钓鱼或染色记录属实验功能，仅对支持的 2.07 存档开放。

| English | 简体中文 |
| :-- | :-- |
| [![The Witches filter shows individual friendship values](images/npc-en.png)](images/npc-en.png) | [![按女巫分类查看每位 NPC 的好感度](images/npc-zh.png)](images/npc-zh.png) |
| The Witches filter shows individual friendship values | 按女巫分类查看每位 NPC 的好感度 |

<a name="skills"></a>

### 13  Plan each character’s skills / 分角色调整技能树

Switch between Kliff, Oongka and Damiane. Zoom the tree and select a node to read its effects, available ranks and links to other skills. The editor flags records shared between characters.

Max all and Reset skills work on the selected character. Each batch counts as one action. Reset keeps default abilities, required linked skills and ranks earned through observation or the story. It does not refund materials. Skill edits do not advance the story or unlock a playable character.

切换克里夫、翁卡和德米安，缩放技能树，选中节点查看效果、可用等级和关联技能。角色之间共用的记录会有提示。

「全部满级」和「重置技能」按当前角色执行，每次批量修改只记一步。重置会保留默认能力、观察或剧情获得的基础等级及必要关联技能，不退还材料。调整技能不会推进剧情，也不会解锁其他可操作角色。

| English | 简体中文 |
| :-- | :-- |
| [![A selected skill with its rank and effects](images/skills-en.png)](images/skills-en.png) | [![选中技能后查看等级与效果](images/skills-zh.png)](images/skills-zh.png) |
| A selected skill with its rank and effects | 选中技能后查看等级与效果 |

<a name="research"></a>

### 14  Follow a research path from the Kuku Pot / 从嘟嘟鸟铁锅开始，沿研究树习得配方

Research covers 44 projects at six institutes and 31 Kuku entries. Select an institute project to see requirements and related clues. Complete a prerequisite chain, include clues if needed or reset a branch while keeping location knowledge.

In Kuku Series, start at the Kuku Pot, open Kuku Pack and select Kuku Rocket Pack. Inspect the ingredients and crafting location, then learn just that entry or its full path. Learning a recipe leaves the ingredients and finished item counts unchanged.

「研究树」包含 6 所研究机构的 44 个项目和 31 个嘟嘟鸟系列条目。选中研究项目后可查看前置条件与相关线索，沿路径补齐前置研究，也可重置分支并保留地点知识。

例如从「嘟嘟鸟铁锅」展开「嘟嘟鸟背囊」分支，选中「嘟嘟鸟火箭背囊」，先查看材料与制作地点，再决定只习得这一项还是补齐整条路径。习得配方不会消耗材料，也不会直接把成品放进背包。

| English | 简体中文 |
| :-- | :-- |
| [![The path from Kuku Pot to Kuku Rocket Pack](images/rocket-en.png)](images/rocket-en.png) | [![从嘟嘟鸟铁锅到嘟嘟鸟火箭背囊的习得路径](images/rocket-zh.png)](images/rocket-zh.png) |
| The path from Kuku Pot to Kuku Rocket Pack | 从嘟嘟鸟铁锅到嘟嘟鸟火箭背囊的习得路径 |

<details>
<summary>More screenshots / 更多截图（+1）</summary>

| English | 简体中文 |
| :-- | :-- |
| [![An institute project and its prerequisites](images/research-en.png)](images/research-en.png) | [![研究院项目及其前置条件](images/research-zh.png)](images/research-zh.png) |
| An institute project and its prerequisites | 研究院项目及其前置条件 |

</details>

[Back to contents / 返回目录](#section-index)

<a name="section-5"></a>

## Territory, housing and save fields / 领地、家园与存档字段

<a name="territory"></a>

### 15  Manage regions and occupied sites / 调整领地状态与据点占领

Check contribution, regional levels, experience and available points for the Greymanes and individual regions. Set a bounty or clear a wanted status in one region. Camp controls cover supplies and existing upgrades for the farm, ranch, pond and insect storage.

In Ruins & buildings, search by name or ID to discover a location. In Occupation, inspect eligible sites, locate them on the map and mark them occupied or liberated. These changes can interact with quests, so test the result in a separate slot.

查看灰鬃及各地区的贡献度、等级、经验和可用点数。可单独设置一个地区的赏金或清除通缉。营地页面可调整物资，以及农场、牧场、池塘和昆虫箱的现有扩建记录。

在「遗迹与建筑」中按名称或编号查找地点并标记为已发现。在「敌对占领」中查看支持的据点，定位到地图，再设为占领或解除占领。涉及剧情的地点建议先另存新槽，再进游戏核对。

| English | 简体中文 |
| :-- | :-- |
| [![Filter occupied sites and jump to their map positions](images/occupation-en.png)](images/occupation-en.png) | [![筛选被占领的据点并查看地图位置](images/occupation-zh.png)](images/occupation-zh.png) |
| Filter occupied sites and jump to their map positions | 筛选被占领的据点并查看地图位置 |

<details>
<summary>More screenshots / 更多截图（+2）</summary>

| English | 简体中文 |
| :-- | :-- |
| [![Camp supplies and expansion records](images/camp-en.png)](images/camp-en.png) | [![营地物资与扩建记录](images/camp-zh.png)](images/camp-zh.png) |
| Camp supplies and expansion records | 营地物资与扩建记录 |

| English | 简体中文 |
| :-- | :-- |
| [![Regional contribution, experience and available points](images/realm-en.png)](images/realm-en.png) | [![分地区查看贡献度、经验和可用点数](images/realm-zh.png)](images/realm-zh.png) |
| Regional contribution, experience and available points | 分地区查看贡献度、经验和可用点数 |

</details>

<a name="trading"></a>

### 16  Review Royal Trading and estates / 调整王室贸易与名下产业

Review each trading post’s unlock condition, selected goods and remaining quota. For supported posts in Hernand, Demeniss, Varnia and Delesyia, choose a product, change the quota and open or close trading. Scripted orders keep their quest links. The game can recalculate availability at the next refresh.

In Estates & renown, adjust progress, visitor counts and renown for an active business. You can also change supported livestock slots. Store furniture before changing a home layout.

在王室贸易卡片上核对解锁条件、供货商品和剩余额度。四个地区支持选择商品、调整额度和开关贸易状态。剧情订单保留任务关联，游戏可能在下一轮刷新时重新计算开放状态。

在「产业与知名度」中可查看并调整经营中的产业进度、访客数和知名度，也可修改支持的额外牲畜栏位。更改住宅布局前，建议先收起家具。

| English | 简体中文 |
| :-- | :-- |
| [![Compare goods and remaining quotas across four trading posts](images/royal-en.png)](images/royal-en.png) | [![对比四个贸易点的商品与剩余额度](images/royal-zh.png)](images/royal-zh.png) |
| Compare goods and remaining quotas across four trading posts | 对比四个贸易点的商品与剩余额度 |

<a name="housing"></a>

### 17  Furnish a home and explore DLC records / 布置住宅，管理「未知征途」进度

In Housing, select a plot and an object. Use the plan view to move furniture, adjust height and set rotation. On supported DLC free-build plots, activate the plot, place or duplicate decorations, draw paths and change room or wall finishes. Export layouts to reuse them later.

Switch between base game and Charting the Unknown to change the available catalogs. DLC mode adds sea regions, ships, items, crafting manuals, knowledge, house plots and collection records. Switching modes reopens the save and clears the current session history. It does not grant DLC ownership.

在「自建房」中选择地块和物件，通过平面图移动家具、调整高度与朝向。支持自由建造的 DLC 地块还可激活地块、添加或复制装饰、铺设道路、调整房间和墙面装修。可以导出布局，之后再导入复用。

在本体与「未知征途」之间切换时，可用目录会随模式变化。DLC 模式增加海域、船只、物品、制作手册、知识、住宅地块和收藏记录。切换会重新打开存档并清空本次操作记录，不会授予 DLC 使用权。

| English | 简体中文 |
| :-- | :-- |
| [![Select furniture on the floor plan and edit its position](images/homes-en.png)](images/homes-en.png) | [![在平面图中选中家具并调整位置](images/homes-zh.png)](images/homes-zh.png) |
| Select furniture on the floor plan and edit its position | 在平面图中选中家具并调整位置 |

<details>
<summary>More screenshots / 更多截图（+1）</summary>

| English | 简体中文 |
| :-- | :-- |
| [![Available plots and other Charting the Unknown records](images/dlcprogress-en.png)](images/dlcprogress-en.png) | [![「未知征途」的地块与其他进度记录](images/dlcprogress-zh.png)](images/dlcprogress-zh.png) |
| Available plots and other Charting the Unknown records | 「未知征途」的地块与其他进度记录 |

</details>

<a name="fields"></a>

### 18  Inspect the two files in a save / 查看存档字段与调整世界时间

All Fields lets advanced users explore the structure of save.save and lobby.save. Search by field name or type, then navigate blocks, objects, lists and arrays. Supported values include numbers, vectors, text, booleans and hex data.

Before allowing JSON edits, Pywel checks that it can recreate the original bytes. A structurally valid change can still break game logic. Work on a copy. To advance the world clock by 1–720 whole hours, use the dedicated control instead of editing the Load menu timestamp.

「全部字段」适合熟悉存档结构的玩家。可在 save.save 与 lobby.save 间切换，按字段名或类型检索，逐层展开数据块、对象、列表和数组，查看并编辑支持的数值、向量、文本、布尔值与十六进制数据。

开放 JSON 编辑前，程序会先检查是否能原样重建所选结构的字节。结构正确仍可能影响游戏逻辑，请在副本上操作。如果只想推进游戏时间，可用专用功能增加 1 至 720 个整小时。游戏读档列表的时间戳可另外调整。

| English | 简体中文 |
| :-- | :-- |
| [![Main and lobby files have separate structure views](images/fields-en.png)](images/fields-en.png) | [![主存档与配套文件分别查看结构](images/fields-zh.png)](images/fields-zh.png) |
| Main and lobby files have separate structure views | 主存档与配套文件分别查看结构 |

[Back to contents / 返回目录](#section-index)

<a name="section-6"></a>

## Graphics tuning / 帧率与画质

<a name="graphics"></a>

### 19  Compare settings before applying them / 先对比画质，再决定是否应用

Open Graphics without loading a save. Choose Performance, Balanced or Quality. Pywel uses the selected GPU, CPU, system memory, dedicated VRAM, resolution and DLSS capabilities to estimate a target. Auto shows the estimate even if you select a manual target.

Compare textures, shadows, ray tracing, upscaling and frame generation with the current settings. CPU-Z and 3DMark are optional. You can use offline estimates or opt into public reference scores matched locally. After confirmation, Optimize backs up the graphics file and applies the profile without installing plug-ins or changing the system display resolution.

不读档也能打开「游戏优化」。选择流畅优先、均衡或画质优先，编辑器会结合所选显卡、CPU、内存、独立显存、分辨率和 DLSS 支持情况进行估算。即使手动指定目标，「自动」旁也会保留预估帧率。

可逐项对比纹理、阴影、光线追踪、超分辨率和帧生成。无需安装 CPU-Z 或 3DMark。可离线估算，也可主动开启联网查分，在本机匹配公开参考成绩。确认后先备份画质文件，再应用方案。一键优化不会安装插件，也不会改变系统显示分辨率。

| English | 简体中文 |
| :-- | :-- |
| [![Simulated RTX 4070 at 2560 × 1440. Auto estimates 90 FPS.](images/graphics-en.png)](images/graphics-en.png) | [![虚拟 RTX 4070，分辨率 2560 × 1440，自动模式预估 90 FPS](images/graphics-zh.png)](images/graphics-zh.png) |
| Simulated RTX 4070 at 2560 × 1440. Auto estimates 90 FPS. | 虚拟 RTX 4070，分辨率 2560 × 1440，自动模式预估 90 FPS |

<a name="limits"></a>

### 20  See why a target may be out of reach / 定位帧率瓶颈，预览替代方案

In the example, a simulated RTX 4070 is asked to deliver 120 FPS at 3840 × 2160. Pywel flags a GPU limit and offers 90 FPS at the same resolution. Other systems may be limited by CPU performance, VRAM or system RAM. Actual frame rates vary with the scene and hardware.

Preview alternative recalculates the recommendation without writing it. You can restore the entire settings file from a backup. The optional third-party DLSS 5 installation has a separate confirmation and is never part of one-click optimization.

图中给虚拟 RTX 4070 设置了 3840 × 2160、120 FPS 的目标。程序提示显卡性能不足，并建议在相同分辨率下预览 90 FPS 档位。其他配置还可能受到 CPU、显存或系统内存限制。这里显示的是模型估算，实际帧率以游戏表现为准。

点击「预览建议档位」只会重新计算，不会写入设置。应用后仍可从备份恢复整份画质文件。第三方 DLSS 5 组件需要单独确认安装，一键优化不会触发安装。

| English | 简体中文 |
| :-- | :-- |
| [![The 4K 120 FPS target triggers a GPU warning and a lower suggestion](images/limits-en.png)](images/limits-en.png) | [![4K 120 FPS 目标触发显卡不足提示和备选档位](images/limits-zh.png)](images/limits-zh.png) |
| The 4K 120 FPS target triggers a GPU warning and a lower suggestion | 4K 120 FPS 目标触发显卡不足提示和备选档位 |

[Back to contents / 返回目录](#section-index)

<a name="section-7"></a>

## Mod manager preview / MOD 管理器预览

> **Mod manager unfinished · Preview only / MOD 管理器尚未完成，仅供测试**<br>
> Stable 1.6.0 is planned after Pywel receives its Nexus SSO slug and the official sign-in flow has been integrated and tested.<br>
> 计划在向 Nexus 申请并取得 Pywel 的 SSO slug、接入并验证官方登录授权后发布 1.6.0 正式版。

<a name="localmods"></a>

### 21  Identify renamed mods and preview an install / 匹配改名的 MOD，预览安装文件

Open Mods → Installed to scan the game’s ASI folders and Definitive Mod Manager (DMM) library. Pywel uses DMM registration names, Nexus IDs and matching file contents to identify renamed copies. If different authors use the same title, review the candidates before linking. You can also enter a Nexus ID directly.

Close the game and DMM before deploying files. Inspect the proposed destinations for a trusted, unencrypted ZIP, 7z or RAR archive or a single x64 ASI. Pywel can deploy a recognized ASI package directly. Enable and remount data packages in DMM after they enter its library.

打开「MOD 管理器 → 已安装」，扫描游戏的 ASI 目录和 Definitive Mod Manager（DMM）模组库。编辑器会根据 DMM 登记名、Nexus 编号和文件内容识别改名副本。遇到同名但作者不同的项目，先核对候选再关联，也可直接填写 Nexus 编号。

部署前请退出游戏并关闭 DMM。选择来源可信、未加密的 ZIP、7z、RAR 压缩包或单个 x64 ASI，先查看文件将写入哪些目录。编辑器可直接部署识别出的 ASI 包。DMM 数据包放入模组库后，仍需在 DMM 中启用并重新挂载。

| English | 简体中文 |
| :-- | :-- |
| [![Check the loader, linked mods and possible conflicts · Sample library](images/installed-en.png)](images/installed-en.png) | [![核对加载器、已关联的 MOD 与潜在冲突 · 示例模组库](images/installed-zh.png)](images/installed-zh.png) |
| Check the loader, linked mods and possible conflicts · Sample library | 核对加载器、已关联的 MOD 与潜在冲突 · 示例模组库 |

<a name="catalog"></a>

### 22  Browse Nexus and choose a specific file / 按 Nexus 分类浏览，选择文件与版本

After connecting, browse by category and sort either way by downloads, endorsements or update date. Search by ID, link or at least two characters. Keyword results can be sorted by overall score, relevance or downloads. The right panel keeps the author, version, screenshots, statistics and description in view while you choose a file group.

Adult listings stay hidden until confirmed. An optional local 18+ preference can be reset in Settings. For English descriptions, Google Translate sends the text for translation into Simplified Chinese only when clicked. Review dependencies and file versions before downloading.

连接后，搜索栏下方会列出 MOD。按 Nexus 分类浏览时，可按下载量、点赞量或更新日期升降序排列。输入编号、链接或至少两个字符的关键词即可搜索，关键词结果支持按综合、相关性或下载量排序。选择文件组时，右侧仍显示作者、版本、截图、统计和说明。

带有成人标记的项目在确认前保持遮挡。可勾选「我已年满18岁，不再提示」，也可在管理设置中恢复提示。全英文介绍可点「Google 翻译」，点击后才会提交说明文本并译为简体中文。下载前请核对依赖和文件版本。

| English | 简体中文 |
| :-- | :-- |
| [![Search results beside the selected mod’s description · Sample data](images/nexus-en.png)](images/nexus-en.png) | [![搜索结果与所选 MOD 的详情并排显示 · 演示数据](images/nexus-zh.png)](images/nexus-zh.png) |
| Search results beside the selected mod’s description · Sample data | 搜索结果与所选 MOD 的详情并排显示 · 演示数据 |

<details>
<summary>More screenshots / 更多截图（+1）</summary>

| English | 简体中文 |
| :-- | :-- |
| [![Select a file group while keeping the description in view · Sample data](images/filepicker-en.png)](images/filepicker-en.png) | [![选择文件组时继续对照右侧介绍 · 演示数据](images/filepicker-zh.png)](images/filepicker-zh.png) |
| Select a file group while keeping the description in view · Sample data | 选择文件组时继续对照右侧介绍 · 演示数据 |

</details>

<a name="updates"></a>

### 23  Review updates and recover the previous files / 批量检查更新与还原上次部署

Select Check updates to compare linked file groups, DMM and Ultimate ASI Loader with their latest releases. Review versions and reasons for skipped entries before choosing Update all. Pywel backs up replaced files. To reverse the most recent deployment, open Mod settings → Restore last deployment. Save history and mod deployment history are separate.

Downloads depend on account and file permissions. Use an authorized NXM link when available or download on Nexus and import the file locally. For eligible Premium downloads of at least 16 MiB, the client can use up to four segments if the server supports them. Other downloads use one connection.

「检查更新」会核对已关联的文件组、DMM 主程序和 Ultimate ASI Loader。先比较版本和跳过原因，再选「一键更新」。替换前会备份原文件。若要退回上一次部署前的状态，打开「管理设置 → 还原上次部署」。部署记录与存档操作记录相互独立。

下载取决于账号与文件授权。可以使用网站签发的 NXM 链接，也可以在 Nexus 下载后从本地导入。Premium 账号下载至少 16 MiB 的文件时，若服务器支持，最多可同时传输 4 段。其他情况使用单连接。

| English | 简体中文 |
| :-- | :-- |
| [![One update available, with unlinked and conflicting entries listed separately · Sample data](images/updates-en.png)](images/updates-en.png) | [![发现一项可更新内容，单独标出未关联与冲突项 · 演示数据](images/updates-zh.png)](images/updates-zh.png) |
| One update available, with unlinked and conflicting entries listed separately · Sample data | 发现一项可更新内容，单独标出未关联与冲突项 · 演示数据 |

<a name="diagnostics"></a>

### 24  Tell a date warning from a loading error / 区分更新日期预警与实际加载错误

A mod released before your game’s last update may still work. The date badge is a reason to check. Open Diagnostics to see recent errors from DMM and ASI Loader logs. The example identifies a missing dependency for Camera.asi and lists a separate package error that could not be attributed to a mod.

Disable changes Camera.asi to Camera.asi.disabled. Enable removes the suffix. Identical DMM copies are renamed together. Remount affected data packages in DMM, launch the game again and recheck the logs. A missing log or a quiet log cannot establish compatibility.

浏览或搜索时，若 MOD 的更新日期早于本机游戏更新日，列表会提示「此mod尚未跟进更新，可能损坏或无效」。仅凭时间无法判定失效。打开「诊断」，查看近期 DMM 与 ASI Loader 日志。图中 Camera.asi 缺少依赖，另有一条无法归属到具体 MOD 的数据包错误。

点击「禁用」会将 Camera.asi 改为 Camera.asi.disabled，重新启用时移除后缀。内容相同的 DMM 副本也会一并改名。涉及数据包时请在 DMM 重新挂载，再启动游戏并重新检查日志。没有日志或没有报错都不能保证兼容。

| English | 简体中文 |
| :-- | :-- |
| [![A missing dependency and an unassigned package error · Sample logs](images/diagnostics-en.png)](images/diagnostics-en.png) | [![缺少依赖与无法归属的数据包错误 · 模拟日志](images/diagnostics-zh.png)](images/diagnostics-zh.png) |
| A missing dependency and an unassigned package error · Sample logs | 缺少依赖与无法归属的数据包错误 · 模拟日志 |

<a name="connection"></a>

### 25  Control sign-in, saved keys and proxy settings / 管理连接、密钥与内置网页代理

Local tools work without signing in. In this preview, testers can sign in on the official Nexus website in the built-in browser and paste their own Personal API Key. Pywel does not read it from the web page. Keep keys private. Remember API key is off by default. If enabled, Windows Credential Manager stores the validated key for automatic reconnection. Delete the saved key to stop reconnecting.

Web proxy applies only to the built-in sign-in and translation pages. The default follows a configured Windows proxy or uses a direct connection. Choose a direct connection or a custom HTTP, HTTPS or SOCKS5 proxy at any time. These settings leave Windows, Nexus API traffic and mod downloads unchanged.

本地功能无需登录。预发布测试时，可在内置浏览器登录 Nexus 官网，再手动粘贴本人的 Personal API Key。编辑器不会从网页读取密钥，请勿分享。「记住 API 密钥」默认关闭。勾选后，验证通过的密钥由 Windows 凭据管理器保存，下次打开管理器时自动连接。如需停止自动连接，请删除已保存的密钥。

「网页代理」只对内置登录和翻译页面生效。默认跟随已配置的 Windows 代理，无代理时直连。可切换为直连，或指定 HTTP、HTTPS、SOCKS5 代理。该设置不会修改系统代理，也不改变 Nexus API 和 MOD 下载线路。

| English | 简体中文 |
| :-- | :-- |
| [![Game and DMM locations, deployment recovery and web proxy · Demo paths](images/settings-en.png)](images/settings-en.png) | [![核对游戏与 DMM 路径、还原部署、设置网页代理 · 示例路径](images/settings-zh.png)](images/settings-zh.png) |
| Game and DMM locations, deployment recovery and web proxy · Demo paths | 核对游戏与 DMM 路径、还原部署、设置网页代理 · 示例路径 |

[Back to contents / 返回目录](#section-index)

## Credits and AI disclosure / 致谢与 AI 说明

Pywel by MeriadocNet. Save editing uses geonuz’s CDSE.Core 1.12.0 (MIT), including MPL-2.0 code by RicePaddySoftware. Interface icons by Lucide. Crimson Desert Database informed the category names. Crimson Desert and its game assets belong to Pearl Abyss.

Pywel 由 MeriadocNet 发布。存档功能使用 geonuz 的 CDSE.Core 1.12.0（MIT），其中包含 RicePaddySoftware 的 MPL-2.0 代码。界面图标来自 Lucide，分类参考 Crimson Desert Database。游戏及其资源归 Pearl Abyss 所有。

OpenAI ChatGPT generated much of Pywel’s code and interface and wrote this bilingual guide. Third-party components retain their original licences.

本项目的主要代码、界面及本页双语说明由 OpenAI ChatGPT 生成。第三方组件保留原许可。

[Source / 项目源码](https://github.com/MeriadocNet/Pywel/tree/v1.6.0-pre-release-1) · [Release notes / 更新说明](https://github.com/MeriadocNet/Pywel/releases/tag/v1.6.0-pre-release-1) · [CDSE.Core](https://github.com/geonuz/crimson-desert-save-editor/tree/4d82239e88740faf481f9e5dd9ded4aa24c6e26f) · [Licences / 许可](https://github.com/MeriadocNet/Pywel/tree/v1.6.0-pre-release-1/vendor) · [Lucide](https://lucide.dev/) · [Crimson Desert Database](https://crimsondesert.gaming.tools/)

For build instructions, see [GitHub](https://github.com/MeriadocNet/Pywel/blob/v1.6.0-pre-release-1/README.md#%E7%BC%96%E8%AF%91%E7%8E%AF%E5%A2%83).<br>
构建相关的内容详见 [GitHub](https://github.com/MeriadocNet/Pywel/blob/v1.6.0-pre-release-1/README.md#%E7%BC%96%E8%AF%91%E7%8E%AF%E5%A2%83)。
