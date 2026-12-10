# Obsidian 日记

一个直接读写 Obsidian 每日 Markdown 笔记的 Windows 桌面工具。日记内容只保存在 vault 中，不使用 SQLite，也不做二次同步。

## 当前功能

- 按标题层级显示和编辑 Markdown 日记。
- 默认模板、标题新增、改名、层级调整和直接删除。
- 页面内联碎碎念，以及 `Ctrl+Shift+D` 全局快捷输入；快捷输入框显示灰色“碎碎念”提示。
- `Ctrl+Shift+Space` 呼出主窗口。
- 历史日期、月历、置顶、托盘、单实例和可选开机启动。

## 开发

需要 .NET 10 SDK。

```powershell
dotnet restore ObsidianDiary.sln
dotnet build ObsidianDiary.sln
dotnet run --project tests/ObsidianDiary.Core.Tests
dotnet run --project src/ObsidianDiary.App
```

开发检查应使用隔离测试 vault，不要连接个人正式日记目录。

## 验证与发布

```powershell
.\tools\verify.ps1
.\tools\publish.ps1
```

发布结果为 `dist\ObsidianDiary\ObsidianDiary.exe`。该版本依赖本机 .NET 10 Desktop Runtime，Release 发布不包含 PDB 符号文件。
