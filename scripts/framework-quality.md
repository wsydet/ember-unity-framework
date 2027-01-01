# 框架日常检查

在仓库根运行。CI 的 Shared binary integrity 保留字体与二进制作业，framework 作业检查提交树和 Runtime。离线命令需要 Python 3.12、Git 和带 Roslyn 的 PowerShell 7。

```powershell
python scripts/check-template-git-delivery.py HEAD
python scripts/tests/test-framework-quality.py
pwsh -NoProfile -File scripts/check-runtime.ps1 -SelfTest
pwsh -NoProfile -File scripts/check-runtime.ps1
```

- 模板检查直接读取指定 Git 树。检查封存标识、版本、逻辑目录、父级指针和父快照逐文件 Git 对象。工作区未提交的模板变更不在 HEAD 内。完整内容哈希、GUID 和导入仍由项目中心验证。
- Runtime 检查读取工作区。检查 Runtime 下的 asmdef 引用及包内 GUID，按无预定义符号的 C# 语法树检查 Game 和 UnityEditor 引用。自带 UniTask 仅检查程序集。条件编译其他组合、别名解析、动态反射和二进制兼容性需要单独核验。
- runtime-api.sha256 按源文件记录公开和受保护声明的词法摘要，包含接口、枚举、字段初值和内部类型中的公开成员。文件改名、声明重排也可能触发。按输出文件审查差异，确认变动后运行 `pwsh -NoProfile -File scripts/check-runtime.ps1 -UpdateApi`，将摘要与源码一并评审。反例包含 bad.cs、editor.cs、bad.asmdef、方法返回值变化、子模板内容不一致和额外扫描。

## Unity 本机复核

遵循包内 unity-validation.md。仅通过当前工程的 Unity MCP 刷新、请求编译并确认本轮域重载完成及 Console。EditMode 以 ef1-tests.json 的 37 个全名作过滤器，可拆分作业。获取包含每项结果的 get_test_job 完整 JSON。按相同编辑器、模板身份、程序集集合与预热方式采集两个版本的启动测量，分别保存 TSV。在无活动模板的框架工程中单独运行 EditMode 的 `Ember.Core.Fsm.Tests.StartupProbe`。每次追加到 `Temp/EmberStartup.tsv`，取本次两个用例的 8 行另存。可用 scripts/ef2-startup.tsv 作为 EF2 本机优化后参考值（Windows、Unity 6000.5.4f1，11 个 Manager）。跨环境建议采集同机基线。单份 TSV 的两个入口必须共用一个 Core MVID，两组的 Manager 及顺序须一致。运行以下命令核对结果。

```text
python scripts/check-unity-results.py --jobs core.json resource.json viewport.json --before before.tsv --after after.tsv
```

每行制表符分隔，字段依次为 DISCOVERY、Core MVID、显式工厂 True/False、轮次、GetTypes 次数、耗时毫秒、GC.Alloc 次数、阳性对照计数和 Manager 顺序。首轮 0 预热，比较 1–3 轮中位数。扫描与分配增加或耗时增加超过 20% 时返回失败。20% 是用于提示人工复核的容差。机器负载会影响时间，需检查对照条件及同优先级排序。没有 Unity 结果时仅能报告静态检查。
