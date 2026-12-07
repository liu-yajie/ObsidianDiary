# 测试入口

```powershell
dotnet build ObsidianDiary.sln
dotnet run --project tests\ObsidianDiary.Core.Tests
```

核心测试只使用系统临时目录中的隔离 vault，结束后删除临时目录。
手工界面检查使用仓库 `artifacts/` 下被 Git 忽略的测试 vault，不连接
个人正式日记目录。
