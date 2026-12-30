# Obsidian 日记 1.1

一个直接读写 Obsidian 每日 Markdown 笔记的 Windows 桌面工具。日记只保存在 vault 中，不使用数据库，也不做二次同步。

![Obsidian 日记界面预览](docs/images/obsidian-diary-preview.png)

## 功能

- 按 Markdown 标题层级显示和编辑每日笔记，保留 Frontmatter、其他标题和无法识别的内容。
- 支持默认模板、标题新增、改名、层级调整、删除和章节目录维护。
- 普通标题可在当前日记中通过菜单上移、下移，或长按最左侧 `##` 拖动完整子树；碎碎念与时间格固定在最底部。
- 默认模板可在设置页以可编辑大纲维护顺序、层级和成员，只影响以后新建的日记。
- 支持给整篇日记起名字和按 1～10 分评价当天整体感受；名字、评分保存在 Obsidian 可读取的 Frontmatter 中。
- 只有标题或自动维护的日期属性不会落盘；只有日记名或评分的日记会保留，清空最后一段实际内容和这些属性后自动删除。
- 切换到尚无文件的日期会直接进入可写模板并聚焦第一篇正文，输入内容前仍不会创建文件。
- 页面内联碎碎念，以及 `Ctrl+Shift+D` 全局快捷输入。
- 半小时时间格支持当前时段、最近空闲历史时段、改时、可选内容、自动排序和退出时清理。
- 时间格类别颜色可配置，预置学习、生活、运动、工作、娱乐和其他六类。
- 正文任意位置支持 Obsidian 原生待办：方框可直接点击，`Ctrl+Enter` 建立或切换完成，回车连续新增；午夜后未完成待办自动进入当天同名标题。
- “碎碎念”和“时间格”可在设置中统一改名；保存时自动迁移日记目录内历史日期标题，冲突文件会保留原样并报告。
- 历史日期、月历、置顶、托盘、单实例、全局快捷键和可选开机启动。

## 数据约定

日记路径为 `<vault>\<日记目录>\<YYYY>\<YYYY-MM-DD>.md`。

日记名和评分位于文首的 YAML Frontmatter，文件名始终保留日期：

```yaml
---
date: 2026-11-18
title: 格记开发
rating: 3
---
```

- `title` 可为空；`rating` 表示对当天整体感受的评分，采用可留空的 1～10 整数，缺少属性表示未评分。
- 软件只更新目标属性，保留其他属性与正文；没有属性区的日记在第一次填写名字或评分时补建。
- 正文上方的信息区负责编辑名字和评分。名字按 Enter 或失焦保存，评分点选后立即保存，无需手工编辑 YAML。

时间格存放在 `## 时间格` 章节中，位于普通日记内容之后：

```markdown
## 时间格

- 🟨 09:00–09:30　学习｜阅读
- 🟧 09:30–10:00　工作｜整理需求
```

- 时间固定为半小时，不记录自由起止时间。
- 空白时段不写占位行，记录始终按开始时间排序。
- 类别必填，内容可选；未选择类别的草稿不会写入。
- 时间格的编辑、选择器和保存逻辑集中在应用层的 `TimeGrid` partial 与 ViewModel 中，不散落在 XAML 后台。

待办可以写在任意普通章节或文首内容中，文件中始终保存为 Obsidian 原生语法：

```markdown
- [ ] 整理需求
- [x] 回复邮件
```

- 软件只把行首的 `- [ ] ` 和 `- [x] ` 显示为可点击方框，其他正文仍是普通纯文本。
- `Ctrl+Enter` 会把当前行变成待办，或在待办行的未完成、已完成状态间切换；点击方框也可切换。
- 在待办行按 Enter 会继续下一条未完成待办，在空待办行按 Enter 恢复普通文字；在待办开头按退格移除方框。
- 在行首输入 `[]` 后按空格也会变成待办。
- 已完成待办的颜色可在设置中从 9 种配色里选择并即时预览，设置保存后立即应用到主界面；未完成方框保持中性灰。
- 跨过本地日期午夜时，软件把旧日记中未完成的待办移到当天的同名标题下；缺少标题时在固定尾模块之前建立。已完成项留在原日记，跨过来的待办不写来源标记。

## 项目结构

```text
src/ObsidianDiary.Core/       平台无关的 Markdown、路径、设置与文件读写
src/ObsidianDiary.App/        Avalonia Windows 桌面应用
tests/ObsidianDiary.Core.Tests/ 使用临时隔离 vault 的核心回归测试
tools/                        验证与发布脚本
design-system/                界面视觉规范与样稿
```

应用层主要文件：

- `MainWindow.axaml.cs`：窗口生命周期与普通标题模块交互。
- `MainWindow.HeadingDrag.cs`：按住标题左侧 `##` 拖动子树、插入线和排序提交。
- `MainWindow.TimeGrid.cs`：时间格输入、类别/时间选择器、Enter 保存、失焦与焦点管理。
- `MainWindow.Checklist.cs`：正文待办方框点击、快捷键、回车续项和退格退出。
- `MainWindow.Metadata.cs`：日记名保存触发和评分数字面板。
- `MainWindowViewModel*.cs`：页面状态、保存队列和模板管理。
- `SettingsWindow*.cs`：常规设置、快捷键、时间格类别与可编辑默认模板大纲。
- `TimeGridRowViewModel.cs`：单条时间格的状态、脏标记与显示文本。
- `TimeGridViewModel.cs`：最近空闲时段、提交队列和自动保存。

核心层 `ChecklistMarkdown.cs` 负责待办显示与标准 Markdown 的双向转换；`DiaryTaskRolloverService.cs` 负责跨天迁移、同名标题归并与失败恢复。`DiaryMetadata.cs` 负责日记名和评分的 Frontmatter 读写；`DiaryModuleMigrationService.cs` 负责固定模块改名时的历史日期扫描、标题替换、冲突检测与逐文件错误报告。

## 开发

需要 .NET 10 SDK。

```powershell
dotnet restore ObsidianDiary.sln
dotnet build ObsidianDiary.sln -c Release
dotnet run --project tests\ObsidianDiary.Core.Tests -c Release
dotnet run --project src\ObsidianDiary.App
```

开发与界面检查必须使用隔离测试 vault，不要连接个人正式日记目录。

## 验证与发布

```powershell
.\tools\verify.ps1
.\tools\publish.ps1
```

`verify.ps1` 会执行 Release 构建、格式检查和核心回归测试。`publish.ps1` 将依赖本机 .NET 10 Desktop Runtime 的单文件版本输出到 `dist\ObsidianDiary\ObsidianDiary.exe`，并清除 PDB 与历史热替换备份。
