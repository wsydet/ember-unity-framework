# 可选红点兼容模块

`RedDotModule` 默认 `Enabled=false`。已有配置资产和 SetRedNode/GetNode/NumChanged 调用保持，新增 `TryInitialize` / `LastActivationResult` / `RedDots` / `QueryContribution`。旧 Num 是显示投影，真实数量读 `node.State.TotalCount`。

通用业务来源、EUI接线、策略扩展、功能开放组合及完整迁移契约见[包内红点手册](../../../../Packages/com.ember/Documentation~/manual/ui-red-dot.md)。新业务可以直接持有实例Host；不必复用示例枚举或启用此模块。自有asmdef需引用Game.RedDot.Runtime。
