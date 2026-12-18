# 游戏内知识分类

`knowledge-groups.json` 记录知识手册中的可编辑分类，name 和 en 分别对应简体中文和英文名称。本机数据来自 Steam 版《红色沙漠》构建号 27471360。游戏文本和数据的相关权利归 Pearl Abyss 所有，请按[本地数据目录](README.md)的说明在个人电脑上使用。

工具读取客户端 `0008` 中的 `knowledgegroupinfo`、`knowledgeinfo` 以及 `0032` 的简体中文和 `0020` 的英文 `knowledge.paloc`。按当前模式合并客户端定义，再按游戏可见标记排除隐藏分支和空分类。分类与存档中的习得状态无关。读取方式参考 [CDSE 的 KnowledgeCatalogBuilder](https://github.com/geonuz/crimson-desert-save-editor/blob/4d82239e88740faf481f9e5dd9ded4aa24c6e26f/src/CDSE.Tools/KnowledgeCatalogBuilder.cs)。

## 本机验证结果

本体共有 13 个大类、523 个非空分类和 4,007 个可编辑条目。最深四层。各条目的路径与 `vendor/resources/data/knowledge_ui.json` 中排除 `dlc_content.json` 扩展内容后的 `itemPaths` 一致，每个编号都能在 `knowledge.json` 找到名称。

| 分类 | 条目 | 分类 | 条目 |
| --- | ---: | --- | ---: |
| 人物 | 482 | 势力 | 110 |
| 领土 | 576 | 生命体 | 405 |
| 首领 | 77 | 坐骑 | 29 |
| 冒险 | 431 | 采集物 | 151 |
| 收藏品 | 260 | 制作方法 | 486 |
| 任务 | 592 | 记忆碎片 | 327 |
| 记录物 | 81 | | |

含 DLC 时共 13 个大类、565 个非空分类、4,601 个可编辑条目。新增 594 项中有 210 项制作手册。当前游戏构建新增的 5 位暗巷商人按同类知识的 1 级上限处理。回归测试逐项比对客户端分类路径与批量编辑目录。

## 数据结构

- `roots` 按客户端顺序保存顶层分类编号。
- `groups[id]` 包含分类名 `name`、父分类编号 `parent`（顶层为 0）、有序子分类编号 `children`、直属条目 `keys`，以及包含全部下级条目的 `members`。分类 702 同时拥有直属条目和子分类。
- `paths[key]` 从顶层到直属分类依次列出条目所在的分类编号。

## 重新生成

运行 `./prepare.ps1 -GamePath <游戏目录>`，本体输出到 `catalog/`。检测到扩展后，合并目录另存至 `expansion/catalog/`。请勿将两套目录互相覆盖。
