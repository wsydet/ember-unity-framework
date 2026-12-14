20261214-log-icons r1 用户确认统一日志颜色、简洁符号及开关，按A完整模式执行。
R01/AC01 在 EmberLogPresets 集中 LogIcons，EmberDebug 自动输出同色符号和正文，独立彩色 [tag]，灰色源码位置。默认显示，可配置关闭无多余空格，无图片/Emoji。按用户确认方案 Info ● DDDDDD, Init ▲ A7F57A, Success ✔ 50E3A4, Flow ▶ 64B5FF, State ⇄ 56DCE8, Event ⚡ BE95FF, Data ◆ E6B980, Resource ▣ 91BFFF, Cleanup ▽ 999999, Shutdown ■ FC6BA7, Warning ⚠ FFD166, Error ✖ FF6868, Exception ‼ FF4545。验证实际字体，缺字时选兼容符号并记录。
R02/AC02 补齐相应 LogX 接口，兼容原调用、过滤、严重性、异常堆栈、上下文、源码跳转。统一框架及当前项目自有代码分类，特别是生命周期、状态与流程。排除第三方，其他模板快照只读核查并报告，不切换覆盖草稿。
R03/AC03 同步编码规范与API文档，提供分类示例。Unity MCP本轮编译域重载及相关增量验证、检查符号与颜色实际表现，区分未验证项。
