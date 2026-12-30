# Exchange Rate Lite

Exchange Rate Lite 是“全栈开发技术”课程的期末项目，使用 .NET 10、Avalonia 12、CommunityToolkit.Mvvm 和 SQLite 实现。

项目通过 Frankfurter 公开接口获取参考汇率，提供单笔换算、近期走势、多币种归一化对比、带误差的目标金额反查、最近两个发布日强弱榜、多币种购物车、常用货币对和换算历史。

## 项目结构

```text
ExchangeRateLite.sln
ExchangeRateLite/             Avalonia UI、导航、ViewLocator、ServiceLocator
ExchangeRateLite.Library/     Models、Services、ViewModels
ExchangeRateLite.UnitTest/    自动化测试
```

架构和工程说明位于：

```text
docs/ARCHITECTURE.md
```

测试范围、命令和桌面界面验收清单位于 `docs/TESTING.md`。

## 环境

- .NET SDK 10
- Windows 桌面环境
- 网络可用时刷新汇率；已有缓存时可离线显示缓存数据

## 构建和测试

```powershell
dotnet restore ExchangeRateLite.sln
dotnet build ExchangeRateLite.sln --no-restore
dotnet test ExchangeRateLite.UnitTest\ExchangeRateLite.UnitTest.csproj --no-restore
```

## 运行

```powershell
dotnet run --project ExchangeRateLite\ExchangeRateLite.csproj
```

应用优先把数据保存在当前用户的 `LocalApplicationData\ExchangeRateLite`。如果该目录无法实际写入，开发环境会回退到解决方案目录下的 `.runtime-data\ExchangeRateLite`，再回退到程序目录或系统临时目录。所有候选位置中的旧数据库和设置都会按来源执行一次迁移，内容涵盖换算历史、常用货币对、购物车、汇率缓存、币种元数据和用户偏好。迁移完成状态会持久保存，因此之后删除或清空的数据不会在重启时被旧数据库重新导入。如果迁移失败，初始化页会显示警告并允许用户记录问题后继续进入应用。开发或验收时也可以通过环境变量指定独立目录：

```powershell
$env:EXCHANGE_RATE_LITE_DATA_DIR = "D:\temp\exchange-rate-lite-data"
dotnet run --project ExchangeRateLite\ExchangeRateLite.csproj
```

## 数据来源

汇率来自 Frankfurter v2 的公开参考汇率接口，聚合多个数据提供者，不同币种的最新日期可能不同。

项目网站：

```text
https://frankfurter.dev/
```

接口地址：

```text
https://api.frankfurter.dev/v2/
```

该数据用于查询和估算，不代表银行成交价或投资建议。
