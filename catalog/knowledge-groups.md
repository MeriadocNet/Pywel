# 游戏内知识分类

`knowledge-groups.json` 记录知识手册中的可编辑分类，name 和 en 分别对应简体中文和英文名称。本机数据来自 Steam 版《红色沙漠》2.07.02，构建号 27464221。游戏文本和数据的相关权利归 Pearl Abyss 所有，请按[本地数据目录](README.md)的说明在个人电脑上使用。

工具读取客户端 `0008` 中的 `knowledgegroupinfo`、`knowledgeinfo` 以及 `0032` 的简体中文和 `0020` 的英文 `knowledge.paloc`。按游戏可见标记保留基础游戏条目，排除隐藏分支、空分类和扩展内容。分类与存档中的习得状态无关。读取方式参考 [CDSE 的 KnowledgeCatalogBuilder](https://github.com/geonuz/crimson-desert-save-editor/blob/4d82239e88740faf481f9e5dd9ded4aa24c6e26f/src/CDSE.Tools/KnowledgeCatalogBuilder.cs)。

## 本机验证结果

共有 13 个大类、523 个非空分类和 4,007 个可编辑条目。最深四层。各条目的路径与 `vendor/resources/data/knowledge_ui.json` 中排除 `dlc_content.json` 扩展内容后的 `itemPaths` 一致，每个编号都能在 `knowledge.json` 找到名称。

| 分类 | 条目 | 分类 | 条目 |
| --- | ---: | --- | ---: |
| 人物 | 482 | 势力 | 110 |
| 领土 | 576 | 生命体 | 405 |
| 首领 | 77 | 坐骑 | 29 |
| 冒险 | 431 | 采集物 | 151 |
| 收藏品 | 260 | 制作方法 | 486 |
| 任务 | 592 | 记忆碎片 | 327 |
| 记录物 | 81 | | |

## 数据结构

- `roots` 按客户端顺序保存顶层分类编号。
- `groups[id]` 包含分类名 `name`、父分类编号 `parent`（顶层为 0）、有序子分类编号 `children`、直属条目 `keys`，以及包含全部下级条目的 `members`。分类 702 同时拥有直属条目和子分类。
- `paths[key]` 从顶层到直属分类依次列出条目所在的分类编号。

## 重新生成

在项目根目录运行以下命令。将游戏目录改成本机路径。脚本仅在生成成功后复制中英文知识名和分类目录。完整的[目录生成流程](README.md)同样会生成这三份文件。

~~~powershell
$game = 'D:\SteamLibrary\steamapps\common\Crimson Desert'
.\prepare.ps1 -CoreOnly
$stage = Join-Path $env:TEMP ("PywelKnowledge-" + [Guid]::NewGuid().ToString('N'))
dotnet run --project .\catalog\tools\Catalog.csproj -c Release -- $game $stage --knowledge-only
if ($LASTEXITCODE -eq 0) {
    Copy-Item -LiteralPath "$stage\knowledge.json","$stage\knowledge-en.json","$stage\knowledge-groups.json" -Destination .\catalog -Force
}
~~~
