# Pywel · 红色沙漠存档编辑器 / Crimson Desert Save Editor

**1.6.0-pre-release-1 · 预发布版 / Pre-release**　[Windows x64](https://github.com/MeriadocNet/Pywel/releases/download/v1.6.0-pre-release-1/Pywel-1.6.0-pre-release-1-win-x64.zip) · [源码 / Source](https://github.com/MeriadocNet/Pywel/releases/download/v1.6.0-pre-release-1/Pywel-1.6.0-pre-release-1-source.zip) · [更新说明 / Release notes](https://github.com/MeriadocNet/Pywel/releases/tag/v1.6.0-pre-release-1) · [SHA-256](https://github.com/MeriadocNet/Pywel/releases/download/v1.6.0-pre-release-1/SHA256SUMS.txt)

![MOD 管理器尚未完成 / Mod manager unfinished](./docs/images/mod-manager-preview.svg)

> **MOD 管理器尚未完成。** 本次预发布仅供测试。将在向 Nexus Mods 申请并取得 Pywel 的 **SSO slug**、完成官方授权接入与验证后，更新至 **1.6.0 正式版**。测试期间可使用自己的个人 API 密钥。无需账号即可编辑存档、恢复备份和管理本地 MOD。
>
> **The mod manager is unfinished.** This pre-release is for testing. We will publish **1.6.0 stable** after applying for and receiving Pywel’s **SSO slug** from Nexus Mods and verifying the official sign-in flow. Testers can use their own personal API key. Save editing, backup recovery and local mod management work without a Nexus account.

Pywel 是《红色沙漠》（Crimson Desert）的 Windows 存档编辑器，支持简体中文和英文。可以离线编辑地图、任务、物品、装备、坐骑、宠物、佣兵、马车、船只、仓库、知识、角色技能、研究项目、营地与领地，也可以查看主存档与配套文件中的底层字段。

Pywel is a Windows save editor for Crimson Desert. Edit maps, quests, inventory, equipment, mounts, pets, mercenaries, wagons, ships, storage, knowledge, skills, research, camp and territory offline. Inspect fields in both save files and switch between Simplified Chinese and English.

**English** · [Getting started](#getting-started) · [Mod manager](#mod-manager) · [Features](#features) · [Save slots](#save-slots) · [Session history](#session-history) · [SVG masks](#svg-masks) · [Backups and recovery](#backups-and-recovery)

> 游戏更新或有想要的功能可发邮件至我的邮箱admin@meriadoc.net或添加我的联系方式QQ75019915,我将第一时间拷打GPT进行更新
>
> 本项目由ChatGPT 6.3 Astra自主完成
>
> —— 项目维护者提供的署名

[MOD 管理器](#mod-管理器) · [游戏版本](#游戏版本) · [快速开始](#快速开始) · [编译环境](#编译环境) · [操作支持](#操作支持) · [矢量图兼容要求](#矢量图兼容要求) · [备份与恢复](#备份与恢复) · [测试与验证](#测试与验证) · [来源与许可](#来源与许可)

## 1.6.0-pre-release-1 · 更新内容 / What’s new

- **[备份列表](#备份与恢复)**　不打开存档也能查看自动备份、特典保护副本和旧版备份。游戏保存时间与备份创建时间分开显示。选择原槽位或同账号下的指定槽位恢复，覆盖前自动备份。写入中断后会检查两份文件是否配套，并提供恢复入口。
- **自动查找游戏目录**　首次启动时查找游戏进程、Windows 安装记录、Steam 库和 Epic 安装清单。检测到多个副本时可手动选择。搬迁游戏后可重新定位并生成本地数据。
- **[MOD 管理器](#mod-管理器) · 尚未完成**　支持从 DMM 登记名和 Nexus 编号识别改名的 MOD，预览安装、批量更新、排查加载日志和还原上次部署。禁用时添加 `.disabled` 后缀。更新日期提醒仅供参考。
- **Nexus 测试功能**　按分类浏览、搜索与排序，右侧查看介绍与图片。支持成人内容确认、英文介绍翻译、网页代理和可选的密钥保存。下载与更新取决于 Nexus 账号权限、文件授权和服务器支持。

**从 1.5.0 升级**　关闭旧版并保留原目录。完整解压 Windows 包至游戏目录以外的新文件夹。若要显示旧备份，请将原 `backups` 文件夹一并复制并保留子目录。仅需稳定版本时可继续使用 [1.5.0](https://github.com/MeriadocNet/Pywel/releases/tag/v1.5.0)。

- **[Backups](#backups-and-recovery)**　Browse automatic backups, Reward Guard copies and older snapshots without opening a save. Compare in-game save time with backup time. Restore to the original slot or a selected slot for the same account. Pywel backs up the destination first and detects mismatched pairs after interrupted writes.
- **Game detection**　Pywel checks running processes, Windows installation records, Steam libraries and Epic manifests. Choose between multiple installations or locate a moved game and rebuild its local data.
- **[Mod manager](#mod-manager) · Unfinished**　Match renamed mods using DMM registrations and Nexus IDs. Review installs and batch updates, inspect loader errors and undo the last deployment. Disabling adds a `.disabled` suffix. Update dates provide an early compatibility warning.
- **Nexus testing**　Browse categories, search, sort and preview descriptions and images. Try adult content prompts, English description translation, web proxy settings and optional key storage. Account permissions, file permissions and server support determine which downloads are available.

**Upgrading from 1.5.0**　Close Pywel, keep your old folder and extract the entire Windows archive into a new folder outside the game. Copy the old `backups` directory with its subfolders to keep previous backups visible. For the stable build, use [1.5.0](https://github.com/MeriadocNet/Pywel/releases/tag/v1.5.0).

## 1.5.0 · 上一正式版 / Previous stable release

**[下载 Windows x64 版](https://github.com/MeriadocNet/Pywel/releases/download/v1.5.0/Pywel-1.5.0-win-x64.zip)** · [完整发布说明](https://github.com/MeriadocNet/Pywel/releases/tag/v1.5.0) · [游戏优化与 DLSS 5](./docs/graphics.md)

升级前请关闭编辑器并保留旧目录。将**整个压缩包**解压到游戏目录以外的新文件夹。首次启动时等待自动查找游戏目录和生成本地数据。请先备份存档，试验新功能时使用 **保存至新槽位**。

- **任务和知识树**　右键圆点查看详情。按住左键连到同一分支的另一节点，可预览整段修改，确认后一次撤销。知识按 13 个大类展开，隐藏知识单独列出。顶部分类栏在空间不足时分两行显示。
- **生活与图鉴**　按女巫、首领、剧情人物等分类查找 NPC，逐人修改好感度、重置每日互动或调整分享话题。普通 NPC 尚未生成时可保存本地预设，出现后再应用。新增制作缺料补齐、装备染色、钓鱼纪录、营地池塘、昆虫箱和教学记录编辑。
- **物品与装备**　支持组合关键词、物品组和详情页链接搜索，修复列表没有滚动条时停止加载的问题。右键查看物品大图。新增嘟嘟鸟铁锅、NPC 服装与跨角色同部位装备选项。原只读及剧情物品需逐次确认风险。
- **地图与自建房**　首领初次遭遇和复战地点可分别定位。修正传送点写入，旧档可用「补全传送点」检查缺少的记录。支持移动家具，在 DLC 自由建造地块铺路、调整装修和导入导出布局。
- **游戏优化**　打开编辑器即可预览推荐画质。「自动」显示预估帧率，目标难以达成时列出 GPU、CPU、显存和内存限制。联网查分默认关闭。确认优化后先备份设置，不安装插件。第三方 DLSS 5 模组需要单独确认。

**实验功能**　黄金之星、跨角色装备、首次建立好感度记录和替换分享话题仍需在游戏中验证。游戏可能忽略或清除这些记录，部分修改可能影响读档。启用阿比斯标石还会完成关联挑战。

**[Download for Windows x64](https://github.com/MeriadocNet/Pywel/releases/download/v1.5.0/Pywel-1.5.0-win-x64.zip)** · [Release notes](https://github.com/MeriadocNet/Pywel/releases/tag/v1.5.0) · [Graphics and DLSS 5](./docs/graphics.md)

Close the editor and keep the old folder. Extract the **entire archive** to a new folder outside the game directory. Pywel locates the game on first launch and builds its local data. Back up your saves and use **Save to New Slot** when trying new features.

- **Quest and knowledge trees**　Right-click a node for details. Hold and drag between nodes on the same branch to preview a range and undo the confirmed batch in one step. Knowledge has 13 main categories and a separate view for hidden entries. Tabs wrap to a second row when needed.
- **Life & Journal**　Find witches, bosses, story characters and other NPCs. Edit individual friendships, reset daily interactions or change shared topics. For ordinary NPCs without a saved instance, keep a local preset and apply it after they appear. Add missing crafting ingredients and edit dyes, fishing records, the camp pond, the insect enclosure and tutorial records.
- **Inventory and gear**　Search by keywords, item group or item link. Short lists keep loading even without a scrollbar. Right-click an item to zoom in. Use the Kuku Pot, browse NPC outfits and try same-slot gear across heroes. Adding previously read-only and story items requires confirmation each time.
- **Map and homes**　Locate first encounters and boss rematches separately. Waypoint edits now fill missing records. Use **Complete waypoints** to review earlier edits. Move furniture and, on DLC free-build plots, edit paths and finishes or import and export layouts.
- **Graphics**　Preview settings without loading a save. **Auto** shows the estimated FPS target and explains GPU, CPU, VRAM or RAM limits. Online score lookup is off by default. Optimization backs up settings and installs no plug-ins. The optional third-party DLSS 5 mod requires separate confirmation.

**Experimental features**　Golden Star, cross-character equipment, first-time friendship records and topic replacements still need in-game testing. The game may discard changes or fail to load a modified slot. Activating an Abyss Cresset also completes its linked challenge.

## MOD 管理器

在启动页或顶部点 **MOD 管理器**，无需打开存档。首次运行时，编辑器会查找运行中的游戏、Windows 安装记录、Steam 自定义库、Epic 安装清单和常用安装位置，验证 `bin64\CrimsonDesert.exe` 及 `0008\0.pamt`。找到唯一有效目录时直接使用，存在多个副本时可选择。搬迁游戏后，可从左下角 **本体 / DLC → 游戏安装目录 → 自动查找** 重新定位或手动选择。切换前请先结束迷雾预览并保存或撤销修改。

1. **检查本地 MOD**　读取 `bin64`、常见 ASI 子目录和当前游戏的 DMM 模组库。若有多个 DMM，打开 **管理设置 → 指定 DMM.exe**。优先使用 DMM 的项目编号和登记名，通过内容校验识别改过文件名的 ASI 副本。点击 **匹配登记名**，或在首次检查更新时核对候选。只将登记名作为搜索词，不上传路径、日志、存档或本地文件。重名和作者不一致的项目需要手动选择。也可在条目详情中关联项目编号，清空后保存可解除关联。
2. **查找与下载**　在 **Nexus Mods** 输入关键词、编号或本游戏项目链接。连接账号后，搜索栏下自动显示 MOD 列表。选择项目后右侧显示作者、分类、预览图、下载统计和说明。点 **选文件** 在左侧列出文件组与版本。请先核对依赖。直接下载取决于账号和文件授权。若网站提供已签发的 `nxm://` 链接，可选 **NXM**。也可在网站下载后选择 **本地安装** 或 **本地替换**。
3. **安装与更新**　先退出游戏，处理 DMM 文件前也要关闭 DMM。支持未加密的 ZIP、7z、RAR 和单个 x64 ASI。单包下载上限 2 GiB，解压总量上限 4 GiB。可直接部署单个 ASI 与可识别的配套文件。DMM 数据包写入模组库，需在 DMM 中启用并重新挂载。多方案、含未知可执行文件或将覆盖原始游戏资源的包请按作者说明处理。**一键更新** 会核对已关联的文件组、DMM 主程序和 [Ultimate ASI Loader](https://github.com/ThirteenAG/Ultimate-ASI-Loader/releases)，显示要写入的文件和跳过原因。加载器压缩包会校验 SHA-256。DMM Runtime 由 DMM 挂载时维护。请仅部署可信来源的代码。
4. **诊断与禁用**　游戏日期优先使用 Steam 安装清单。MOD 优先使用已安装版本的发布日期。`≈` 表示使用本地文件时间估算。**可能损坏** 表示 MOD 日期早于游戏更新，仍需核对作者说明。**加载报错** 来自 DMM 或 ASI Loader 的近期日志。每份仅读取末尾 2 MiB，无法归属的错误单独列出。没有日志不能证明兼容。若 ASI 日志缺失，请检查加载器是否支持并启用 [DebugLog](https://github.com/ThirteenAG/Ultimate-ASI-Loader#readme)。编辑器不会自动修改日志设置。
5. **撤销部署**　禁用会将 `Example.asi` 改为 `Example.asi.disabled`，启用时移除后缀。相同内容的 DMM 副本会一起改名。数据模组改名后需要在 DMM 重新挂载。部署前先备份被替换的文件，使用 **管理设置 → 还原上次部署** 查看并确认还原。关联和备份按游戏目录保存在 `%LOCALAPPDATA%\PywelEditor\Mods`。文件发生冲突时请先手动核实。MOD 操作独立于存档的撤销历史。

**分段下载**　[Nexus Premium](https://www.nexusmods.com/premium) 账号下载至少 16 MiB 的文件时，编辑器会检测服务器能否稳定分段传输。同一文件只申请一次授权，最多同时下载 4 段。每段校验范围、总长度和版本标识。普通账号、小文件和不支持分段的服务器使用单连接。下载窗口显示实际连接方式、进度及传输速率。持续传输的大文件可跨过原先的 20 分钟限制。取消、限流、拒绝授权或文件在传输中发生变化时会停止并清理临时文件。实际速度取决于网络和服务端限制。

### Nexus 连接与浏览

1. 点 **连接 Nexus**，在内置 Chromium 浏览器（WebView2 私密窗口）中登录官网。打开 **密钥页**，在 [Personal API Key](https://www.nexusmods.com/settings/api-keys) 下显示或生成个人密钥。请勿选择其他 MOD 管理器的密钥。
2. 复制密钥，点 **粘贴并连接**，也可粘贴到底部的密码框后点 **连接**。网站密码只在 Nexus 官方登录页输入。若网页验证反复出现，点 **用系统浏览器打开**，完成验证后回到此窗口粘贴密钥。
3. 如需自动连接，请在连接前勾选 **记住 API 密钥**，或连接成功后在账号菜单点 **记住密钥**。首次使用默认不勾选。验证成功后，密钥由本机当前用户的 [Windows 凭据管理器](https://learn.microsoft.com/windows/win32/api/wincred/ns-wincred-credentialw) 保存，编辑器的配置文件中不写入密钥。下次打开 MOD 管理器时会自动验证并连接。连接失败时可在 **管理设置** 重试。
4. **断开连接** 只结束本次连接。要停止自动连接，请点账号菜单中的 **删除已保存的密钥**，当前会话仍可继续使用。未连接时也可在 **管理设置** 中删除。登录窗口不会自动读取网页中的密码、密钥或剪贴板。当前构建尚未启用需要应用标识的 [Nexus SSO 自动授权](https://github.com/Nexus-Mods/sso-integration-demo)。

**网页代理**　在 **管理设置 → 网页代理** 或内置网页的 **网页代理** 按钮中，选择 **跟随系统**、**关闭代理（直连）** 或 **自定义代理**。未保存偏好时，每次打开网页都会检查 Windows 当前用户的设置。启用手动代理或自动配置脚本（PAC）时跟随系统，其他情况默认直连。仅开启“自动检测设置”时可手动选择跟随系统。自定义代理支持无需账号密码的 HTTP、HTTPS 和 SOCKS5，可分开填写主机和端口，也可粘贴 `127.0.0.1:7890` 或 `socks5://127.0.0.1:1080`。保存后偏好保留在本机，切换线路会重启当前内置网页，可能需要重新登录。该设置仅用于内置的 Nexus 登录和 Google 翻译页面，不改变系统代理、外部浏览器、Nexus API 或 MOD 下载线路。

| 操作 | 用法 |
| --- | --- |
| 浏览目录 | 清空关键词后搜索。可按 Nexus 分类筛选，按 **更新日期、下载量、点赞量** 升序或降序排列。每页 20 项。 |
| 更新日期提醒 | 浏览或搜索时，若 MOD 的更新日期早于本机游戏更新日期，列表会显示“此mod尚未跟进更新，可能损坏或无效”。按本地日期比较，同日更新或日期缺失时不提示。这是兼容性提示，仍可查看或安装。 |
| 英文介绍翻译 | 识别到全英文介绍时，右侧显示 **Google 翻译**。点击后才将处理过的介绍文本提交给 [Google 翻译](https://translate.google.com/)，目标语言为简体中文。长介绍请用 **上一段** 和 **下一段** 翻页。过短或混合语言的文本可能无法识别，成人内容须先确认。 |
| 关键词搜索 | 输入至少两个字符，按 **综合、相关性、下载量** 升序或降序排列。相关性由编辑器根据标题和关键词匹配计算。综合还考虑下载量和点赞量。可直接输入项目编号或链接定位。 |
| 补全分类 | 分类来自 Nexus 游戏目录及已返回的项目。选择 **加载全部分类…** 可继续读取目录。跨页筛选和本地排序每次最多额外读取 3,000 项，窗口显示已读取项数。取消加载会保留原列表。若标注 **部分结果**，点 **继续加载** 扩大范围并重新排序。 |
| 成人内容 | 标记为成人内容的项目在确认前隐藏标题、说明和图片。仅点 **确认** 会在本次连接中放行这一项。勾选 **我已年满18岁，不再提示** 再确认可在本机记住选择。可在 **管理设置 → 恢复成人内容提示** 重新开启。取消会保留遮挡并跳过该项目。Nexus 的账号权限、年龄验证和图片模糊设置仍然适用。 |
| 已安装项目 | 编辑器会保留已关联或部署项目的成人标记。重启后可在离线状态下继续提示。批量更新时拒绝一次会跳过该项目的所有变体，其他项目继续处理。未关联的本地压缩包无法通过 Nexus 判断内容。 |

**Nexus 授权状态**　个人密钥连接仅用于测试。正式版将在申请并取得 Nexus 分配的 SSO slug 后接入官方授权。请勿向其他人发送密钥或在问题报告中附上密钥截图。参见 [Nexus API 使用政策](https://help.nexusmods.com/article/114-api-acceptable-use-policy) 和 [API 文档](https://api-docs.nexusmods.com/)。

## Mod manager

Open **Mods** from the toolbar or **Mod manager** on the start screen. No save is required. Pywel checks running game processes, Windows installation records, Steam libraries, Epic manifests and conventional locations. It validates `bin64\CrimsonDesert.exe` and `0008\0.pamt`. A single valid installation is used automatically. Choose between multiple copies or browse manually. After moving the game, use **Base / DLC → Game installation → Find game** in the packaged build. Finish any fog preview and save or undo pending edits first.

1. **Identify mods.** The local scan reads `bin64`, common ASI folders and the DMM library configured for this installation. Choose **Settings → Choose DMM.exe** to specify another configured manager. Pywel reads registered titles and Nexus IDs and compares file contents to identify renamed ASI copies. Use **Match DMM** to review suggested Nexus links. Title searches send the registered title only. Ambiguous results and author mismatches require a choice. Edit or clear the ID in the mod details to relink or unlink it.
2. **Search and review.** Connecting loads a list below the search bar in **Nexus Mods**. Search by keyword, ID or Crimson Desert Nexus URL. Review the author, category, images, statistics and description on the right. Select **Files** to choose a file group and version on the left. Check the requirements before deploying. Direct download depends on account and file permissions. Use a website-issued `nxm://` link when available or download manually and choose **Install file** or **Replace file**.
3. **Deploy and update.** Close the game and exit DMM before changing its files. Import unencrypted ZIP, 7z or RAR archives or individual x64 ASIs. The limits are 2 GiB compressed and 4 GiB unpacked. Pywel installs one ASI and recognized companion files. Enable and re-mount data packages in DMM. Follow the author's instructions for ambiguous packages and installers. **Update all** checks linked file groups, DMM and [Ultimate ASI Loader](https://github.com/ThirteenAG/Ultimate-ASI-Loader/releases). Review the file list and any skipped entries. Loader archives require a matching SHA-256. DMM maintains its runtime on remount. Only install code you trust.
4. **Diagnose problems.** Pywel prefers the Steam installation date and installed mod release date. `≈` flags estimated file timestamps. **May be broken** means a mod predates the game update. **Log error** indicates a matching DMM or ASI Loader failure. Diagnostics check up to the last 2 MiB per log and list unassigned errors separately. Missing logs cannot establish compatibility. Check [DebugLog](https://github.com/ThirteenAG/Ultimate-ASI-Loader#readme) if the loader has no log. Pywel leaves logging settings unchanged.
5. **Disable or restore.** Disabling renames `Example.asi` to `Example.asi.disabled` and also renames an identical DMM copy. Enable to remove the suffix. Re-mount DMM data mods after changes. Replaced files are backed up before deployment. Use **Settings → Restore last deployment** to review and undo it. Each game installation has its own records under `%LOCALAPPDATA%\PywelEditor\Mods`. Conflicting files are preserved for review. Save-edit history is separate.

**Parallel downloads.** For [Nexus Premium](https://www.nexusmods.com/premium) and files of at least 16 MiB, Pywel checks for reliable range support. Up to four ranges share one authorized link. Each range must match the expected boundaries, size and file validator. Smaller files, standard accounts and servers without range support use a single stream. The download window shows the mode, progress and transfer speed. The timeout applies to each idle connection, so an active download can run longer than 20 minutes. Cancellation, throttling, denied access or a changed file stop the transfer and clear partial data. The service and your connection determine actual speed.

### Connect to Nexus and browse mods

1. Choose **Connect Nexus** and sign in on the official site in the private Chromium window (WebView2). Open **API keys** and reveal or generate your [Personal API Key](https://www.nexusmods.com/settings/api-keys). Leave the keys for other mod managers alone.
2. Copy your key and choose **Paste and connect** or paste it in the masked field and select **Connect**. Enter your password only on the official Nexus login page. If verification loops, choose **Open in browser**, finish the website check and return to the dialog with the key.
3. To reconnect automatically, check **Remember API key** before connecting or choose **Remember key** in the account menu after signing in. This option is off by default. Once verified, the key is stored in [Windows Credential Manager](https://learn.microsoft.com/windows/win32/api/wincred/ns-wincred-credentialw) for your Windows user on this device. Pywel keeps it out of its configuration files. Opening the mod manager will validate the key and reconnect. If the connection fails, retry in **Mod settings**.
4. **Disconnect** ends the current session. To turn off automatic reconnection, choose **Delete saved key** in the account menu. You can continue the current session. When disconnected, you can also delete the saved key in **Mod settings**. Pywel never scans the page or clipboard for passwords or keys. [Automatic Nexus SSO](https://github.com/Nexus-Mods/sso-integration-demo) requires an assigned application identifier and is inactive in this build.

**Web proxy** — In **Mod settings → Web proxy** or from either built-in browser window, choose **Use system proxy**, **Direct connection** or **Custom proxy**. Until you save a preference, Pywel checks your Windows settings whenever a web window opens. It follows an enabled manual proxy or setup script (PAC) and otherwise connects directly. If you use automatic detection alone, select **Use system proxy** explicitly. HTTP, HTTPS and SOCKS5 servers without authentication are supported. Enter a host and port separately or paste `127.0.0.1:7890` or `socks5://127.0.0.1:1080`. The choice persists locally. Switching routes restarts the current web session and may require another sign-in. Only the built-in Nexus sign-in and Google Translate windows use this setting. Windows, external browsers, Nexus API requests and mod downloads keep their own settings.

| Action | How it works |
| --- | --- |
| Browse | Search with an empty query. Filter by Nexus category and sort by **Updated**, **Downloads** or **Endorsements** in either direction. Each page holds 20 entries. |
| Update warning | Browse and search results show “This mod predates the game update and may be broken or ineffective.” when a mod was updated before the installed game. Dates are compared in local time. Entries with the same date or a missing date have no warning. You can still inspect or install the mod. |
| English descriptions | Choose **Google Translate** in the details panel to open the English description in Simplified Chinese. Only clicking this button sends the filtered text to [Google Translate](https://translate.google.com/). Use the previous and next buttons for long descriptions. Very short or mixed-language text may go undetected. Adult content requires confirmation first. |
| Search | Enter at least two characters, then sort by **Overall**, **Relevance** or **Downloads** in either direction. Pywel scores relevance by title matches. Overall also weighs downloads and endorsements. IDs and links open a single matching result. |
| More categories | Categories come from the Nexus game directory and the results received. Choose **Load all categories…** to fetch more. Filtering and local scoring fetch up to 3,000 additional entries at a time. The progress dialog shows how many have loaded. Cancel to keep the previous list. Choose **Load more** on a partial list to expand and re-sort it. |
| Adult content | Flagged titles, descriptions and images stay hidden until confirmed. **Confirm** approves one mod for this session. Select **I am 18 or older. Don’t show this warning again.** and confirm to remember the choice on this device. **Settings → Restore adult content prompts** reverses it. Cancel skips the mod. Nexus access controls, age checks and thumbnail blur preferences still apply. |
| Installed mods | Pywel remembers adult flags for linked or deployed projects so offline warnings work after a restart. Declining a batch update skips all variants of that project and continues with the others. Nexus cannot classify unlinked local archives. |

**Nexus authorization**　Personal keys are for testing only. The stable release will use the official authorization flow once Nexus assigns Pywel an SSO slug. Never share a key or include it in screenshots or bug reports. See the [Nexus API policy](https://help.nexusmods.com/article/114-api-acceptable-use-policy) and [API documentation](https://api-docs.nexusmods.com/).

## 游戏版本

| 项目 | 适用范围 |
| --- | --- |
| 游戏 | Windows x64，Steam 版《Crimson Desert》本体及 [未知征途 / Charting the Unknown](https://store.steampowered.com/app/5001840/Crimson_Desert_Enhanced_Charting_the_Unknown/) 可选扩展。已使用 Steam 构建号 `27471360` 分别生成[两套双语目录](./catalog/README.md)。 |
| 存档格式 | 解码器识别 `SAVE v1` 和 `SAVE v2`。**写入和导出仅支持 `SAVE v2`**。能否打开还取决于存档内部结构。 |
| 验证范围 | 本次预发布对游戏目录识别、MOD 文件操作、Nexus 模拟接口和备份恢复进行了回归测试。1.5.0 使用 2.07.03 存档副本测试任务、知识、好感度、地图与物品等操作。1.4.6 曾在 2.05.00 存档副本上验证物品找回、原槽写入、另存、导出与恢复。另用 2.07.01、2.07.02 和 2.07.03 的存档副本验证导出与回读。DLC 编辑测试使用本体存档副本，已有羁绊用模拟记录验证。尚未在原生 DLC 进度档或游戏内验证读档。 |
| 其他版本 | 其他平台、未识别的扩展和未来游戏版本未验证。更新游戏后请先用副本测试。 |

## 1.4.6 · 物品找回与存档写入修复 / Item recovery and save fix

- 打开 **背包 → [找回物品](#从游戏日志找回物品)**，对照本机日志、存档记录和旧档。核对数量后可将物品补回背包或个人仓库，也可在证据充分时恢复原装备的空缺镶嵌。每次确认记为一次可撤销操作。
- 成功添加或找回特典物品后，未安装特典保护插件时会弹出安装提示。选择 **暂不安装**、关闭弹窗或安装失败都会保留已暂存的物品。若已下载早期的 1.4.6，请重新完整解压程序包，包括 `ui` 目录。
- 修复部分存档在写入、另存或导出时误报「物品流水号超出范围」的问题。保留物品和装备的特殊编号及其关联，分配新编号时也会考虑已放置的装饰物。
- Open **Inventory → [Recover items](#recover-items-from-game-logs)** to compare local logs, save records and earlier saves. Review the quantity, then return items to your inventory or personal storage. Matching records can also restore missing Abyss Gear to empty sockets on the original equipment. Each recovery is one undoable action.
- After a bonus item is added or recovered, Pywel offers to install Reward Guard if it is missing. Choosing **Not now**, closing the prompt or a failed installation keeps the item in your pending changes. If you have an earlier 1.4.6 build, download and extract the full package again, including the `ui` folder.
- Fixed a false “Item serial number out of range” error when saving, saving to a new slot or exporting. Pywel preserves special item IDs and equipment references and accounts for placed decorations when assigning new IDs.

## 1.4.5 · 载具、仓储与特典保护 / Vehicles, storage and Reward Guard

### 马车、船只与仓库

1. 在 **装备与伙伴** 选择 **马车** 或 **船只**，点击 **添加**。当前版本支持登记 3 款马车和 15 款「未知征途」船只。选中载具即可改名、编辑等级和生命等属性、换装或卸下部件。新载具以未召唤状态登记，剧情、车站与港口的开放条件保持不变。
2. 点击 **管理货舱** 或打开 **仓储**，按载具编号选择货舱。可直接添加、改数量或删除兼容货物，也可从随身背包、个人仓库或贸易仓库装货。每次最多装一叠，满舱时仍可补足已有堆叠。卸货会移出整条记录。鱼获和散装货物放入背包或个人仓库，打包贸易品放入贸易仓库。
3. 删除载具前先卸空货舱并在游戏内解除召唤和船员岗位。剧情或任务关联的记录受保护。装备会退回背包，空位不足时取消整次删除。
4. 在 **仓储** 选择具体仓库，搜索中英文名称或 `#编号`，添加、调整、删除物品，或把整叠物品移动到兼容的仓库。**添加仓库** 只列出当前模式缺少的可登记类型，每种限一座。DLC 支持沙马卡岛、斯帕诺拉海岛和德朗加岛仓库。仓库显示的是容量上限，请按游戏内已开放的格数使用。银行和收藏品保管箱在此页只读，收藏品仍从背包目录添加。

### 可选的特典存档保护

- 成功添加或找回特典物品后，如果未安装保护插件，编辑器会询问是否安装。选择 **暂不安装**、关闭弹窗或安装失败都不会撤销物品。安装前请先退出游戏。也可从 **备份列表 → 特典保护** 安装或检查加载器。编辑器检查 `bin64` 和常见插件子目录的 [DMM 运行组件](https://www.nexusmods.com/crimsondesert/articles/64)及 ASI 加载器。两者均未识别时，确认后才联网下载 [Ultimate ASI Loader v10.1.4 x64](https://github.com/ThirteenAG/Ultimate-ASI-Loader/releases/tag/v10.1.4)，校验压缩包 SHA-256 后安装为 `bin64\winmm.dll`。冲突文件会保留。
- 安装后，使用编辑器写入含特典的本机游戏槽位，每个槽位只保留最后一次标记。下次游戏启动且加载器调用 `InitializeASI` 时，[保护插件](./guard/RewardGuard.cpp) 核对 `save.save` 和 `lobby.save`，两者均匹配才在 `%LOCALAPPDATA%\PywelEditor\RewardGuard` 建立副本。启动过游戏后，请退出并重新打开该槽位，在 **备份与恢复** 确认是否出现 **特典保护** 副本。手动恢复会回退整个槽位，恢复前会先备份当前文件。
- **插件只备份存档。** 游戏仍可能隐藏或清除不符合当前版本的物品。检测到加载器文件无法证明插件已运行。请保留独立备份，优先 **保存至新槽位**。如需卸载，退出游戏后只移除 `bin64\PywelRewardGuard.asi`，其他插件可能共用加载器。

### Wagons, ships and storage

1. In **Gear & Party**, select **Wagons** or **Ships** and click **Add**. Choose from three wagons and, in Charting the Unknown mode, 15 ships. Edit names, levels, health and other attributes, equip parts or remove them. Newly registered vehicles start unsummoned. Quest, stable and harbor access stays unchanged.
2. Open **Manage cargo** or select a hold by vehicle ID under **Storage**. Add compatible cargo directly, change quantities or remove entries. Load up to one stack at a time, including topping up partial stacks in a full hold. Unloading moves an entire entry. Fish and loose goods use Inventory or Personal Storage. Packed goods use Trade Storage.
3. Empty the hold, dismiss the vehicle in game and clear crew assignments before removal. Story and quest links can also prevent removal. Equipped parts return to Inventory. Removal stops if there is too little room.
4. Search **Storage** by name or `#ID`. Add, edit, remove or move stacks between compatible stores. **Add storage** lists missing, supported types. Each type can be registered once. The DLC includes Xamaca, Spagnola and Drangar island storage. The meter shows maximum capacity. Respect the slots unlocked in game. Bank and Collectibles Chest are view-only here. Use Inventory to add collectibles.

### Optional Reward Guard

- After you add or recover a bonus item, Pywel asks whether to install Reward Guard if the plugin is missing. Choosing **Not now**, closing the prompt or a failed installation leaves the item in your pending changes. Close the game before installing. You can also install the plugin or check the loader under **Backups → Reward Guard**. Pywel checks for [DMM runtime files](https://www.nexusmods.com/crimsondesert/articles/64) and ASI loaders. When neither is detected, the installer offers to download [Ultimate ASI Loader v10.1.4 x64](https://github.com/ThirteenAG/Ultimate-ASI-Loader/releases/tag/v10.1.4), verify the archive SHA-256 and install `bin64\winmm.dll`. Conflicting files are preserved.
- Saving a local slot with bonuses marks its latest file pair. When the loader calls `InitializeASI` on the next game launch, the [plugin](./guard/RewardGuard.cpp) checks `save.save` and `lobby.save` against both fingerprints before copying them to `%LOCALAPPDATA%\PywelEditor\RewardGuard`. Exit the game, reopen that slot and check **Backups and restore** for a **Reward Guard** snapshot. Restoring replaces the entire slot after backing up the current files.
- **Backup only.** The game may still hide or remove unsupported items. File detection cannot confirm that a loader ran the plugin. Keep independent backups and use **Save to a new slot**. To uninstall, close the game and remove only `bin64\PywelRewardGuard.asi`. Other mods may share the loader.

Both modes were tested on copies of four `2.07.03` save pairs. Vehicles and island stores were created on those copies. The native plugin was tested in isolation. In-game loading and native DLC progression remain unverified.

## 1.4.4 · 伙伴管理与技能 / Companions and abilities

- **登记与删除**　打开 **装备与伙伴**，点击左侧坐骑或宠物旁的 **添加**。用中文名、英文名或 `#编号` 搜索。新伙伴会自动选中。首只宠物使用存档中玩家在主世界的位置和朝向，后续宠物沿用已有宠物的出生点。唯一伙伴不可重复登记。
- **回收装备**　选中个体，点击 **删除**，确认名称、编号和退回背包的件数。背包容量不足时会取消整个操作。主坐骑、剧情专属坐骑、任务关联、仍在召唤或载有货物的个体受保护。需先在游戏中处理可解除的关联。
- **坐骑与宠物技能**　选择成长等级可预览将解锁或失去的技能。确认后同步更改该个体等级，清空当前级经验。游戏将同级技能绑定在一起，种族固有被动仅供查看。装备特技可直接穿戴或卸下对应符咒和套装，优先使用持有物品，缺件会在确认框中列出。整套装备只记一步。能力禁用标记 `_isBlockedAbility` 作用于个体，实际效果尚未在游戏中验证。
- **佣兵**　编辑姓名、等级、经验、技能点、生命值和 MP，查看各级工作技能和升级条件。支持为适用的战斗佣兵复制玩家装备外观与染色、选用目录外观或复原。可招募灰色 0 号，DLC 下还可招募节庆客座劳工。解雇仅限可移除、无指派及物品关联的劳工。商店雇员仅供查看。
- **验证范围**　使用四组 `2.07.03` 存档的临时副本验证本体和 DLC 模式。首宠和装备特技使用在副本中新增的宠物验证。未在游戏中读档验证。建议先备份，再使用 **保存至新槽位**。

### Managing companions

- In **Gear & Party**, click **Add** beside Mounts or Pets. Search by Chinese or English name, or use `#ID`. The new individual is selected automatically. The first pet uses the player's saved position and facing in the main world. Later pets reuse an existing pet's spawn. Unique companions can only be registered once.
- Select **Remove** and check the name, individual ID and number of items returning to Inventory. If the items will not fit, the operation is cancelled. Main mounts, dedicated story mounts, quest-linked or summoned animals and those carrying cargo are protected.
- Choose a growth level to preview the abilities gained or lost. Applying it changes the individual's level and resets experience within that level. The game grants skills together by level. Species passives are view-only. Equip or remove compatible sigils and sets from **Gear abilities**. Owned items are used first and any new pieces are listed before confirmation. A complete set takes one undo step. The per-animal `_isBlockedAbility` flag is editable. Its effect in game remains unverified.
- Select a **mercenary** to edit their name, level, experience, skill points, HP and MP, and review work skills by level. Eligible fighters can copy the look and dyes of your gear, wear catalog looks or reset their outfit. Recruit Grey-0 or, with the DLC, festival guest workers. Only eligible workers without assignments or item links may be dismissed. Shop staff are view-only.
- Both modes were tested on temporary copies of four `2.07.03` save pairs, including pets added to those copies. In-game loading remains unverified. **Back up and save to a new slot.**

## 1.4.3 · 装备栏、坐骑与宠物 / Equipment, mounts and pets

1. 打开 **装备与伙伴**，在左侧选择存档中已有的角色、坐骑或宠物。可操作角色包括克里夫、德米安和翁卡，按存档中的解锁情况显示。坐骑和宠物按个体区分，同种个体可通过名称和编号辨认。
2. 在中间选择栏位。右侧 **已持有** 从随身背包或个人仓库取用兼容装备，旧件回到原容器，保留物品编号、强化和镶嵌。**新建装备** 会生成新物品。新建替换和卸下时可以指定旧件去向，目标容器需有空位。支持定制的装备可直接打开 **编辑装备属性**。
3. 选中坐骑或宠物，点击 **编辑属性**，修改自定义名称、等级、经验值、剩余技能点、当前生命值或当前 MP。只显示记录支持的字段，清空字段恢复默认值。数值按存档原值显示，游戏可能会重新计算。一次提交的多项属性修改可一起撤销。

标有 `*` 的必备栏位只允许替换。剧情、隐藏、备用及联动占用的栏位受保护。若物品已绑定快捷栏，部分跨容器换装需先在游戏内解除绑定。**建议备份并保存至新槽位。** 六组存档副本验证了克里夫和德米安的换装，坐骑用已登记马匹测试，宠物用模拟猫记录测试。翁卡仅核对了槽位目录。尚未在游戏内验证。

1. Open **Gear & Party** and select a hero, mount or pet from your save. Kliff, Damiane and Oongka appear when available. Names and individual IDs distinguish animals of the same kind.
2. Select a slot and choose **Owned** to equip a compatible item from Inventory or Personal Storage. The previous item returns to the source container. Swaps preserve item IDs, refinement and sockets. **Create** makes a new item. When creating a replacement or removing gear, select a container with a free slot for the previous item. Use **Edit equipment** on supported gear to customize it.
3. Select a mount or pet and choose **Edit attributes** to change its name, level, experience, unspent skill points, current HP and current MP where available. Clear a field to restore its default. The game may recalculate raw save values. Each submission is one undoable action.

Required slots marked `*` only accept replacements. Story, hidden, reserve and linked slots are protected. Some transfers require unbinding shortcuts in game first. **Back up and save to a new slot.** Tests covered Kliff and Damiane on six save copies, one registered horse and a simulated cat. Only the slot catalog was checked for Oongka. In-game loading remains unverified.

### NPC 服装与跨角色装备 / NPC outfits and cross-character gear

打开 **背包 → NPC 服装**，按女巫、首领、剧情人物等类别浏览。可以搜索中英文角色名、`#角色编号`、服装名称或物品编号。点击物品会打开目录详情。角色表里的固定服装、相同模型部件提供的线索、武器等其他关联装备分别列出。有些角色的外观由模型提供，找不到独立的服装物品。

- 搜索 **芦苇恶魔** 或 `#55504` 可查到夕阳芦苇系列的盔甲、披风、鞋子和手套。搜索 **金刚力士** 或 `#1001162` 可查到摩斯肯上、下半身分身。
- 选择 **女巫** 可查看阿蕾希埃尔、埃罗温、钵里和利塞里娅等角色。四位商店女巫都没有固定服装记录。前三位有鞋子的同款外观线索，不能据此推断其他部位也有对应物品。
- 在 **装备与伙伴** 选择角色和部位。**跨角色** 可取用其他主角的同部位装备，**NPC 试穿** 提供可定位到相同部位的 NPC 服装。可从背包或个人仓库取用，也可新建。支持替换外观的佣兵可跨角色复制同部位外观。仅在存在候选物品时显示对应选项。
- **先备份，再保存至新槽位。** 非原配装备可能缺少模型、穿模、动作异常、被移除或导致读档失败。编辑器保留受保护栏位和物品引用检查。

Open **Inventory → NPC outfits** to browse witches, bosses, story characters and other groups. Search by Chinese or English name, `#character ID`, item name or item ID. Select an item to inspect it in the catalog. The picker separates recorded clothing, shared visual parts and other gear. Some character models have no standalone outfit items.

- Search for **Reed Devil** or `#55504` to see his armor, cloak, boots and gloves. The record for `#1001162` includes both Muskan body doubles. The four witch vendors have no fixed clothing records. Three have a shoe model in common with an item.
- In **Gear & Party**, choose a hero and slot. **Cross-character** lists other heroes’ same-slot gear. **NPC trial** lists corresponding NPC clothing. Use an owned item or create a new one. Eligible mercenaries can copy same-slot looks across characters. Options appear when choices are available.
- **Back up and save to a new slot.** Untested gear can cause missing models, clipping, broken animations, item loss or load failures. Protected slots and linked records remain guarded.

## 1.4.2 · 完整物品目录 / Full item catalog

**背包 → 在全部目录中查找** 会保留搜索词，并将范围从持有物品扩展到当前模式的全部目录。也可以先选择随身背包或个人仓库，再点击添加。中英文名称、类别、内部代码和编号都能检索。用空格分隔多个关键词，用 `#13604` 精确查找巴尔格兰盾牌。点 **重置筛选** 可清空搜索、类别、来源和 DLC 筛选。

**Inventory → Search full catalog** keeps your query and searches beyond the items you own. You can also choose Inventory or Personal Storage and click Add. Search by Chinese or English name, category, internal code or ID. Separate terms with spaces or use `#13604` for the exact Balgran Shield ID. **Reset filters** clears the query, category, source and DLC filter.

| 版本或活动 / Bonus | 可检索的内容 / Items |
| --- | --- |
| 豪华版 / Deluxe | 巴尔格兰盾牌、卡伊洛斯套装、迪克拉尔马具，共 10 件。Balgran Shield, Kairos armor and Exclaire tack, 10 pieces. |
| 典藏版 / Collector’s | 包含豪华版 10 件和终极包 8 件。搜索「终极版」可单独列出 3 件武器、苏拉伍德提灯和海伯利安马具。Includes Deluxe plus the 8 Ultimate items. Search **Ultimate** for the three weapons, Shroud Lantern and Hyperion tack. |
| PS5 | 格罗特班特板金套装 5 件。Five pieces of Grotevant plate armor. |
| 活动及其他 / Events and other items | 两组侦察队物品、海盗与船舶物品、格罗特班特提灯，共 31 件，其中 3 件船具需要 DLC 模式。The two Scout sets, pirate and ship items, and Grotevant Lantern total 31 items. Three ship parts require DLC mode. |

对照[官方版本清单](https://crimsondesert.pearlabyss.com/zh-CN/News/Notice/Detail?_boardNo=49)和[活动说明](https://crimsondesert.pearlabyss.com/en-US/News/Notice/Detail?_boardNo=136)核对物品。编辑只改变存档，不会赋予账号购买、领取或平台授权。See the [official edition list](https://crimsondesert.pearlabyss.com/en-US/News/Notice/Detail?_boardNo=49). Edits only affect save data and do not grant account or platform entitlements.

| 构建号 27471360 / Build 27471360 | 本体 / Base | 含未知征途 / With DLC |
| --- | ---: | ---: |
| 本机目录 / Installed items | 7,073 | 8,369 |
| 其中可常规添加 / Direct add | 3,072 | 3,836 |
| 可确认试加 / Experimental | 1,939 | 2,056 |
| 收藏箱 / Collection box | 1,007 | 1,271 |
| 专用记录，确认后试加 / Special records, high risk | 1,055 | 1,206 |
| 另列旧版条目，确认后试加 / Additional archived IDs, high risk | 31 | 31 |

**升级**　关闭编辑器并完整解压 Windows 包，保留原目录的备份。首次启动会重新生成本地目录。只替换 EXE 会缺少新版界面和物品记录格式。**Upgrade**　Close the editor, back up the old folder and extract the complete Windows archive. On first launch Pywel rebuilds local catalogs. Updating only the EXE leaves the UI and catalog generator out of date.

## 1.4.1 · 预购奖励 / Pre-order rewards

在随身背包或个人仓库的添加页面搜索 **预购**，可找到卡尔莱德盾牌（1001422）。开启《未知征途》模式后，还可添加秘境探险家潜水套装和轻便潜水套装（1005282–1005289），每套含头盔、潜水服、手套和鞋。支持逐件定制。此操作只编辑存档物品，不改变账号权益。

Search **pre-order** when adding items to Inventory or Personal Storage to find the Khaled Shield (1001422). Charting the Unknown mode also lists the Charter’s Diving and Light Diving sets (1005282–1005289). Each set includes a helm, suit, gloves and boots. Customize each piece individually. These edits affect save items only and leave account entitlements unchanged.

## 1.4.0 · 未知征途 / Charting the Unknown

**选择模式**　第一次启动时，Windows 版会自动查找游戏根目录。如果检测到 `dlc/dlc_01` 的客户端表，编辑器会先生成本体目录，再生成包含 DLC 的完整目录，默认启用 DLC。未安装扩展时只生成本体目录。点左下角存档槽旁的 **本体 / DLC** 按钮切换。模式按编辑器目录保存，不会自动判断某个存档是否玩过 DLC。

切换前请结束迷雾预览，并保存或撤销待写入的修改。切换会重新打开当前存档并清空会话记录，两种模式共用备份。切换本身不会修改存档、开启游戏内授权或移除已有的扩展记录。安装或卸载 DLC 后，请重启 Windows 发行版。源码用户请重新运行 `.\prepare.ps1`。建议为没有 DLC 的游戏使用本体存档，仅切换模式无法转换存档。

**Choose a mode**　Pywel locates the game on first launch. If the expansion tables are installed, Pywel builds separate base and combined catalogs and starts in DLC mode. Without the expansion, only the base catalog is generated. Select **Base / DLC** beside the save slot in the bottom left to switch. The editor remembers your choice for that installation. It does not infer which saves have DLC progress.

Finish the fog preview and save or undo pending edits first. Switching reopens the current save and clears session history. Both modes share backups. Switching does not change the save, grant access to the expansion or remove existing DLC records. Restart the Windows build after installing or uninstalling the expansion. Source users should rerun `.\prepare.ps1`. Use a base game save for a game without the DLC.

| 功能 / Feature | 中文 | English |
| --- | --- | --- |
| 背包 / Inventory | 背包和个人仓库可单独筛选 DLC。新增 1,296 条物品数据，其中 764 种可直接添加，129 种直接添加的装备可定制。任务物品与专用收藏品沿用各自的存储规则。 | Filter DLC items in Inventory and Personal Storage. Of 1,296 additional catalog entries, 764 can be added directly and 129 of those support customization. Quest and collection items retain their storage rules. |
| 任务 / Quests | 单列 54 个任务、659 个目标及 1,509 个阶段。可修改已有记录，补建和检查点操作限有对应规则的项目。修改状态不会代替剧情或发放奖励。 | Browse 54 quests, 659 objectives and 1,509 stages. Edit existing records. New records and checkpoints require a supported rule. Changing status does not run scripts or award rewards. |
| 技能与研究 / Skills & Research | 三名角色各新增 11 项极意技能，另有 10 项共享条件。研究树新增「DLC 制作手册」，按 8 大类、18 子类组织 210 项知识，含船舶部件、海洋 A.T.A.G. 与传说船只。支持单项和整支编辑。 | Each character gains 11 Ascend skills, with 10 shared requirements managed separately. Research → DLC Manuals covers 210 entries in 8 branches and 18 subgroups, including ship parts, marine A.T.A.G. gear and legendary ships. Edit one entry or a whole branch. |
| 知识 / Knowledge | 新增 594 项。启用「仅未知征途」后，习得、满级和遗忘仅影响选中分类的 DLC 条目。搜索和习得状态只筛选显示。每批记为一次操作。 | 594 new entries. With **DLC only** on, learn, maximize or forget only DLC entries in the selected category. Text and status filters affect display only. One undo restores a batch. |
| 地图 / Map | 地表范围从 12,000 × 12,000 扩至 21,600 × 21,600。新增 710 个场景标记、139 个专属地点和 16 片海域，包含 27 个阿比斯痕迹和 29 个阿比斯标石。支持海域总览、仅 DLC 标记、陆地贴地定位、画笔、SVG 蒙版和范围传送点。 | The map expands from 12,000 to 21,600 units per side. It adds 710 scene markers, 139 locations and 16 sea regions, including 27 Abyss Nexuses and 29 Abyss Cressets. Use the ocean overview, DLC marker filter, terrain snapping on land, brush, SVG masks and area travel tools. |
| 未知征途 / DLC | 可激活 15 处住宅地块、登记 409 款家具、补齐 264 件收藏并选择是否习得关联知识。可逐人调整好感度、编辑知识分享话题和提高已有角色羁绊。已营业店铺的知名度与来客数在「领地」内编辑。 | Activate 15 house plots, register 409 furniture designs and add 264 collectibles with optional linked knowledge. Edit individual friendships and shared topics or raise existing character bonds. Use Territory to edit renown and customer counts for operating businesses. |

**地图与住宅**　DLC 模式的「揭开全部迷雾」会影响整个存档的共用迷雾。激活住宅会写入地点知识、建造状态和小型住宅，操作前请先结束相关派遣。建议先导出副本并保留原存档。

**Map and housing**　Reveal all fog in DLC mode affects the entire shared fog grid. Activating a plot adds its location knowledge, construction state and a small house. Finish related dispatches first. Export a copy and keep the original save.

## 快速开始

**切换语言** 从 1.2.0 起，点击顶部工具栏的 **EN** 或 **中文** 即可切换。首次运行在英文 Windows 上默认使用英文，其他系统默认使用简体中文。编辑器会记住你的选择。切换语言不会写入存档，也不会重置尚未写入的修改。若正在编辑迷雾，请先应用或退出预览。用户标注、存档自定义名称和此前的操作记录保留原文。

**直接使用 Windows 版**，请在 [本次预发布页面](https://github.com/MeriadocNet/Pywel/releases/tag/v1.6.0-pre-release-1) 下载名称以 `-win-x64.zip` 结尾的文件。将其完整解压至游戏安装目录以外的可写文件夹，保留 `tools` 和 `ui` 目录。首次启动时自动查找游戏。若未找到，请选择包含 `0008` 和 `bin64` 的游戏根目录。程序会在本机生成物品、技能和地图资源，完成后自动打开编辑器。无需安装 .NET SDK。

**从旧版升级**，建议将新版本解压到单独的文件夹，保留旧目录和 `backups`。新版本仍会读取游戏原来的存档目录。旧版备份如需在新版中显示，请将旧 `backups` 文件夹复制到新目录，并保留原有子目录结构。源码用户需要重新执行 `.\prepare.ps1` 以生成对应模式的双语目录、技能、世界地图与地形数据。

**首次使用源码**，请先按照[编译与发布](#编译与发布)生成本地资源并编译。除文末的游戏截图外，源码包不包含提取的游戏资源，也不包含可执行文件、个人存档或备份。

运行现成的程序需要 **Windows x64、.NET 10 桌面运行时（x64）和 Microsoft Edge WebView2 Runtime**。已有完整程序目录时可直接启动，无需安装开发工具。

1. 双击 `CrimsonDesertEditor.exe`。保留同目录的 `ui`、`tools` 及生成的 `catalog` 和 `world` 文件夹。
2. 默认打开主文件最近修改的存档。点击左下角的存档槽或按 **Ctrl+O** 打开[槽位选择器](#槽位选择器)。手动打开时选 `save.save`，程序会读取同一目录的 `lobby.save`。游戏的默认目录为 `%LOCALAPPDATA%\Pearl Abyss\CD\save\<账号>\slot编号\`。
3. 修改后先在内存中暂存。**Ctrl+Z** 撤销，**Ctrl+Y** 重做。点底部的「操作记录」查看、取消或恢复指定操作。切换存档或退出时，请留意尚未写入的修改。
4. 建议第一次先点「导出副本」，选择存档目录以外的位置。编辑器会在所选位置新建独立文件夹，生成可回读的存档，原文件保持不变。导出不会清空待写入的修改。
5. 需要替换当前存档时，退出游戏并等待同步完成，点击「写入存档」或按 **Ctrl+S**，核对路径并确认。检测到游戏运行时，编辑器会阻止写入和恢复，仍可导出副本。存档发生外部变化时程序拒绝覆盖，请先导出副本，再重新打开。

也可以在项目根目录的 PowerShell 中指定要打开的主文件，例如打开已复制到 `D:\Saves\slot0` 的存档。

~~~powershell
.\CrimsonDesertEditor.exe 'D:\Saves\slot0\save.save'
~~~

### Getting started

This pre-release uses catalogs generated from Steam build `27471360` for Windows x64. It supports the base game and the optional [Charting the Unknown DLC](https://store.steampowered.com/app/5001840/Crimson_Desert_Enhanced_Charting_the_Unknown/). Writing and exporting require SAVE v2. The 1.5.0 tests used copies of 2.07.03 saves for quests, knowledge, friendships, map and inventory edits. The 1.4.6 tests covered item recovery, in-place saves, new slots, exports and backup restoration on a 2.05.00 save copy. Export and readback were also tested on copies from 2.07.01, 2.07.02 and 2.07.03. DLC edits were tested on copies of base game saves, with simulated bond records. Loading in the game and saves with native DLC progress remain unverified.

1. Install the x64 .NET 10 Desktop Runtime and Microsoft Edge WebView2 Runtime. For a packaged build, extract the entire `-win-x64.zip` archive to a writable folder outside the game directory. Use the [pre-release download](https://github.com/MeriadocNet/Pywel/releases/download/v1.6.0-pre-release-1/Pywel-1.6.0-pre-release-1-win-x64.zip) to test the new features.
2. Run `CrimsonDesertEditor.exe`. The first launch detects the game. If needed, choose the folder containing `0008` and `bin64`. Pywel builds its game data locally. Keep the `ui`, `tools`, `catalog` and `world` folders with the executable.
3. Click **EN** in the top toolbar to switch to English, or **中文** to return to Simplified Chinese. Pywel remembers your choice. Switching keeps unsaved edits and does not write to the save. Finish or exit a fog preview first. Personal pins, custom save names and earlier history entries keep their original text.
4. Use **Ctrl+O** to select a slot or open `save.save`. The editor loads the matching `lobby.save` automatically. Try **Export** first. Close the game and wait for cloud sync to finish before writing. **Ctrl+Shift+S** saves to an empty manual slot. **Ctrl+S** backs up and writes the current slot.

**Building from source** requires PowerShell 7, the x64 .NET 10 SDK and a game installation with Simplified Chinese and English data. Run these commands from the project root. To select a specific installation, pass `-GamePath` followed by the full game path to `prepare.ps1`.

~~~powershell
.\prepare.ps1
.\build.ps1
~~~

To include Reward Guard, install Visual Studio with the MSVC x64 C++ build tools and a Windows SDK and run `.\tools\BuildRewardGuard.ps1` before `.\build.ps1`. The release packaging script builds the plugin automatically. Without it, ordinary editing remains available.

### 槽位选择器

上排为 3 个自动保存存档，下方为 9 个手动存档。按[游戏存档目录编号](https://github.com/Atomic-Flip/crimson-mount-repair)对应，`slot0` 至 `slot2` 为自动保存存档 01–03，`slot100` 至 `slot108` 为手动存档 01–09。选择卡片可查看章节、任务或自定义名称、游戏读档时间和主文件修改时间。使用方向键移动选择，**Enter** 确认，**Esc** 返回。

| 操作 | 结果 |
| --- | --- |
| **读取存档** · Ctrl+O | 选择已有存档，或点「浏览文件」打开其他位置的主文件。有多个账号时可从左上角切换。 |
| **保存至新槽位** · Ctrl+Shift+S | 选择同一账号的空闲手动槽，点「保存并切换」。新档包含暂存修改，配套文件使用当前读档时间。成功后切换到新档并清空会话记录，原档保持不变。 |
| **写入存档** · Ctrl+S | 备份并更新当前槽，默认保留游戏读档列表中的日期和名称。 |
| **导出副本** | 在指定目录新建副本，保留当前编辑状态。游戏不会自动列出导出到其他目录的文件。 |

另存至游戏槽位需要退出游戏、打开游戏目录内的配套存档，并留有空闲手动槽。程序会跳过已有文件、空目录或不完整的槽位。写入后会校验两份文件，确认可回读再发布到目标槽位。

**写入后怎样找到存档？** 游戏读档时间来自 `lobby.save` 的 `_slotSaveData._generatedTime`，主文件 `save.save` 的最后修改时间可能更晚。普通写入不会新增列表项。请在游戏中按卡片上的读档时间和槽位查找。如需更新当前档的显示时间，可点击底栏的读档时间或选择器中的「更新读档时间」，确认后再写入。这项修改可以撤销，不会推进游戏内的世界时间。

#### Save slots

The top row shows three autosaves. The nine manual slots are below it. The [game’s folder numbering](https://github.com/Atomic-Flip/crimson-mount-repair) maps `slot0`–`slot2` to Autosave 01–03 and `slot100`–`slot108` to Manual Save 01–09. Select a card to check the chapter, quest or custom name, in-game save timestamp and last modification time of the main file. Use the arrow keys to move, **Enter** to confirm and **Esc** to go back.

| Action | Result |
| --- | --- |
| **Load Game** · Ctrl+O | Open a slot or choose **Browse files** to open a main save elsewhere. If several profiles are available, switch profiles in the upper left. |
| **Save to New Slot** · Ctrl+Shift+S | Choose an empty manual slot in the same profile and click **Save and switch**. Pywel includes pending edits, sets the companion file’s timestamp to the current time, opens the new slot and clears session history. The original save stays intact. |
| **Save** · Ctrl+S | Back up and update the current slot. Its date and name in the game’s load menu stay the same by default. |
| **Export** | Write a copy to a new folder under the directory you select and keep editing the current save. The game does not automatically list files exported outside its save folders. |

To save to a new slot, close the game, open a matching pair of files in the game’s save directory and make sure a manual slot is free. Pywel skips existing slot paths, including empty folders and incomplete saves. It checks that both new files can be read back before placing them in the destination slot.

**Finding a save after writing it.** The game reads its timestamp from `_slotSaveData._generatedTime` in `lobby.save`. The modification time of `save.save` may be later. Saving in place updates the existing entry, so look for the slot and time shown on its card. To change the displayed timestamp, click the time in the bottom bar or choose **Update save time** in the slot picker, confirm and save. You can undo this change. It leaves the in-game world clock untouched.

### 操作记录

在底部打开「操作记录」，点某一行的「取消」或「恢复」。编辑器会按原顺序重新执行保留的操作。若后续修改依赖被删除的物品或记录，编辑器会拒绝此次重放并保留现状，请先取消相关的后续操作。

正常写入后仍能调整记录，调整结果需要再次写入才会生效。重新打开、切换存档、恢复备份或退出程序会清空记录。撤销后执行新操作会清除重做分支。记录上限为 4,096 次操作或 64 MiB 压缩数据，先达到的限制生效。

#### Session history

Open **History** in the bottom bar and click **Disable** or **Restore** beside an action. Pywel replays the remaining actions in their original order. If a later edit needs an item or record that would no longer exist, Pywel keeps your current state. Disable the dependent edits first.

You can still adjust history after saving. Save again to write those changes to disk. Reopening a save, switching slots, restoring a backup or closing Pywel clears the session. Making a new edit after undoing one clears the redo branch. History holds up to 4,096 actions or 64 MiB of compressed data, whichever limit comes first.

## 编译环境

| 组件 | 要求与用途 |
| --- | --- |
| 特典保护插件 | 需要 Visual Studio 的 MSVC x64 C++ 工具和 Windows SDK。普通构建可先运行 [`.\tools\BuildRewardGuard.ps1`](./tools/BuildRewardGuard.ps1) 再执行 `.\build.ps1`。未构建插件时仍可编辑存档。`PackRelease.ps1` 会自动编译并嵌入插件。 |
| 操作系统与命令行 | Windows x64，建议使用 PowerShell 7。在包含 [build.ps1](./build.ps1) 的项目根目录执行构建。 |
| .NET | .NET 10 SDK（x64）或支持该目标的更新版本。桌面项目使用 WinForms，目标框架 `net10.0-windows`，运行时标识 `win-x64`。 |
| NuGet | `Microsoft.Web.WebView2` 版本 `1.0.4022.49`、`K4os.Compression.LZ4` 版本 `1.3.8`、`SharpCompress` 版本 `0.50.12`，资源工具还使用 `Magick.NET-Q8-x64` 版本 `15.0.0`。首次还原未缓存的依赖需要访问包源。 |
| 游戏资源 | 生成完整界面需要匹配版本的游戏安装文件，包括简体中文和英文资源。生成工具只读取游戏安装目录，无需个人存档。 |
| 前端 | 直接加载 `ui/` 下的 HTML、CSS 和 JavaScript，无需安装 Node.js 或启动 HTTP 服务。 |

### 编译与发布

将源码解压到游戏安装目录以外的可写文件夹，关闭正在运行的编辑器。在源码根目录执行以下 PowerShell 命令。若找到多个副本或没有找到游戏，可以改用 `.\prepare.ps1 -GamePath 'D:\SteamLibrary\steamapps\common\Crimson Desert'` 指定本机游戏根目录。

~~~powershell
.\prepare.ps1
.\build.ps1
~~~

[prepare.ps1](./prepare.ps1) 按[固定提交](https://github.com/geonuz/crimson-desert-save-editor/tree/4d82239e88740faf481f9e5dd9ded4aa24c6e26f/resources/data)获取编译所需的 18 个 CDSE 数据文件，用[校验清单](./vendor/resources/data.sha256)逐一核对 SHA-256。随后从本机游戏生成中英文目录、技能树、图标、地图、地形高度和地点标记。重复运行会更新本地生成的资源。

[build.ps1](./build.ps1) 以 `Release` 配置发布到 `Editor\bin\portable\Pywel.exe`，随后复制到项目根目录的 `CrimsonDesertEditor.exe`。如果仅需检查编译，可单独运行 `.\build.ps1`。它会补齐缺少的 CDSE 数据，运行完整界面仍需执行资源生成步骤。

源码版单独运行 `build.ps1` 只生成主程序，搬迁游戏后请重新运行 `.\prepare.ps1`。若需在界面中重新查找游戏并生成资源，请用 `.\tools\PackRelease.ps1 -LocalTest` 生成包含四个工具的完整包。更换编辑器目录时，可将旧版 `backups` 文件夹复制到新目录，保留子目录结构和已有文件。

若无法访问 GitHub 的原始文件服务，可用 `.\prepare.ps1 -DataPath 'D:\CDSE\resources\data'` 从相同提交的本地 CDSE 数据目录还原。已有文件与清单不符时，脚本会停止并给出文件名，请先保留该文件并核对版本。

移动编译后的程序时，请一并复制以下目录，并保留相应的第三方许可说明。

~~~text
CrimsonDesertEditor.exe
ui/          界面、样式、脚本和本机游戏图标
catalog/     物品与任务名称、装备属性预览、知识分类、技能树、点位和图标
world/       本体地图、缩略图、地形高度和区域数据
expansion/   含 DLC 的独立目录和地图（安装扩展时生成）
pywel-assets.json  本地资源版本和游戏路径，请勿公开上传
~~~

- **项目图标**　Windows 发行版将游戏原始的 16、32、48、64、128 和 256 像素图标嵌入 EXE。主窗口和首次资源准备窗口的标题栏使用同一组图标。自行编译时，先运行 `.\prepare.ps1` 从本机游戏提取图标。如果缺少图标，普通开发构建会使用 Pywel 备用图标。
- **Application icon**　The Windows release embeds all six sizes of the game icon. The main window and the first-run setup window use the same icon for their title bars. For source builds, run `.\prepare.ps1` to import the icon before building.
- **更新本地数据** 可参考[双语目录生成说明](./catalog/README.md)、[知识分类](./catalog/knowledge-groups.md)、[技能树数据](./catalog/skills.md)、[地图说明](./world/README.md)和[地表高度表](./world/ground.md)。这些资源随游戏版本变化，应配套使用。

### 打包源码

在项目根目录用 PowerShell 7 运行 `.\tools\PackSource.ps1 -LocalTest` 生成本地测试源码包，或运行 `.\tools\PackRelease.ps1 -LocalTest` 一并生成 Windows 包。输出在 `dist/local/`，文件名含 `-mod-manager-local`，保留原有正式包。省略 `-LocalTest` 时，脚本按项目版本在 `dist/` 中生成对应版本的发布包、同版 `README.md` 和 `SHA256SUMS.txt`。打包范围见[文件清单](./tools/PackSource.ps1)。发布到 GitHub 仓库时，解压 ZIP 后将其中的文件和目录提交到仓库根目录，保留 `.gitignore` 和 `vendor/` 内的许可文件。

### 打包 Windows 发行版

运行 [`.\tools\PackRelease.ps1`](./tools/PackRelease.ps1) 可同时生成 Windows x64 压缩包、源码包和两者的 SHA-256 校验文件。打包脚本会从已配置的游戏目录更新图标，也可预先运行 `.\tools\ImportGameIcon.ps1 -Executable <游戏主程序路径>`。Windows 包含界面、四个离线资源生成工具、相关许可及 MPL 对应源文件。发行包不包含本机提取的地图、物品图标、游戏存档或备份。首次运行时会尝试从本机游戏读取界面图标。

## 操作支持

| 页面 | 操作 |
| --- | --- |
| [MOD 管理器](#mod-管理器) | 查找游戏和 DMM，匹配 Nexus 项目，预览、安装、更新、诊断、禁用和还原 MOD 与加载器。 |
| [游戏优化](./docs/graphics.md) | 根据当前显卡、处理器、内存、专用显存、分辨率和 DLSS 能力生成建议。可切换显卡、画质偏好和目标帧率，查看差异、应用或按时间恢复。 |
| 地图探索 | 移动玩家、设置导航、编辑地点发现、传送点与迷雾。支持首领遭遇和复战标记、可缩放缩略图、画笔、矢量蒙版及补全旧版传送点记录。 |
| 任务 | 在任务树上右键查看详情，长按左键连线完成同组任务。列表支持任务、目标、阶段和挑战筛选，以及可用检查点的重启、回退和跳过。 |
| 背包 | [从游戏日志找回物品](#从游戏日志找回物品)，复原可核实的镶嵌。分别向随身背包和个人仓库添加或删除物品，编辑数量，调整背包总容量。可直接修改已有装备，也可[定制新装备](#装备属性)并预览加成。 |
| 仓储 | 管理多座仓库，登记缺失仓库，跨仓转移物品，编辑马车和船只的货舱并装卸货物。 |
| 装备与伙伴 | 增删马车和船只，编辑载具属性和装备。按角色、坐骑或宠物换装，增删坐骑和宠物，调整技能与属性，管理佣兵成长、招募、解雇和外观。 |
| 知识 | 按 13 个大类浏览知识树，可逐项编辑、连线选取、批量习得、遗忘、满级或清除新标记。另有独立的隐藏知识页。 |
| 生活与图鉴 | 修改角色生命值与 MP、装备染色、NPC 好感度、羁绊、知识话题、钓鱼纪录、池塘和昆虫箱、收藏、家具、教学指南与提示记录、制作设施、矿点和分类知识。可从制作手册补齐缺料。 |
| 自建房 | 调整现有住宅家具。扩展模式下可激活地块、创建自由布局、摆放与复制家具、铺路、修改房间和墙面、旋转及导入导出布局。 |
| 技能树 | 切换克里夫、翁卡和德米安，缩放技能树，单独调整技能、标记观察习得，或按角色一键满级、重置技能。 |
| [研究树](#研究项目与领地管理) | 编辑 6 所研究机构的 44 个项目，以及嘟嘟鸟系列的 31 项制作知识。查看前置关系、线索及制作材料，支持分支与整树操作。 |
| [领地](#研究项目与领地管理) | 编辑贡献度、分区通缉、营地、名下产业与经营知名度、王室贸易、遗迹和建筑解锁及敌对占领。 |
| 全部字段 | 展开主存档和配套文件的区块、对象、列表及数组，搜索字段和原始类型，编辑数字、向量、文本、布尔值、十六进制数据和 JSON。世界时间每次可向前推进 1–720 个整数小时。 |

### Features

| Tab | What you can do |
| --- | --- |
| [Mods](#mod-manager) | Locate the game and DMM, link Nexus pages, review files, install, update, diagnose, disable and restore mods and loaders. |
| [Graphics](./docs/graphics.md) | Preview settings for this PC using the CPU, GPU, RAM, dedicated VRAM, resolution and DLSS features. Compare changes, choose a target, apply the profile or restore a backup. |
| [Map](#map-controls) | Move the player, set destinations, find boss encounters and rematches, edit discoveries and repair incomplete waypoints. Use the zoomable minimap, area controls, [brush and vector masks](#brush-and-vector-masks). |
| [Quests](#quests-and-challenges) | Right-click a quest node for details or hold and drag to complete a range. Filter objectives, stages and challenges in list view and preview supported checkpoint actions. |
| [Inventory](#inventory-and-personal-storage) | [Recover lost items and socketed gear](#recover-items-from-game-logs). Add and remove items in your inventory or personal storage, edit quantities and change inventory capacity. Edit existing equipment or [customize new gear](#equipment-attributes) and preview stat changes. |
| Storage | Register missing stores, manage stock, transfer stacks and edit, load or unload vehicle cargo. |
| [Gear & Party](#managing-companions) | Add and remove wagons and ships, edit vehicle stats and change parts. Equip heroes, mounts and pets. Add or remove animals and edit their abilities and stats. Manage mercenary recruitment, dismissal, progression and outfits. |
| [Knowledge](#knowledge-and-character-skills) | Inspect 13 journal branches or the separate hidden tree. Drag across dots to learn, forget or maximize a range. Edit individual entries or clear new flags by category. |
| Life & Journal | Edit HP and MP, gear dyes, NPC friendships, bonds and topics, fishing records, camp fish and insects, collections, housing entries, guides, tip history, crafting stations, mining sites and grouped knowledge. Add missing recipe ingredients. |
| Housing | Move existing furniture. In DLC mode, activate plots, start free construction, add or duplicate decorations, paint paths, edit room and wall finishes, rotate, import and export layouts. |
| [Skills](#knowledge-and-character-skills) | Switch between Kliff, Oongka and Damiane. Zoom the skill tree, adjust ranks, mark skills as observed, or maximize and reset skills for one character. |
| [Research](#research-and-territory) | Edit 44 projects at six institutes and 31 Kuku entries. Review prerequisites, clues and ingredients, or change a branch or an entire tree. |
| [Territory](#research-and-territory) | Edit contribution, bounties, camp, estates, business renown, Royal Trading, ruins, buildings and hostile occupation. |
| [All Fields](#advanced-editing) | Explore blocks, objects, lists and arrays in both save files. Search by field name or raw type. Edit numbers, vectors, text, booleans, hex data and JSON. Advance the world clock by 1–720 whole hours at a time. |

See also [Save slots](#save-slots), [Session history](#session-history) and [Backups and recovery](#backups-and-recovery).

### 游戏优化与独立安装 / Graphics and optional installation

1. 进入「游戏优化」。没有跑分报告时可以直接离线估算，或开启「联网查分」在本机匹配 [CPU-Z 单线程](https://valid.x86.fr/bench/1)、[UL 3DMark](https://benchmarks.ul.com/compare/best-gpus) 和 [NVIDIA DLSS](https://www.nvidia.com/en-us/geforce/technologies/dlss/) 公开资料。界面标明参考分和本地报告。硬件型号及存档不会上传。
2. 「目标帧率 → 自动」旁会显示预估目标。手动选择其他帧率时仍能看到自动推荐值。出现「预估无法达成」时，检查 GPU、CPU、显存或内存提示。点「预览建议档位」只重新估算。先在游戏内保存一次设置，完全退出后再点「一键优化」。编辑器只调整游戏自带的画质选项，保留输出分辨率和系统设置。估算值不能保证实际帧率。要回退，选择备份时间并确认「恢复配置」，这会还原当时整份游戏设置。
3. **一键优化不会安装插件。** 可选的第三方 DLSS 5 神经渲染模组仅在单独确认后按需下载或从指定文件夹安装。当前支持的组合限 GeForce RTX 50 系列。仅限离线使用，尚未实机验证。组件来源、版本校验和卸载规则见[双语指南](./docs/graphics.md)。

1. Open **Graphics**. Use the offline hardware estimate or opt in to public CPU-Z, UL and NVIDIA lookups. Pywel matches models locally and distinguishes local benchmark reports from same-model reference scores. It sends neither device IDs nor saves.
2. **Auto** shows its estimated target even if a manual target is selected. If the target appears out of reach, check the listed GPU, CPU, VRAM or RAM limits. **Preview alternative** only recalculates the plan. Review the changes, save settings once in game and exit before selecting **Optimize**. Estimates do not guarantee frame rates. The output resolution and system settings stay unchanged. Select a backup and **Restore** to recover the entire settings file.
3. **Optimization installs no plug-ins.** The optional third-party DLSS 5 mod for GeForce RTX 50 series downloads or imports its components only after separate confirmation. Use offline. In-game loading has not been verified. See the [bilingual guide](./docs/graphics.md) for sources, hashes and removal.

### NPC 好感度与话题 / NPC friendship and topics

进入 **生活与图鉴 → 好感度与羁绊**，启用 DLC 后也可从「未知征途」进入。点击姓名或右键查看详情。目录沿用 NPC 服装的分类，女巫、首领、剧情人物、灰鬃与佣兵等标签允许重叠。本体列出 4,566 个模板，含 DLC 共 4,720 个。页面分别显示模板数和当前存档中的记录数。

| 要做的事 | 操作 |
|---|---|
| 查找同名人物 | 搜索中英文姓名、内部代码或图鉴分类。用 `#3007` 精确匹配人物，用 `@16` 指定场景个体。`K#` 后接知识编号可查相关 NPC。 |
| 修改现有记录 | 拖动滑块或输入 0–100 的整数，再点「应用」。个人记录与能唯一对应的场景副本一起更新。普通场景个体独立保存。羁绊按可操作角色区分，仅支持提高已有值。 |
| 首次建立 | 支持的 2.07 存档可为个人型 NPC 建立 1–100 的记录，须单独确认。只有奖励标记、身份冲突或结构不完整的记录受到保护。 |
| 等待出现 | 如果普通 NPC 尚未在存档中生成个体，可按模板保存本地预设。出现后重新读档，在「本地预设」中找到对应编号，点「填入预设」后再应用。预设按本体和 DLC 分开，保存在编辑器本地，不随存档撤销。 |
| 重置每日互动 | 「每日互动」仅列出有计数的场景互动、动作互动、交谈、分享知识和赠礼。勾选要清零的项，保留时间戳、好感度和剧情标记。 |
| 修改知识分享 | 在「有知识话题」中查看游戏生成的候选列表。相同人物编号共用话题。可逐槽替换已有内容，保留刷新时间、空位和未知记录。也可单独习得缺少的可见知识。 |

**建议另存到新槽位。** 首次建立个人记录和替换分享话题均为实验功能，游戏可能重算或忽略。编辑器不会生成场景人物、触发奖励、推进剧情或更改婚姻状态。目录根据本机角色表和实际存档结构整理。公开数据库的[人物分类](https://crimsondesert.gaming.tools/zh-hans/people)可作查找参考，图鉴人物和场景个体并非一一对应。

Open **Life & Journal → Friendship & bonds** or the DLC page. Select a name or right-click for details. The same overlapping groups as NPC outfits include witches, bosses, story characters, Greymanes and mercenaries. The directory covers 4,566 base templates or 4,720 with the DLC. The number of saved relationships is shown separately.

- Search a name, internal code or group. Use `#3007` for an exact character, `@16` for a field instance or `K#` followed by a knowledge ID. Linked journal entries open directly in the knowledge tree.
- Set friendship to an integer from 0 to 100. A personal value updates its matching field copies. Independent instances retain separate values. Only existing player-specific bonds can be raised. Reset individual daily interaction counts without changing timestamps or story flags.
- Supported 2.07 saves allow a confirmed first personal value of 1–100. For an ordinary NPC with no saved instance, store a local preset. Once the NPC appears, reopen the save and use **Local presets → Fill from preset → Apply** for the correct instance. Presets are stored per content mode outside save history.
- **With topics** shows existing lists shared by character ID. Replace an occupied slot or learn missing visible entries as a separate action. Empty slots, unknown keys and refresh times are preserved. First personal records and topic replacement are experimental. Save to a new slot. The game may refresh or ignore the values. These edits leave spawning, rewards, quests and marital state to the game.

**教学提示记录 / Tip history**　「教学指南」负责图鉴登记。「教学提示记录」单独控制已显示标记，包含临时弹窗，支持单条及跨页筛选批量修改。重置后仍需满足游戏触发条件。任务知识归入「生活与图鉴」的分类知识，修改它不会完成任务。

**Play Guide** controls journal registration. **Tip history** separately manages shown flags, including temporary popups. Edit one record or all filtered results across pages. Reset tips still require their in-game triggers. **Quest knowledge** edits journal entries without completing quests.

### 生活、制作与住宅 / Life, crafting and housing

- **背包 → 嘟嘟鸟铁锅**。选择铁锅或使用物品添加区的快捷按钮，按游戏容器规则筛选可接收的 133 种物品。风险物品仍需逐次确认。
- **生活与图鉴 → 制作手册**。选择配方变体、替代材料和 1–100 份。只补随身背包的缺口，重复材料合计，已有材料不会被消耗。空间不足、锁定堆叠或风险物品缺口会阻止整批添加。补料可整批撤销和恢复，不会直接合成或解锁工匠。仅有文字说明的手册供查阅。
- **生活与图鉴**。教学指南和分类知识支持按筛选结果跨页批量操作。钓鱼纪录和装备染色首次建立结构仅对受支持的 2.07 存档开放，属于实验功能。营地池塘与昆虫箱需有可识别的记录。人物上限、领取事件与任务脚本仍由游戏决定。
- **自建房**。在已有住宅移动家具时使用世界坐标。扩展地块的自由布局使用局部坐标，可绘制 56 × 48 格小径、更换房间地板、吊顶和墙两面材质，或将整体旋转 180°。仅空地可切换为自由建造。导入会替换目标布局，建议先导出原布局并另存新槽位。编辑器不检查游戏里的碰撞和承重。

- **Inventory → Kuku Pot**. Use the pot or the add-item shortcut. The container accepts 133 item types. High-risk additions still require individual confirmation.
- **Life & Journal → Crafting manuals**. Pick a variant, material alternatives and 1–100 batches. Pywel combines identical ingredients and adds only shortages in the carried bag. Insufficient space, locked stacks or missing restricted items block the batch. Undo or redo the whole addition at once. No items are consumed, no output is crafted and no artisan is unlocked. Text-only manuals are for reference.
- **Life & Journal**. Guide and knowledge batches include all filtered pages. Adding the first dye or fish-size record is experimental on supported 2.07 saves. The camp pond and insect enclosure require recognized records. Stat limits, rewards and script triggers remain under game control.
- **Housing**. Existing home furnishings use world coordinates. DLC free-build plots use local coordinates and support a 56 × 48 path grid, floor, ceiling and two-sided wall finishes, plus 180° rotation. Convert only empty plots. Export before replacing a layout and save to a new slot. Collision and structural support are not simulated.
### 任务与挑战

任务树用圆点表示任务。右键查看详情和目标分支。在起点按住鼠标左键约 0.3 秒，再拖到同组的终点并松开。正向和反向均包含首尾两项，按日志顺序预览目标与阶段。确认后整段记为一次操作。受限分支和仅支持单项编辑的任务不强行批量完成。
先选择任务、目标、阶段或挑战，再检查右侧可用状态。支持新增的记录可设为「进行中」或「已完成」。检查点操作会先列出受影响的进度。重启会重新开始当前目标，回退会清除检查点之后的相关进度，跳过会尝试激活后续内容。直接设置完成状态不会触发剧情脚本或补发奖励。

#### Quests and challenges

Each dot represents a quest. Right-click for details and branches. Hold the left mouse button on the first dot for about 0.3 seconds, then drag to another dot in the same group. Both endpoints are included in journal order, in either direction. Review the objectives and stages, then confirm once to record one operation. Restricted branches and single-edit entries remain protected.
Select a quest, objective, stage or challenge to see the available states on the right. Where the editor supports creating a record, you can set it to **In progress** or **Completed**. Review the affected progress before applying a checkpoint action. **Restart** starts the current objective again. **Roll back** clears related progress made after the checkpoint. **Skip** attempts to activate the next content. Setting a record to **Completed** directly does not run story scripts or grant missed rewards.

### 地图操作

- 在主图上滚动滚轮或点右侧 **＋ / −** 缩放。拖动平移。右下角缩略图支持点击、拖动和滚轮，金色矩形代表当前视野。右侧准星返回角色位置，四角图标显示全图。
- 红色箭头表示存档中的角色位置，旗帜表示游戏目的地。绿色对勾表示对应记录已发现或已习得。点击数字可展开重叠点位。搜索会跨图层查找，仍受已发现或未发现筛选影响。
- 点空白处或已有标记可编辑坐标并设置游戏导航目的地。右键或「添加标注」只创建编辑器本地标注。标注保存在本机 WebView2 数据目录，按原存档路径区分，不随导出副本转移。按 **Esc** 退出选点。
- 「玩家位置」显示存档原坐标。在地图上点选位置或修改 X、Z 后，自动用 [地形高度表](./world/ground.md) 计算 Y。点「预览位置」定位，核对后选「设为玩家位置」或「应用玩家位置」。仅支持当前模式主世界的有效陆地坐标。水域及无高度数据的区域不能移动。地形高度无法识别桥面、楼层、洞穴和空中平台，陡坡附近请另选平地。手动 Y 仅用于导航和标注。设为目的地不会移动角色。
- 迷雾显示可选「覆盖」「阴影」「不显示」。覆盖用不透明灰色遮住未探索地表，点位仍在上层。阴影为半透明。三档都只改变显示。「揭开全部迷雾」会修改存档。
- 「范围模式」以最初选中的地点为圆心，可选 50、100、250 或 500 米半径。揭开或恢复迷雾与传送点按钮相互独立。分别勾选阿比斯痕迹、阿比斯标石或两者，再选择「启用」「禁用」或「反向」。反向把已启用与未启用的状态互换，不受当前可见图层筛选影响。
- **阿比斯痕迹**按客户端的场景与知识映射处理，本体 266 处，含 DLC 共 293 处。单点、画笔和范围启用会同时检查知识与场景定位。保留原有有效定位，缺失时按存档样本推定补入局部偏移。该偏移已通过文件回读，仍需在游戏内验证。
- **阿比斯标石**本体 101 处，含 DLC 共 130 处。启用会完成相应挑战，可能推进谜题。禁用只移除发现记录，保留已完成的挑战。范围操作独立于迷雾。
- 若旧版改过的痕迹在游戏里仍未激活，打开「补全传送点」，检查并确认选项。按钮仅在有待补记录时显示。标石默认不选，勾选前请确认是否愿意完成挑战。建议另存新槽位后进游戏验证。
- **首领**图层区分遭遇与复战地点，支持查看详情和导航。它们是固定场景或复战入口，不跟踪实时位置。
- 地图资源与坐标细节见 [地图说明](./world/README.md)。中英文名称、图标和数据更新方法见 [本地目录说明](./catalog/README.md)。

#### Map controls

- Scroll over the main map or use **+ / −** to zoom. Drag to pan. Click, drag or scroll on the minimap in the lower right. Its gold rectangle outlines the current view. The crosshair centers the map on the player, and the four-corner icon fits the whole map on screen.
- The red arrow shows the saved player position. The flag marks the in-game destination. A green check means a location was discovered or its knowledge was learned. Click a numbered cluster to see overlapping markers. Search spans all layers and honors the **Discovered** and **Undiscovered** filters.
- Click a marker or an empty spot to edit coordinates and set a navigation target. Right-click or choose **Add pin** to place a pin visible only in Pywel. Pins stay in the local WebView2 data directory, keyed by the original save path. Exporting a copy does not transfer them. Press **Esc** to leave selection mode.
- **Player position** shows the saved coordinates. Pick a point or change X or Z to calculate Y from the [terrain height table](./world/ground.md). Click **Preview position** to check the location, then choose **Move player here** or **Apply position**. Movement requires valid land coordinates on the active world map. Water and areas without height data are unavailable. The terrain model excludes bridges, building floors, caves and floating platforms. Choose level ground away from steep slopes. Manual Y values work only for navigation and pins. Setting a destination leaves the player in place.
- **Cover** hides unexplored terrain under opaque gray while keeping markers visible. **Shadow** uses translucent shading. **Off** hides the overlay. These modes only affect the display. **Clear all fog** changes the save.
- **Area controls** use the originally selected point as the center. Choose a radius of 50, 100, 250 or 500 meters. The fog and waypoint controls work independently. Select **Abyss Nexuses**, **Abyss Cressets** or both, then **Enable**, **Disable** or **Invert**. Inverting switches enabled points off and disabled points on, even on hidden layers.
- **Abyss Nexuses** pair scene positions with knowledge for 266 base-game sites or 293 with DLC. Single, brush and area actions preserve valid pivots and fill missing ones with a local offset inferred from saves. The file round-trip was verified. In-game activation still needs confirmation.
- **Abyss Cressets** cover 101 base-game sites or 130 with DLC. Enabling a Cresset completes the linked challenge and may advance a puzzle. Disabling it removes discovery but keeps completed challenges. Area changes are independent of fog.
- For sites changed with an older build, use **Complete waypoints** when incomplete entries are detected. Cressets are opt-in. Review their challenges and verify with a new save slot.
- **Bosses** have separate encounter and rematch locations for details and navigation. The markers show fixed sites. They do not track live enemies.
- See the [map notes](./world/README.md) for resources and coordinates and the [local catalog guide](./catalog/README.md) for names, icons and data updates.

### 画笔和矢量蒙版

1. 在「地图探索」左下角进入「迷雾编辑」。删除会揭开覆盖区域，添加会恢复迷雾，反相会翻转区域内各格的当前状态。存档的最小迷雾单元为 10 米。用顶部「原图」对照，点「着色」开关预览提示。
2. 画笔半径为 10–1,000 米。按住左键连续绘制，松开记为一笔。同一笔经过同一格多次也只处理一次。可用 **[** 和 **]** 改变半径，按住空格拖动或用鼠标中键平移，滚轮缩放地图。
3. 要沿路线启用传送点，请在下笔前勾选「激活沿途传送点」，选好痕迹和标石类别。按笔迹实际扫过的范围计数。取消勾选只影响之后的笔迹。「清空列表」仅清除待激活点位。
4. 在「矢量蒙版」中点击「导入单色 SVG」，或把文件拖到地图上。可以多选，每份文件变为一层。也可先试用内置的圆形、方形和菱形。导入前可查阅[矢量图兼容要求](#矢量图兼容要求)。
5. 拖动图形移动，拖角或按住 **Ctrl** 滚动滚轮缩放，拖动顶部圆点旋转。取消「锁定比例」可分别调整宽、高，各为 10–48,000 米。按 **Delete** 删除选中图层。最下方的可见图层作为底图，向上依次执行并集、减去、交集或排除重叠。选择反相时，合并区域内每格只翻转一次。
6. 蒙版叠在笔迹上方。点「合并到画布」固定效果，便可在其上继续绘制。预览期间可从「绘制记录」单独取消或恢复笔迹、移动、缩放、旋转和合并操作。
7. 点「应用修改」会合并剩余蒙版，返回编辑器。每笔和每次产生改动的蒙版合并各记一条会话记录，包含合并时的最终位置和尺寸。存档只保存结果，不保存矢量图层。导出、写入或恢复备份前请先应用或退出迷雾预览。

#### Brush and vector masks

1. Open **Map** and click **Edit fog** in the lower left. **Remove** reveals the selected area, **Add** restores fog, and **Invert** toggles each selected cell. Each cell measures 10 × 10 meters. Use **Original** to compare with the saved map and **Highlight** to toggle the change overlay.
2. Choose a brush radius from 10 to 1,000 meters. Hold the left mouse button to paint and release it to finish one stroke. A stroke affects each cell only once, even if you pass over it repeatedly. Use **[** and **]** to resize the brush. Hold **Space** and drag, or drag with the middle mouse button, to pan. Scroll to zoom.
3. To activate waypoints along a route, turn on **Activate waypoints along strokes** and choose the waypoint types before painting. Only points swept by the brush count. Turning the option off affects future strokes. **Clear list** clears only the queued waypoints.
4. In **Vector masks**, click **Import monochrome SVG** or drag files onto the map. Each file becomes a separate layer. You can also start with a circle, square or diamond. Check the [SVG compatibility requirements](#矢量图兼容要求) before importing.
5. Drag a shape to move it. Drag a corner or hold **Ctrl** and scroll to resize it. Drag the top handle to rotate. Uncheck **Lock ratio** to set width and height independently from 10 to 48,000 meters. Press **Delete** to remove the selected layer. The lowest visible layer is the base. Layers above it combine in order using **Union**, **Subtract**, **Intersect** or **Exclude overlap**. **Invert** toggles each cell in the combined selection once.
6. Masks sit above brush strokes. Click **Merge layers** to apply their effect to the canvas and paint over it. While previewing, open **Edit history** to disable or restore individual strokes, moves, resizes, rotations and merges.
7. **Apply changes** merges any remaining masks and returns to the main editor. Each stroke and each merge that changes the map gets its own session history entry. A merge uses the masks’ final positions and sizes. The save stores only the resulting changes. Apply or exit the fog preview before exporting, saving or restoring a backup.

### 背包与个人仓库

- **查找物品** 支持中英文简称、内部名称和编号。搜索「摩斯肯分身」或「摩斯肯上/下半身分身」可找到上半身 `#410011` 和下半身 `#410012`。当前物品栏未持有时，点击「查看目录匹配」可保留关键词切换到完整目录。首批结果不足以出现滚动条时，列表会自动加载下一批，放大窗口或更改筛选后也会重新检查。
- **按物品组搜索** 例如「武器 摩斯肯」「臂铠 摩斯肯」和「损坏的装备」。分类菜单列出常用组，其余组可直接输入中文或英文。换物品栏时保留关键词，重新打开添加页时清除旧筛选。物品可属于多个组，是否可穿戴、写入仍按原有规则判断。
- **按链接定位** 从 [gaming.tools 物品库](https://crimsondesert.gaming.tools/zh-hans/items/) 复制单件物品的详情页链接，粘贴到搜索框。编辑器仅在本地匹配链接中的内部名称，不会访问网站。分类页链接不适用。当前模式无对应记录时，可核对游戏版本及 DLC 设置。
- **查看大图** 右键点击任一物品卡片，或点击详情区的物品图。使用滚轮或加减按钮缩放，放大后拖动查看，双击复位，按 Esc 关闭。预览不会选中另一件物品，也不会提交编辑。优先显示本机游戏提供的大图，缺失时显示缩略图或无图提示。
- **实验性 · 含废案** 会列出原先没有添加标记、但符合普通物品记录格式的条目。可搜「废案」或「测试」。这些条目也包含任务道具和未验证物品。**使用试加前请备份，另存新槽位。** 游戏可能忽略物品、影响任务或无法读档。
- **收藏箱** 只能逐件放入未持有的收藏品，不自动习得知识。尚未开放收藏箱、已有重要文件冲突或不支持任务文件时会阻止写入。直接把收藏品试加到普通物品栏不会登记收藏进度。
- **原只读及剧情物品** 在添加页筛选「原只读 · 高风险」「旧版条目 · 高风险」或「剧情与任务物品」。选择数量，点击「试加」，核对目标、编号和数量。每次点击 **无视风险继续添加** 后才会暂存，取消不会修改存档。支持背包和个人仓库。原属任务物品栏的条目，在存档已有该栏时还可选「添加到任务物品」。
- **风险提示** 添加物品不会推进任务或自动习得知识。请先备份并保存至新槽位。重复物品可能卡住剧情，特殊容器、充能、冷却或旧版记录可能无法正常显示、被游戏移除或导致读档失败。已有的任务收藏品不能重复添加。未知编号、格式冲突、容量不足及本体模式下的 DLC 内容仍受限制。
- **随身背包** 在右上角调整总格数，基础 50 格，最高 240 格。最低可选值还要容纳已有物品的占用格数和最靠后的物品位置。
- **个人仓库** 单独显示已用格数，空仓时也能选择。仓库可用容量随营地扩建变化，编辑器仅校验 1,000 格上限，请按游戏内实际开放格数添加。缺少仓库记录时，可通过 **仓储 → 添加仓库** 登记。
- **佣兵携带** 的物品不支持修改数量或删除。

#### Inventory and personal storage

- **Find items** by abbreviated Chinese or English name, internal name or ID. Search for “Muskan Clone” to find the upper and lower body clones (`#410011` and `#410012`). Choose **Catalog matches** to keep the query and see items outside the current inventory. When the first batch fits without a scrollbar, the grid loads more automatically. It checks again after resizing or filtering.
- **Search across item groups** with queries such as “Gauntlet Muskan” or “Damaged Gear”. The category menu lists common groups. You can search all other group names in English or Chinese. Switching inventories retains the query. Reopening the add panel clears old filters. Additional group matches leave equip and write restrictions unchanged.
- **Find an item by URL** by pasting a single item link from [gaming.tools](https://crimsondesert.gaming.tools/zh-hans/items/) into the search field. The editor compares the internal name locally, without contacting the website. Category URLs do not identify individual items. If a link has no match, check your game version and DLC mode.
- **Enlarge an image** by right-clicking any item card or clicking its image in the details panel. Use the wheel or zoom buttons, drag to pan, double-click to reset and press Esc to close. The selection and pending edits stay in place. The viewer uses the larger local image when available, falls back to the thumbnail and indicates when neither exists.
- **Experimental / unused** shows previously excluded items with a standard inventory layout. Search **unused** or **test**. Some are quest items or unverified records. **Back up and save to a new slot before testing.** The game may ignore an item, break a quest or fail to load the save.
- **Collection box** accepts one missing item at a time without granting knowledge. A locked box, conflicting important documents or unsupported quest records block the edit. Adding a collectible directly to a regular bag does not register it in the collection.
- **Formerly read-only and story items** are available through the **Formerly read-only / high risk**, **Archived / high risk** and **Story & quest items** filters. Choose a quantity and select **Try add**. Check the destination, ID and quantity, then select **Ignore risks and add anyway** for each addition. Cancel leaves the session unchanged. Choose Inventory, Personal Storage or, for native quest items in saves with that container, **Add to Quest Items**.
- **Back up and save to a new slot.** Adding an item does not advance quests or grant knowledge. Duplicates can block progression. Items with special storage, charges or cooldowns and archived records may be invisible, disappear or cause load failures. Duplicate quest collectibles, unknown IDs, incompatible formats, insufficient capacity and DLC items in base mode remain restricted.
- **Inventory** starts with 50 slots and supports up to 240. Click **Adjust capacity** in the upper right. The minimum must cover both the number of occupied slots and the position of the last item.
- **Personal Storage** has a separate usage count and can be selected even when empty. Camp upgrades determine the capacity available in the game. Pywel checks only the 1,000-slot ceiling, so keep additions within your unlocked capacity. Use **Storage → Add storage** to register a missing store.
- **Mercenaries** lists items carried by mercenaries. You cannot change their quantities or delete them.

### 从游戏日志找回物品

1. 打开可能丢失物品的槽位，在 **背包 → 找回物品** 选择 **自动匹配**。编辑器读取当前存档的物品通知、失物和扣减记录，并在本机查找可识别的物品日志。可以按中英文名称、镶嵌物或 `#编号` 搜索。
2. 对照来源包括此槽位最近的 32 份编辑器备份与特典保护副本，以及同一游戏账号下的其他槽位。自动匹配跳过时间较新的存档，优先选能核实日志的记录。也可以指定一份旧档，或选择 **仅查看日志**。独立导出的存档不会扫描旁边的其他槽位。
3. **日志** 显示可供确认的线索。镶嵌物需与对照存档中同一件装备的编号和原插槽顺序相符，且持有量确实减少。**恢复原镶嵌** 只填空槽，保留其他镶嵌。普通物品可选数量，补到背包或个人仓库。只有外部移除记录且不含数量时，最多补发一件。可识别的单件装备可保留基础属性，重新生成的物品使用新编号，不复制染色和镶嵌物。
4. **差异** 表示持有量下降，可能源于正常消耗、出售或不同周目。编辑器会合计各容器、装备、伙伴、载具及镶嵌物，另列商人回购数量。单独的获得通知、缺少编号的移除事件都不能证明丢失。没有可靠线索时，请在游戏内核对物品和回购记录。
5. 确认后一次找回记为一步操作，可以撤销。核对结果后退出游戏，建议先 **保存至新槽位**。扫描和预览不会改写存档。确认前如果对照文件或对应的外部记录已变化，请重新扫描。

外部扫描只读取 `%LOCALAPPDATA%\Pearl Abyss\log` 和已配置游戏 `bin64` 下名称可识别的日志文件，支持文本、CSV 和逐行 JSON 等格式。必须有明确的移除事件和物品编号。最多扫描 64 个文件，每个文件最多 2 MiB，总计 12 MiB。日志可能来自不同存档，无法保证找回所有物品。

#### Recover items from game logs

1. Open the affected slot, choose **Inventory → Recover items** and start with **Automatic**. Search by item name, inserted Abyss Gear or `#ID`. Pywel reads the current save’s item history and scans recognized local log files.
2. Pywel compares up to 32 backups for this slot, including Reward Guard snapshots, and other slots in the same game profile. Automatic matching skips newer saves and favors a reference that corroborates the logs. You can also select a specific save or **Logs only**. Standalone copies do not scan neighboring slots.
3. Under **Logs**, review the evidence. **Restore sockets** requires the same equipment instance, matching gear order and a drop in the total count. Only empty sockets are filled. Choose a quantity and destination for ordinary items. If a removal log is the only evidence and lacks a count, at most one replacement is offered. A uniquely matched piece may retain supported basic stats. Newly created gear gets a new ID and omits dyes and inserted gear.
4. **Changes** shows lower counts across inventories, equipment, companions, cargo and sockets. Sales, normal consumption and different playthroughs may explain a difference. Check merchant buyback separately. A notification alone or an entry without an item ID cannot confirm a loss.
5. Each confirmed recovery is one undoable action. Review the result, close the game and use **Save to New Slot**. Scanning and previewing do not write saves. Rescan if the comparison file or log entry changes.

External scanning checks recognized text, CSV and line-delimited JSON logs in `%LOCALAPPDATA%\Pearl Abyss\log` and the configured game’s `bin64`. It requires a removal event and an explicit item ID. Limits are 64 files, 2 MiB per file and 12 MiB total. Logs may cover other saves and may be incomplete.

### 实验性坐骑 / Experimental mounts

在 **装备与伙伴 → 坐骑 → 添加** 的类型菜单中选择 **实验性坐骑**。本机目录中有 177 匹马、11 个特殊坐骑和单列的 **黄金之星**（`#60007`）。实际名单按本体或 DLC 模式及已登记的唯一伙伴过滤。

黄金之星在游戏数据中是首领，没有常规坐骑登记、装备栏和骑乘技能。试加只写入一条未召唤的伙伴记录，不能保证在游戏中出现或骑乘。游戏可能移除记录或无法载入存档。**先备份，再保存至新槽位**。

In **Gear & Party → Mounts → Add**, choose **Experimental mounts**. The tested catalog includes 177 horses, 11 special mounts and a separate entry for **Golden Star** (`#60007`). The list respects your content mode and hides unique companions you already own.

Golden Star is a boss with no standard mount registration, equipment slots or riding skills. The editor can add an unsummoned roster entry. Summoning and riding are unverified. The game may remove the entry or fail to load the save. **Back up first and use Save to New Slot**.

### 装备属性

1. 修改已有装备时，在「背包」中选中随身背包、个人仓库或「已装备」中的单件装备，点击右侧「编辑装备属性」。
2. 新增装备时，先选目标物品栏，再点击左下角的添加按钮。选中武器、盔甲等装备，点「定制属性并添加」。普通「添加」仍会使用默认属性。一次添加多件时，每件使用相同配置，各占一格，之后可以单独修改。
3. 在面板中调整强化等级、耐久度、锋利度和物品锁定状态。强化与插槽按装备分别判断。耐久度和锋利度显示存档原值，允许输入 0–65535 的整数。65535 是新物品的默认耐久值，游戏对不同装备的实际生效范围可能不同。
4. 支持镶嵌的装备可按名称、编号或效果搜索兼容的阿比斯齿轮。选择插槽后点击齿轮即可镶嵌或替换。要关闭已有齿轮的插槽，请先点「卸下」，然后调整已开插槽数。这些操作直接改变镶嵌记录，不会增减背包中的散装齿轮。
5. 点击「应用属性」或「添加到随身背包／个人仓库」后，整次提交记为一次操作。取消会放弃面板中的修改。建议使用「保存至新槽位」在游戏内确认效果。

**属性预览** 根据装备型号、强化等级和齿轮的固定加成显示攻击力、防御力、暴击率等级、攻击速度等级和移动速度等级。旁边的差值相对于打开面板时的配置。存档没有可独立填写的攻防数值。被动效果等级单独列在齿轮旁，未计入固定值，实际角色面板还受技能和其他装备影响。预览数据缺失时仍可调整已支持的存档字段。旧版升级可按[本地数据说明](./catalog/README.md)单独生成预览表。

#### Equipment attributes

1. To edit an existing item, open **Inventory** and select a piece of gear in **Inventory**, **Personal Storage** or **Equipped**. Click **Edit equipment** on the right.
2. To add gear, select the destination and click the add button in the lower left. Choose a weapon, armor or another supported item and click **Customize and add**. The regular **Add** button uses default attributes. When adding multiple copies, each gets the same initial settings, occupies its own slot and can be edited separately.
3. Adjust the refinement level, durability, sharpness and item lock. Refinement and socket limits are checked independently for each item. Durability and sharpness are raw integers from 0 to 65,535. New items default to 65,535 durability. The range that actually takes effect in the game may vary by item.
4. For equipment with sockets, search compatible Abyss Gear by name, ID or effect. Select a socket and click a gear to insert or replace it. To close an occupied socket, click **Remove** first, then reduce the open socket count. Editing socket records leaves loose Abyss Gear in your inventory unchanged.
5. **Apply changes**, **Add to Inventory** and **Add to Personal Storage** each create one history entry per submission. **Cancel** discards the changes in the panel. Use **Save to New Slot** to check the result in the game.

**Stat preview** shows Attack, Defense, Critical Rate Lv., Attack Speed Lv. and Movement Speed Lv. based on the item, its refinement level and fixed gear bonuses. The number beside each stat shows the change since you opened the panel. Attack and defense have no independent fields in the save. Passive effect levels appear beside each gear and are excluded from the fixed totals. Skills and other equipment also affect the character’s stats in the game. You can still edit supported fields if preview data is missing. When upgrading, you can [regenerate just the preview table](./catalog/README.md).

### 知识和角色技能

**知识树**沿用任务页的圆点和连线，默认按游戏中的[分类层级](./catalog/knowledge-groups.md)展开。左侧选择大类，中间展开子类，点圆点查看知识等级及相应的游戏说明，右键修改。未习得的说明默认折叠。可从关联人物进入好感度，从有配方的制作手册查看材料。「列表」保留原表格和其他地图记录。

- 本体图鉴有 4,007 项，含 DLC 有 4,601 项。输入名称、分类或 `#编号` 查找。可以只看未习得、未满级、已满级或带有新标记的条目。清除新标记不会改变知识等级和学习来源。
- **连线选取** 长按左键约 0.3 秒，拖到同一分支的另一个圆点。正向、反向均可。松开后预览并选择操作。只处理两端及其间的可见节点。按 **Esc**、离开分支松开或取消预览会放弃修改。
- **按分类修改** 右栏路径可切换大类、任意一级子类和全部图鉴。批量按钮包含下级和筛选外的条目。「仅未知征途」会缩小批量范围。「其他地图记录」不参与批量操作。
- **隐藏知识** 另列 2,832 条内部记录，含 DLC 为 3,038 条。关联技能或地图状态的条目引导至专用编辑页。其余 1,602 / 1,720 条可在风险确认后逐项、按分支或连线修改。隐藏项不参加普通图鉴的全选。部分标记可能影响剧情、商店和世界状态，请先另存新槽位。

- **批量习得** 仅将未习得的条目设为 1 级，保留已有等级。
- **升至满级** 将未习得及未满级的条目提升至各自的等级上限。
- **批量遗忘** 清除已习得条目的等级和学习来源，已触发的剧情与奖励不会回退。

「技能树」用鼠标拖动、滚轮缩放，点击节点查看效果和可设等级。右上角的列表可查找树外关联技能。编辑共覆盖 [三名角色的 278 项本体技能记录，含 DLC 共 311 项](./catalog/skills.md)。克里夫的「法则之力」保留为只读连接点。升级会处理相应授予技能，降低等级可能移除仅由这些等级授予的技能。角色共享记录会在详情中提示。编辑不消耗阿比斯神器或材料，也不会补全剧情、解锁角色或自动完成前置任务。

选择角色后，点击「一键满级」可将该角色的专属技能及关联技能升至各自上限。点击「重置技能」会清除投入的等级，保留默认技能、观察或剧情习得的基础等级及其必要的关联能力，不返还材料。两种操作都保留其他角色的技能和共享技能「冥想」「钓取道具」。

批量修改前会显示分类路径或角色、操作范围和实际改动数量。确认后每批只记一次操作，可用 **Ctrl+Z** 和 **Ctrl+Y** 整批撤销、重做，也可在「操作记录」中单独取消或恢复。取消确认或没有实际变化时不添加记录。

#### Knowledge and character skills

**Knowledge** opens a quest-style tree with 4,007 base entries or 4,601 with the DLC. Choose a [category](./catalog/knowledge-groups.md), expand a branch, then select a dot for the corresponding level description or right-click to edit. Unlearned descriptions start collapsed. Linked entries lead to NPC friendship or recipe details. **List** keeps the table and separate map records.

- Search names, groups or `#ID` and filter by progress or new marks. Marking an entry as read preserves levels and learning sources.
- Hold the left mouse button for about 0.3 seconds and drag along one branch in either direction. Release to preview the visible entries between the two dots, including both ends. Press **Esc** or release off the branch to cancel.
- The right pane lets you change the batch scope. Category actions include every descendant, even filtered-out entries. **DLC only** limits both the visible and batch sets. Extra map records are excluded.
- **Hidden** lists 2,832 internal entries or 3,038 with the DLC. Linked skills and map records direct you to their dedicated editors. The remaining 1,602 or 1,720 entries can be edited individually, by branch or by range after confirmation. Normal journal batches exclude them. These flags can affect stories, shops and world state. Use a new slot.

- **Learn all** sets unlearned entries to level 1 and preserves existing levels.
- **Max all** raises every unlearned or partially learned entry to its own maximum.
- **Forget all** clears learned levels and learning sources. Story events and rewards already triggered remain in place.

In **Skills**, drag to pan, scroll to zoom and click a node to see its effects and available ranks. Use the list in the upper right to find linked skills outside the tree. The editor covers [278 base skill records across three characters, or 311 with the DLC](./catalog/skills.md). Kliff’s Axiom Force is a read-only connector. Raising a rank also grants the corresponding linked skills. Lowering it may remove skills granted solely by those ranks. The details panel flags records shared by characters. Editing skills consumes no Abyss Artifacts or materials. It does not advance the story, unlock characters or complete prerequisite quests.

Select a character and choose **Max all** to maximize their unique and linked skills. **Reset skills** clears invested ranks while keeping default skills, base ranks gained through observation or the story, and their required linked abilities. Resetting does not refund materials. Both actions preserve other characters’ skills and the shared skills Meditate and Item Fishing.

Before confirming a batch, review the category path or character, the scope and the number of changes. Each confirmed batch counts as one action. Use **Ctrl+Z** and **Ctrl+Y** to undo or redo the batch, or disable and restore it in **History**. Canceling the confirmation or making no changes adds no history entry.

### 研究项目与领地管理

「研究树」在「技能树」右侧。点击项目可查看说明、前置路径及关联线索。习得项目会同时习得研究所和路径中的前置知识，可取消勾选「一并习得相关线索」。重置分支时清除所选项目及后续研究，保留地点和线索。每次应用只计一条操作。已识别的进行中项目可调整存档进度值和暂停状态。更改知识不会自动发奖、结算计时或补做任务。

**嘟嘟鸟系列** 在「研究树」的独立分页内，涵盖铁锅、武器、防具、背囊、机械装置和保管箱 6 类共 31 项知识。连线表示制作材料关系。点选铁锅下方的 5 种基础物品可展开对应分支，右侧显示制作地点、材料和用量。例如选择「嘟嘟鸟背囊」再选「嘟嘟鸟火箭背囊」，可以只习得该项，也可以习得从铁锅开始的整条路径。支持单项遗忘、分支和整树习得或重置。重置单个分支会保留铁锅。每次操作均可撤销，不会消耗材料或向背包添加成品。

| 领地分页 | 编辑范围 |
| --- | --- |
| 领地贡献度、通缉状态 | 灰鬃及各地的当前等级、最高等级、经验、可用贡献度。可在各地分别设置或解除通缉，修改罪名和赏金。 |
| 营地 | 已有的资金、口粮、木材、石材和兵器堆叠。已建营地可修改扩建次数及农场、牧场、池塘、昆虫采集箱的建设标记。相关剧情仍需在游戏中完成。 |
| 产业与知名度 | 已取得住宅的户型、牧场额外容量，以及已营业设施的知名度等级、当前点数和累计来客数。更改户型前请收好家具。没有经营记录时不会创建虚构商铺。 |
| 王室贸易 | 分别编辑埃尔南德、德梅尼斯、巴尔尼亚与德雷西亚的供货开关、商品和剩余数量。选择商品会预填最高额度，也可选预设或手动输入。任务订单保留绑定商品和任务，无法识别的订单只读。 |
| 遗迹与建筑 | 按名称或编号搜索，解锁遗迹、建筑和据点的地点知识。尖塔、黑暗圣所等类别支持批量解锁。地点发现不会直接完成机关解谜。 |
| 敌对占领 | 恢复该据点原有敌对势力的占领事件或解除占领。点击定位图标可跳转到地图，也可直接在地图点位详情修改。当前目录有 517 个初始事件，能否修改取决于存档。受保护、限时或不匹配的状态只读。 |

[2.07.02 更新说明](https://store.steampowered.com/news/app/3321460/view/697658505892462798)将王室供货周期调整为 3 天。各地解锁条件显示在供货卡片上。巴尔尼亚按地点知识提示到访状态，实际以游戏判定为准。手动开启供货不会跳过主线，刷新时可能重新计算。新版还可在背包或个人仓库添加两种冬季庆典树和三种庆典礼物。

#### Research and territory

Select **Research** after **Skills**. Pick a project to see its description and prerequisites. Learning a project includes its institute and prerequisite path. Related clues are optional. Resetting a branch removes that project and its descendants but keeps clues and location knowledge. Each batch is one history entry. For recognized active projects, edit saved progress or pause and resume research. Knowledge edits do not run quest scripts, grant rewards or settle timers.

**Kuku Series** has its own tab in **Research**. It covers 31 knowledge entries across pots, weapons, armor, packs, machinery and storage. The lines show crafting ingredients. Select one of the five base items under the Kuku Pot to expand its branch and see the crafting location and quantities. For example, select **Kuku Pack** and then **Kuku Rocket Pack** to learn just the rocket pack or the entire path from the pot. Learn or forget one entry, or learn and reset a branch or the whole tree. Resetting one branch preserves the pot. Each operation is undoable and leaves inventory and materials unchanged.

| Territory page | Supported edits |
| --- | --- |
| Contribution and bounties | Edit Greymane and regional levels, best levels, EXP and spendable points. Set a crime and bounty or clear a region’s wanted status. |
| Camp | Edit existing funds, food, timber, stone and weapon stacks. Adjust expansions and construction flags for the farm, ranch, pond and insect storage. Story progress remains separate. |
| Estates and renown | Change an owned home’s layout, additional livestock slots, and the renown, progress and visitor count of operating businesses. Store furniture before changing layouts. |
| Royal Trading | Choose goods, set the remaining quota and open or close trading in Hernand, Demeniss, Varnia and Delesyia. Presets come from the local game tables. Scripted orders keep their linked goods and quests. Unknown orders are read-only. |
| Ruins and buildings | Search locations by name or ID. Discover ruins, buildings and sites. Unlock groups such as spires and sanctums together. Puzzle completion remains separate. |
| Occupation | Restore a site's original hostile occupation or liberate it. Use the locator to jump to the map, or change occupation from the map marker. The catalog contains 517 initial events. Protected, timed and mismatched states are read-only. |

[Patch 2.07.02](https://store.steampowered.com/news/app/3321460/view/697658505892462798) changed the Royal Trading cycle to three days. Each post shows its unlock requirement. Varnia uses location knowledge as an estimate of a visit. The game may recalculate availability at refresh. You can also add two Winter Festival trees and three seasonal gift decorations to inventory or storage.

### 高级编辑

「全部字段」直接显示存档里的字段名。可从背包和任务详情跳转到相关字段。根目录搜索会匹配区块标题和内部字段名，进入列表后可进一步按编号筛选。没有本地化名称的条目显示内部名称或编号。

打开区块、对象或对象列表后，可选择「编辑 JSON」。先验证原始内容能逐字节重建，再接受修改。请保留 `$type`、`$id`、`$hex` 以及数值和向量周围的双引号，避免丢失 64 位精度。选择的 JSON 超过 8 MiB 时，请进入较小的子项。普通列表可参考同类现有记录增删行，带索引的列表保留原始编号、顺序和条数。编辑器会重算偏移、长度和存档签名。配套文件中的物品流水号不会降到原计数和现有物品所需的安全范围以下。

**直接改任务状态不会执行剧情脚本、发放奖励或自动重建所有关联进度。** 错误的编号、重复物品、角色位置或任务依赖可能造成异常。二进制结构和回读校验无法保证游戏逻辑有效。建议一次只改一组相关数据，保留原始备份，确认可正常载入并再次保存后再继续。

#### Advanced editing

**All Fields** displays field names as stored in the save. You can jump to related fields from item and quest details. Search at the root to match block titles and internal field names. Inside a list, filter by ID. Entries without a localized label show an internal name or ID.

Choose **Edit JSON** after opening a block, object or list of objects. Pywel first verifies that it can reconstruct the original bytes exactly. Keep `$type`, `$id`, `$hex` and the double quotes around numbers and vectors to preserve 64-bit precision. If the selection exceeds 8 MiB, open a smaller child entry. For ordinary lists, use existing rows as a model when adding or deleting entries. Indexed lists must retain their original IDs, order and row count. Pywel recalculates offsets, lengths and the save signature. The item serial counter in the companion file cannot drop below the original counter or the minimum needed for existing items.

**Changing a quest status directly does not run story scripts, grant rewards or reconstruct every related record.** Invalid IDs, duplicate items, unsafe coordinates or unmet quest dependencies can cause problems even when the file passes structural and read-back checks. Keep the original backup, edit one related group at a time and verify that the game can load and save again before continuing.

## 矢量图兼容要求

最容易导入的格式是 **透明背景、单色实心路径、带 `viewBox` 的 UTF-8 SVG**。可以先用[罗盘](./examples/fog/01-罗盘.svg)、[雪山](./examples/fog/02-雪山.svg)或[月环](./examples/fog/03-月环.svg)试导入。每个文件最多 **6 MiB**。

### 从图形中选取蒙版

导入时程序会根据背景推荐「选取范围」。如预览选中了整块背景或前景与背景颠倒，请先调整此选项。

| 原图 | 选取范围 | 生效区域 |
| --- | --- | --- |
| 透明底，任意单色图形 | 不透明区域 | 图形的非透明部分，忽略颜色 |
| 白底黑图 | 深色区域 | 黑色图形 |
| 黑底白图 | 浅色区域 | 白色图形 |

选区由图形的不透明度和亮度决定。设二者分别为 `A` 和 `L`，取值均为 0–1。三种模式依次按 `A`、`A × (1 − L)`、`A × L` 计算，达到 0.5 的格子才会选中。渐变和半透明边缘会变成二值选区。本体迷雾选区为 1,200 × 1,200，含 DLC 时为 2,160 × 2,160，每格 10 米。若细线或小孔消失，请放大蒙版或加粗路径，再检查预览。

**选取范围** 决定哪些格子参与修改。**迷雾操作** 决定如何修改这些格子。「删除」揭开迷雾，「添加」恢复迷雾，「反相」逐格翻转当前状态。沿途传送点只随画笔激活。

### 导出 SVG 前的检查

| 检查项 | 兼容要求 |
| --- | --- |
| 画布 | 根元素为 `<svg>`。优先使用 `viewBox="最小X 最小Y 宽 高"`，四个值须为有限数，宽高大于 0。宽高比介于 1∶4096 与 4096∶1 之间。 |
| 尺寸 | 没有 `viewBox` 时，必须同时写明正数 `width` 和 `height`。可用无单位数值、`px`、`mm`、`cm`、`in`、`pt`、`pc`、`q`，仅用百分比无法确定画布尺寸。 |
| 几何图形 | 至少包含一种有效图形。支持 `path`、`rect`、`circle`、`ellipse`、`polygon`、`polyline`、`line`，可使用分组、变换、填充、描边和简单样式。 |
| 内部引用 | 支持 `defs`、`symbol`、`use`、`clipPath`、`mask`、线性与径向渐变。引用目标须在同一文件内，使用 `#id` 或 `url(#id)`。编号须唯一，不能引用缺失的对象或循环引用。 |
| 文字与图片 | 文字先转轮廓或路径。PNG、JPEG 等位图先描摹成路径。把图片嵌入 SVG 或改扩展名仍无法导入。 |
| 效果与资源 | 移除或展开滤镜、模糊和阴影。移除脚本、事件属性、动画、`foreignObject`、外部资源、实体声明和 CSS `@import`。复杂样式建议改为内联属性。 |
| 复杂度 | 最多 30,000 个元素，根节点深度为 0，最大深度 64。内部引用计数上限为 60,000。引用展开过深或过多也会拒绝导入，可展开重复对象、简化路径或拆分文件。 |

### SVG masks

Use a UTF-8 SVG with a `viewBox`, a transparent background and solid monochrome paths. Files can be up to **6 MiB**. Try the [compass](./examples/fog/01-罗盘.svg), [mountains](./examples/fog/02-雪山.svg) or [ring](./examples/fog/03-月环.svg).

- Pick opaque, dark or light areas to select the affected cells. Then choose whether to reveal, restore or invert fog. Thin strokes can disappear on the 1,200 × 1,200 base grid or the 2,160 × 2,160 DLC grid. Each cell spans 10 meters, so preview the result before applying.
- Convert text and bitmap images to paths. Keep all references inside the file. Remove scripts, animations, external resources, CSS imports, filters and embedded images. The importer supports basic shapes, groups, transforms, strokes, fills, gradients and internal masks.
- Keep the aspect ratio between 1∶4096 and 4096∶1. The importer accepts at most 30,000 elements, 64 levels of nesting and 60,000 internal references.

### 最小可用示例

将下列内容以 UTF-8 保存为 `ring.svg`，导入后选择「不透明区域」和「删除」。预览应只揭开圆环覆盖的区域，中心和四角保持原状。

~~~xml
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100">
  <circle cx="50" cy="50" r="34" fill="none" stroke="#000" stroke-width="12"/>
</svg>
~~~

完整导入规则见 [mask-svg.js](./ui/mask-svg.js)，网格选区与图层运算见 [fog-grid.js](./ui/fog-grid.js)。

## 备份与恢复

- 每次写入或恢复前，在编辑器根目录的 `backups\<存档槽-路径摘要>\<时间标识>\` 保存当时磁盘上的文件。原目录中存在配套文件时，两份文件一起备份。程序会校验备份及候选文件，随后分别替换，主文件替换失败时尝试回滚配套文件。
- 无需打开存档，直接点击底栏 **备份列表**。列表显示原账号、槽位、标题、游戏读档时间和备份创建时间，支持按日期、名称、槽位和类型筛选。可查看编辑器自动备份、特典保护副本及旧版整库中的存档文件对。旧版整库中的设置文件不会复制到游戏。
- 先退出游戏，等待云同步完成并保存或撤销待写入的修改。选中备份，点 **恢复到原槽位**，或 **选择目标槽位** 后选择同一账号下的手动或自动槽。空槽会新增存档，已占用的有效槽位会先备份再替换。恢复会保留原读档时间和备份本身，打开目标存档并清空会话操作记录。自动槽在游戏运行后可能再次被覆盖。
- 原槽已消失时仍能恢复。来源账号无法确定的编辑器备份只允许手动选择账号并写入空的手动槽。若目标已有不完整的文件、锁定或发生变化，请保留故障文件，先恢复至其他空槽。请勿混用不同备份的 `save.save` 与 `lobby.save`。独立文件可从 **当前文件备份** 查看原有备份。
- 程序支持从独立主文件导出。单独打开缺少配套文件的主档时，导出只包含主文件。
- 本版本在同时替换两个文件时会先记录新旧文件的校验值。若写入中断且检测到新旧文件混用，编辑器会拦截打开。请退出游戏，选择 **备份列表 → 中断前备份 → 恢复到原槽位**。旧的混合文件保留供排查，不能用来整槽恢复。刷新时如果原先选中的备份已变更或被移除，请重新选择。

### Backups and recovery

- When moving Pywel, copy the old `backups` directory into the new editor folder, preserving its structure. If an interrupted write left a mix of old and new files, Pywel uses the recorded file hashes to detect it. Close the game and restore the **Before interruption** copy from **Backups**. The mismatched files are kept for diagnosis. Pywel does not automatically write to the game when opening a save.

- Before saving or restoring, Pywel copies the current files on disk to `backups\<slot-and-path-hash>\<timestamp>\` under the editor directory. If a companion file exists, Pywel backs up both files together. It verifies the backup and replacement files before replacing each one. If replacing the main file fails, Pywel attempts to roll back the companion file.
- Click **Backups** in the footer, even if no save is open. Filter editor backups, Reward Guard pairs and legacy snapshots by date, title, profile or slot. In-game save time and backup creation time are shown separately. Only the save pair is restored.
- Close the game, let cloud sync finish, and save or undo any pending edits. Restore to the original slot, even if it was deleted, or choose another slot in that profile. Pywel can add a vacant slot or back up and replace a complete existing slot. The restored save keeps its in-game timestamp. Pywel opens it and clears session history. The source backup is preserved. The game can overwrite autosaves.
- If the profile is unknown, explicitly select an account and an empty manual slot. Keep damaged or incomplete slots intact and restore to another empty slot. Never mix `save.save` and `lobby.save` from different backups. **This file** opens the original per-file backup list.
- You can open and export a standalone main save. Without a companion file, the export contains only the main file.

## 测试与验证

首次测试源码前请运行 `.\prepare.ps1 -CoreOnly`。使用 `dotnet run --project Tests/Tests.csproj -c Release -- --backups-only` 在临时副本上验证备份列表和槽位写入，该命令需要至少一份本机可读的完整存档。`node --test Tests/backup-list-ui.mjs` 使用模拟数据验证中英文备份界面。

独立验证游戏查找、MOD 文件事务、DMM 匹配、Nexus 模拟接口和日志诊断可运行 `dotnet run --project Tests/Tests.csproj -c Release -- --mods-only`。仅检查登录策略、模拟凭据、自动重连及代理配置时可将最后一个参数改为 `--nexus-login-only`。可选的 `--nexus-vault-fixture` 使用独立的随机名称，在 Windows 凭据管理器中写入、读回并删除测试数据，不接触正式密钥。界面回归使用 `node --test Tests/mods-ui.mjs`，需安装 `playwright-core` 和 Microsoft Edge。测试使用模拟的 WebView 和临时游戏目录，不要求 Nexus 账号。

下列命令均在项目根目录运行。使用编辑器或编译桌面程序不需要 Node.js。

| 命令 | 检查内容 | 前提 |
| --- | --- | --- |
| `dotnet run --project .\Tests -c Release` | 读档时间、新槽位另存与占用保护、存档回读、特殊物品编号与流水号边界、物品日志核对与恢复、仓库登记与转移、载具与货舱、特典保护、容量、装备与外观、坐骑和宠物增删、技能与装备套装、佣兵成长及招募、任务、技能与知识批量操作、研究树、贡献度与通缉、营地与产业、王室贸易、地点与敌对占领、地图、位置、迷雾、历史、备份恢复和文件冲突 | .NET SDK、完整项目数据、可用的本机存档，测试写入仅限临时副本。检测到 DLC 时追加扩展编辑、模式隔离和回读验证 |
| `dotnet run --project .\Tests\Tests.csproj -c Release -- --graphics-only` | 硬件估算、无报告、离线查分逻辑、预览写入和恢复、组件冲突与取消 | .NET 10 SDK，使用合成配置，无需游戏或跑分软件 |
| `node --test .\Tests\graphics-ui.mjs .\Tests\material-plan.mjs .\Tests\progress-models.mjs` | 双语画质页、补料、任务连线、庭院铺路、跨页批量 | Node.js，完整配方遍历需要本地目录 |
| `node .\Tests\fog-grid.mjs` | 画笔边界、沿途传送点、图层组合、反相和迷雾数据编码 | Node.js，本机验证版本 `24.13.0` |
| `node .\Tests\reward-guard.mjs` | 特典添加成功后的安装提示、已安装时跳过、取消与失败后保留物品 | Node.js，使用模拟的编辑器通信接口，无需安装插件 |
| `node .\Tests\item-search.mjs` | 按两种语言逐项核对名称、分类、编号、内部代码，检查特典与废案搜索 | Node.js、本地物品目录 |
| `node .\Tests\i18n.mjs` | 中英切换、语言记忆、双语目录键值一致性及技能树关联 | Node.js、完整的双语目录 |
| `node .\Tests\mask-svg.mjs` | SVG 解析、选区推荐、内部引用及不兼容内容拦截 | Node.js、Microsoft Edge 浏览器及测试环境中可加载的 `playwright-core` |

[存档集成测试](./Tests/Program.cs) 将发现的存档复制到临时目录，所有修改都在副本上执行。每个存档槽都应有配套的 `save.save` 和 `lobby.save`，并使用可写的 `SAVE v2`。测试还需要 `world/ground.bin` 和至少一份可移动角色的主世界存档，其中背包有 1 个空位、个人仓库有 2 个空位，且具备可拆分的堆叠物品及已装备的可强化物品。部分用例依赖游戏进度。

## 来源与许可

- 存档编解码和部分编辑功能使用 [geonuz/CDSE 1.12.0](https://github.com/geonuz/crimson-desert-save-editor/tree/4d82239e88740faf481f9e5dd9ded4aa24c6e26f) 的 CDSE.Core。随附 [MIT 许可](./vendor/LICENSE)、[许可范围及原作者说明](./vendor/LICENSES.md)、[第三方许可](./vendor/licenses/) 和对应源代码。`SaveContainer.cs` 及 `ParcLayout.cs` 依照 MPL-2.0 保留。项目调整了内部可见性、配套存档的独立解析、物品写入、容量检查、操作重放和构建依赖，未打包上游应用界面。
- [Crimson Desert Database](https://crimsondesert.gaming.tools/zh-hans) 用作分类和功能对照。物品、人物、知识、配方、首领、指南和住宅目录由本机客户端生成。编辑器只开放能定位到存档记录的操作。
- 界面图标使用 [Lucide](https://lucide.dev/) 1.92.0 子集，见 [许可文本](./vendor/licenses/Lucide-LICENSE.txt)。WebView2 SDK 许可与声明也在 `vendor/licenses`。
- 游戏名称、地形、图标、游戏表和翻译归 Pearl Abyss 所有。游戏素材仅供本机个人使用，请勿将此目录中的游戏资源作为自由授权资产再发布。

## 游戏内效果

![《红色沙漠》世界地图中的迷雾与已探索区域](./docs/images/pywel-map.png)
