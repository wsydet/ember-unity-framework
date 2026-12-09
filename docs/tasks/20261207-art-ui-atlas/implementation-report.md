# 美术目录与图集实施报告（独立复验通过，未发布）

AAT-001返工第1轮实施完成，第2轮独立定向复验通过，AC01–AC07通过，产品/模板冻结。需求R2仅框架/全部模板，不做消费、隔离或Player验证。候选框架0.30.0，停止在发布之前，未Git暂存/提交/推送/tag/发布。原失败与复验依据见[正式验收](acceptance.md)。

共享Atlas Preview反查显式scope全部候选，未归组/多归组/组范围不完整均阻断并列精确路径和归属。新增2参数用例加相关更新保GUID/平台用例共3/3通过（job a8dd47c8268b4440b75565db6d2c7e6d），不重跑全历史。Checkmark真实Runtime OptionRow消费者，保路径/GUID登记独立Selection组；Progress保源/Importer/GUID迁StaticTexture，完整旧新地址与外部人工边界保留。source3d两张SceneUI事件气泡保GUID/PPU/平台迁EventBubbles，独立SceneUIEventBubbles组，世界Sprite不纳入。

全部经Assets+正式Save/Bump/父同步完成。全8正式hash匹配、graph问题0，七模板7候选/5组/5Atlas，source3d9候选/6组/6Atlas；未归组、多归组、无覆盖、多覆盖、非Sprite、重复GUID均0。15Sample/模板保留；三新增地址映射跨模板10实例均目标正确/唯一GUID/活动精确旧地址命中0，仍不声称外部/拼接地址无消费者。UI序列化missing GUID0，既有TMP依赖边界不变。

两次新Atlas首次保存后原生Pack崩溃的saved/packed=false回执与日志保留，不重放。用户重启后fresh仅Selection 4221477d0cb0498d8b600f3d9e6cf06d、仅SceneUI 2b038354eb5c4119a26244d4b72a9bc2均completed/packed=true；其余原四图集已有实际打包证据。本轮没有实测Player/包体/内存/draw call收益。

当前正式编辑base0.13.6，FrameworkScene恢复。回base Load68a0116cd2ed434c991e4170b815ca44与fresh scene_restore f50ae2eea4ec4f09b2a676d46a5f48b6 completed。15个空开发目录的自动新meta造成scene_business_changed，经只读模拟精确证明唯一差异，备份且无新GUID消费者后仅隔离15meta走正式恢复，随后151原文件/meta逐SHA全部恢复，未重生成Binding/注册。最终Save只读差异恰151无额外，BuildSettings无diff；短暂存及validation-project均不存在。清理脚本reparse数组检查报非终止错误，未把该检查记为通过；删除仅两份已核归属/精确绝对路径的任务短暂存，无其他目录操作。

最终主动编译1796729504991→1796729511545，域重载1796729517135，error0；1条保留的FeatureGate夹具GameTables CS0436警告，未为消警改作者文件。两次刷新冻结均释放。update_running_summary工具缺失。

| 模板 | 版本 | 父版本 | content=sealed=正式重算hash |
|---|---|---|---|
| base | 0.13.6 | 根 | 76054a1d41f84890a72fa222447b8b43 |
| hidden-object | 0.1.4 | ui-game 0.3.7 | 8ebfeb1bbe721172000cf69faf128eae |
| lane-defense-2d | 0.2.5 | base 0.13.6 | 7a487bc0c733c3497d25289b96dc2349 |
| platformer-2d | 0.14.5 | base 0.13.6 | 69603150f446ac5eb2cb9f9f507c8f40 |
| source3d-2p5d | 0.7.7 | base 0.13.6 | 898ba553aa4aadc1117a241d5714c86c |
| topdown-2d | 0.2.5 | base 0.13.6 | cb1f2ab8ed330714fd272315258acc8d |
| ui-game | 0.3.7 | base 0.13.6 | d43550f15f718fd8abc771bbe6daa8df |
| visual-novel | 0.23.5 | base 0.13.6 | 9c71780e44e179d59d547c8c558e79f9 |

证据见[evidence/rework1](evidence/rework1/README.md)，原独验第1轮结论保留在[acceptance.md](acceptance.md)。
