# 测试说明

## 日常验证

在解决方案目录执行：

```powershell
dotnet restore ExchangeRateLite.sln
dotnet build ExchangeRateLite.sln --no-restore -m:1
dotnet test ExchangeRateLite.UnitTest/ExchangeRateLite.UnitTest.csproj --no-restore -m:1
```

测试工程使用 xUnit。计算和 ViewModel 测试用 Moq 控制外部依赖；`FrankfurterClientTest` 用内存 HTTP 处理器验证真实客户端的请求路径和响应转换，不依赖网络。`LocalDataWorkflowTest` 使用临时 SQLite 数据库验证保存、更新、删除、排序和重启后读取。测试结束后关闭连接并删除临时数据库。

采集 Library 代码覆盖率：

```powershell
dotnet test ExchangeRateLite.UnitTest/ExchangeRateLite.UnitTest.csproj --no-restore -m:1 --collect:"XPlat Code Coverage"
```

覆盖率用于查找遗漏的高风险路径，不能单独证明界面或真实网络行为正确。UI 工程的 AXAML 编译由解决方案构建检查。

## 桌面界面验收

发布前在实际桌面环境分别检查以下流程，并记录所用数据日期与网络状态：

1. 冷启动、正常联网、有缓存断网及无缓存断网时的初始化提示。
2. 金额输入校验、同币种换算、不同币种换算和交换币种。
3. 看板、7/30/90 天走势、多币种对比与目标金额反查。
4. 购物车增删改、缺少汇率时的本地清单管理和结算币种切换。
5. 常用货币对保存、删除和返回列表同步；历史复用、删除与清空。
6. 重启后的数据留存，设置页分别清理缓存、历史、购物车后的结果。
7. 最小窗口尺寸及不同系统区域设置下的文字、数字和图表显示。

这些检查属于 GUI 验收，不计入 xUnit 的通过数。真实 Frankfurter 接口可单独做联网烟雾检查；由于网络和第三方数据会变化，不应放进必须稳定通过的日常测试套件。
