# 测试

完整检查建议直接运行：

```powershell
.\tools\verify.ps1
```

该脚本执行 Release 构建、`dotnet format --verify-no-changes` 和核心回归测试。

只运行核心测试：

```powershell
dotnet build ObsidianDiary.sln -c Release
dotnet run --project tests\ObsidianDiary.Core.Tests -c Release --no-build
```

核心测试只使用系统临时目录中的隔离 vault，结束后删除临时目录。
手工界面检查使用隔离测试 vault 或独立的设置文件，不连接个人正式日记目录。
