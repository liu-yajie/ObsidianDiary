# Obsidian 日记

一个直接编辑 Obsidian 每日笔记的 Windows 桌面工具。日记内容只保存在
Markdown 文件中，不使用 SQLite，也不进行二次同步。

## 当前状态

第一版已完成。已确认需求见 [REQUIREMENTS.md](REQUIREMENTS.md)，
视觉规则见
[design-system/obsidian-journal/MASTER.md](design-system/obsidian-journal/MASTER.md)。

已实现：

- 直接读取和写入 Obsidian 每日笔记，不使用 SQLite。
- 按 Markdown 标题层级显示并原位编辑模块。
- 默认标题模板、增删和层级调整。
- 每日碎碎念列表与 `Ctrl+Alt+J` 全局快速输入。
- 历史日期、月历、托盘、单实例和可选开机启动。

## 开发

需要 .NET 10 SDK。

```powershell
dotnet build ObsidianDiary.sln
dotnet run --project tests/ObsidianDiary.Core.Tests
dotnet run --project src/ObsidianDiary.App
```

正式使用前必须先选择一个测试 vault。开发检查禁止连接个人正式日记目录。

## 发布

```powershell
.\tools\publish.ps1
```

发布结果：

```text
dist\ObsidianDiary\ObsidianDiary.exe
```

这是依赖本机 .NET 10 Desktop Runtime 的 Windows x64 单文件程序。
