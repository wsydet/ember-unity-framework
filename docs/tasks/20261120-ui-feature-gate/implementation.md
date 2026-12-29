> 正式归档记录。当前状态以 [handoff.md](handoff.md) 和 [独立验收 A2](acceptance.md) 为准；文中非链接形式的 `evidence/` 路径相对于 完整原始资料（原路径 `../../../.utmp/ember-task-archives/20261120-ui-feature-gate/raw/`）。阶段回交中的“待验收”及 A1 失败为保留的历史。

# UI 功能开放：实施返工 I2

- 任务：20261120-ui-feature-gate；日期2026-11-20（Asia/Shanghai）；输入R1 / D1 / I1 / 独立验收A1。
- 本轮仅处理FG-A01（P2）与FG-A02（P1），沿用原实施授权和当前checkout，不改变需求或降低AC。
- 状态：两问题已实施修复、定向自检及原独立探针重跑符合预期，待主对话收取并交原验收对话独立复验。acceptance.md A1保留原失败结论，未由实施者改成验收通过；整体任务未完成。
- 证据根：evidence/implementation-I2/。I1历史正文保留于后文；本轮前源码/记录备份及hash在before/、before-files.json。

## 修复与根因

| 问题 | 根因 | 实际修改 | 实施状态 |
| --- | --- | --- | --- |
| FG-A01 | Release先恢复更新后的业务基准，随后对所有Selectable又写入绑定时的原始interactable，覆盖SetBaseInteractable | EUIFeatureBindingScope：普通Selectable仅恢复最新BaseInteractable；只有EUIButtonEx另保存/恢复独立的原生命中基准，业务EnableState按最新值恢复 | 已修复并定向自检，待独立复验 |
| FG-A02 | 新listener在fresh snapshot发布旧listeners之后才加入；最后旧consumer在回调Dispose时使channel/listener路由与上游被释放 | EmberFeatureGate.Observe：先登记新consumer所有权，再Attach及发布fresh snapshot；已有Send完整状态去重保证首值不重复。Publish中服务Dispose会向已登记的新listener发送终态/Complete，Observe不再重复补发 | 已修复并定向自检，待独立复验 |

公开签名、首次读取当前值、同步源回放、回调Query/Dispose、同功能共享、错误关闭契约均保留；没有通过禁止释放或回放旧快照规避问题。FG-A02正常交接没有源退订/重订，TotalSubscriptions保持1。随包手册仅澄清“最新业务基准”和EUIButtonEx独立输入基准，未变更需求或发布基线。

本轮产品文件仅：

- Packages/com.ember/FeatureGate/Runtime/EmberFeatureGate.cs
- Packages/com.ember/FeatureGate/UI/Runtime/EUIFeatureBindingScope.cs
- Packages/com.ember/FeatureGate/Tests/Editor/EmberFeatureGateReentrancyRegressionTests.cs（及Unity生成meta）
- Packages/com.ember/Documentation~/manual/ui-feature-gate.md

两个产品源码及手册相对I1的diff保存在evidence/implementation-I2/对应.diff；I2文件hash另见changed-files.json。不改Core/EventBus/EUI正式生命周期、生成Binding、生产装配、技能/catalog/bundle或其他业务。

## 定向回归与准确范围

新增回归类 Ember.FeatureGate.Tests.EmberFeatureGateReentrancyRegressionTests，共28个实例：

| 方法 | 实例数 | 可观察断言 |
| --- | --- | --- |
| PlainButtonReleasePreservesUpdatedBusinessBaseline | 4 | 普通Button true→false / false→true，各覆Unbind与Dispose；关闭gate期间仍禁用，释放后为最新业务基准 |
| EnhancedButtonRestoresBusinessBaselineAndIndependentInput | 16 | 初始业务与原生命中true/false × 锁提示允许/拒绝 × Unbind/Dispose；gate期间EnableState=false而命中由锁提示开关决定，释放后最新业务状态与原生命中分别恢复 |
| FreshConsumerKeepsSourceWhenLastOldConsumerDisposes | 4 | 真实Subject源，带/不带同步replay，旧callback带/不带Query并Dispose自己；新首值恰1次，channel/upstream/实际源各1，源累计订阅1，后续通知序列1→0→2持续送达，重复Query不多发 |
| HostDisposalDuringFreshHandoverCompletesNewConsumerOnce | 2 | 带/不带同步replay；旧callback释放自身并Dispose服务；新consumer取得Disposed终态及Complete各1次，后续事件不再送达、无租约残留 |
| TakeOneCallbackQueryDisposesLeaseAndNextConsumerStillObserves | 2 | 首值回调Query，Take(1)在Subscribe尚未返回时自动结束；源归0，后续新consumer重新建立1条有效上游并接收变化 |

同时仅复跑6个直接相关旧用例（未跑全程序集）：

- EmberFeatureGateTests.SharedSourceAndFeatureDeduplicateAndIsolateUnrelatedKeys
- EmberFeatureGateTests.SecondSubscriberGetsFreshValueAndProgressAndRelockArePublished
- EmberFeatureGateTests.SynchronousReplayProducesOneInitialValueAndNoRecursiveQueryPublish
- EmberFeatureGateTests.CallbackQueryChangesQueueAndDisposeDeliversTerminalBeforeComplete
- EmberFeatureGateTests.ScopeSlotReplacementOldHandleAndOwnershipRestore
- EmberFeatureGateTests.RecycledTargetAndServiceReplacementRejectOldUpdates

结果 **34/34**，0失败/跳过，测试耗时1.033728秒，job23083a9afa1547e9911b39956b7d5caa；完整结果editmode.json。没有重做已独立通过的技能A/B、FSM/安装器整套回归或全量/长时测试。

## 原独立探针原样复跑

直接读取A1 JSON中的code字符串交给MCP execute_code执行，没有改探针逻辑；原始A1文件及acceptance.md均未覆盖。

| A1探针 | I2实际结果 | 本轮证据 |
| --- | --- | --- |
| probe-F1.json | during=false；afterUnbind=false；等于expectedAfterUnbind=false | evidence/implementation-I2/probe-F1.json |
| F2-source.json | 存活second对应channel=1、upstream=1；事件后回调2、Query后仍2；等于各expected值 | evidence/implementation-I2/F2-source.json |
| probe-F2.json（无源最小版） | channel=1、Query后second回调2；等于expected值 | evidence/implementation-I2/probe-F2.json |

这些是实施者复跑的原独立探针，证明修复后的本地行为；不冒充原验收者的独立复验结论。

## Unity 编译与真实EUI关键路径

- 经MCP显式refresh_unity(mode=force,scope=all,compile=request)请求本批重编译；确认同一实例ember-unity-framework@b23e9b768e85ed30编译完成1795163072951、域重载完成1795163080279（Unix毫秒），非compile/update后查Console错误0。初次状态查询处于域重载未响应，间隔30秒恢复；没有重复发送未决编译请求。
- 新加载MVID：Runtime 7ac47975-8e17-4bb5-bd0e-05a9cc07ce16；UI f45fe650-973c-4307-8d18-121aa8c8ae88；回归程序集5186d137-ca2d-4635-b0c2-b1139fa3a90f。证据compile.json。
- 现有真实EUI Game.FeatureGateSkillFixture.Tests.FeatureFixturePlayTests.RealEuiUnlockRelockAndRepeatLifecycle **1/1通过**，0失败/跳过，0.789746秒，jobc71a3c296d294fdc80d4b2222a3c0a8a；playmode.json。
- 使用A1已恢复的最终B配置，不重建页面/配表或重做技能接入。EUIManager→EUIViewEngine→实际中心Prefab/Binding覆盖隐藏自动解锁、灰态锁提示/普通Button禁用、进度/回锁/业务Query、Hide/Restore、Pause/Resume、已开重开、重复slot、3次缓存Cleanup后重开、Module停用重启、目标Destroy和释放。轨迹play-stage-B.txt；各源始终1订阅、最终upstream/Building/Quest均0。截图保存在本轮证据目录，原根目录I1历史运行输出已备份再按原字节恢复。
- 最终Console错误0；featureServiceRegistered=false、UI目标租约0、活动Definition0、非Play/非compile/update、FrameworkScene。final-state.json。测试自动收集日志标签已移除，DebugConfig恢复本轮前字节。

## 影响、保留与后续

- 受影响AC：FG-A01对应AC05/06/09/10；FG-A02对应AC03/04/06/09。本轮针对两根因完成修复和自检，不把A1失败项擅自改为独立验收通过。
- 本轮前后hash证明acceptance.md A1未改，DebugConfig及.slnx恢复/保持原值；无关未提交改动继续保留。生产模板、源表/生成数据、Prefab/Binding、模块开关、安装器/技能/catalog、正式bundle没有本轮变更。
- 未执行/未授权边界沿用：提交、推送、发布/tag、依赖升级、模板Save/Bump/部署、真实外部消费验收、正式bundle构建、全量/长时测试。
- 下一步由主对话将I2及上述探针/测试证据交原验收对话定向复验；本阶段正常结束，不反向发消息、不创建下一阶段，不清理仍需验收的材料。

---

# I1 历史实施与自检

以下保留I1原记录，仅表示当时实施自检；其后A1发现的FG-A01/02以acceptance.md为准，不能把下文历史“通过”当作当前独立验收结论。

# UI 功能开放：实施与自检

- 任务：20261120-ui-feature-gate；实施 I1；输入 requirements.md R1 / design.md D1。
- 模式：完整多对话，本阶段仅实施及自检；独立验收由主对话安排。
- 当前状态：产品、技能、A/B 接入及限定自检全部完成，等待主对话收取并安排独立验收。不作独立验收结论。
- 基线：codex/release-0.26.0，e30a81c7800cbbd65a29917e65973ff1d38074ea，Unity6000.5.4f1；embedded com.ember0.27.0（工作区未发布）；base0.12.0未保存/Bump/部署。

## 实际交付

| 范围 | 维护位置与结果 |
| --- | --- |
| 纯条件复用、数据源与观察 | Packages/com.ember/FeatureGate/Runtime；保留 Core/Fsm 原 API 与短路，预采样所有叶，完整状态比较；Source/Entity/Aspect 精确索引、同功能 channel/同源 lease、Query 当前读取、首值、反复激活/停用/销毁 |
| 配置与诊断 | FeatureGate/Table/Runtime 的4个只读 Row、TableAdapter；复用原编译器，拒绝重复/缺失引用、环、重复Order/参数名、孤儿及非法叶；Editor TableValidator 复用同一入口 |
| 可选装配 | FeatureGate/Integration/Runtime 的抽象 Module；无包内具体自动启用 Module/Manager；显式项目装配、服务冲突不覆盖、仅注销当前 Host；FeatureGate/Editor/Setup只读检查 |
| UI | FeatureGate/UI/Runtime；父Logic scope、稳定slot代次、整目标租约、Hide/Disable/Custom、基准恢复、EUIButton/原生Selectable/EUIButtonEx、服务替换、目标Destroy释放 |
| 技能分发 | .agents/skills/ember-ui-feature-bind/SKILL.md、schema1 catalog第13项；UPMManager反射复合 ui-feature-bind-v1；既有 Incompatibility 三参数签名保留、列表/安装前/bundled/模板/项目路径共用 |
| 正式文档 | Packages/com.ember/Documentation~/manual/ui-feature-gate.md；README、ai-skills、template-ai-skills及API速查入链，保留原 bundle换行说明 |
| 测试/接入 | FeatureGate/Tests/Editor、UPMManager/Tests/Editor/EmberFeatureSkillCapabilityTests；Assets/Game/Module/FeatureGateSkillFixture/Tests、标准UI中心输出及标准源表目录 |

完整文件与SHA256清单见 evidence/implementation-files.json（含Unity meta）。没有编辑 Core 条件/EventBus/EUI 生命周期/通用Table生成器，没有修改 Templates~/ParentSnapshot~/生产启用表/主场景。

## 与 D1 的实现取舍

1. 保留原纯编译器；通过其叶编译回调取得观察计划，再按已验证表达式深度遍历对齐节点。每节点独立采样；相同参数叶的采样合并不是默认优化。依赖预收集及同功能/同源共享已经实现。
2. scope 使用整目标租约，拒绝不同slot/跨scope重复拥有同一目标；需要组合表现时使用一个Custom presenter。比按单个属性租约更保守，不限制所需Hide/灰态/提示组合。
3. 实际中心生成字段为原生 Button。没有通过反射初始化 EUIButton；公开 EUIFeatureTarget 直接支持 EUIButtonEx，并以 canClickWhenLocked 保留灰态点击。原 EUIButton 包装器路径仍支持。
4. 夹具先经标准UI中心和Table管线生成真实产物，再把Table生成代码/bytes按原字节保留到测试程序集下，恢复生产Catalog/manifest/页面注册。由于生产生成目录被恢复，B使用全表生成事务（仅4张夹具表），不声称执行了生产环境BakeCurrent。配置Definition最终保存为测试 .asset.txt/.meta.txt，退出活动表发现；其源CSV与UI中心原路径保留供验收。
5. 源fixture安装使用真实安装器与维护源目录；安装记录中的SHA是显式测试输入，repository=fixture://uncommitted-workspace-source，revision=local-test-only，另有fixture-notice.txt。没有创建bundle.json/sourceCommit或正式分发包，不能当作已发布来源证明。

## 技能首次接入 A 与二次接入 B

原始输入：evidence/skill-input-A.txt、skill-input-B.txt。执行前读取新SKILL.md及实际手册/API，检查capability和项目现状。原始未接入页面、用户骨架和只读数据输入保存在 evidence/skill-raw-input/；UI中心创建回执为 raw-ui-create.json。

- UI：FeatureGateFixturePage；Prefab GUID e576df9124b5cff45bd1f5862112c502。实际生成路径 Assets/Game/UI/Runtime/Module/FeatureGateSkillFixture/ 与 Assets/GameResource/Resources/UI/Module/FeatureGateSkillFixture/Prefabs/。
- A：从无FeatureGate接线输入，创建项目条件工厂、四表、一个显式Enabled=true的测试Module（自定义Phase982071），接入Building/Quest只读接口与变化流；一个UI_PLAYER_INFO；3个slot分别Hide、EUIButtonEx灰态可提示、普通Button禁用；用户点击及非UI方法均Query同一Host。
- A真实行为：建筑2/任务未完成时隐藏；先完成q_intro仍不开放，再升3自动显示；回退1恢复锁定，正式操作计数不增；无关源key不增加读取/回调。HideViewOnly/Restore、Pause/Resume、已开重开、同slot重复绑定、3次缓存关闭重开、Module停用/重激活、目标Destroy、最终释放均覆盖。
- B：实际最小编辑3张已有CSV：minimum3→5，增加extra节点/e_extra边/p_extra参数，不改原feature key或旧ID。重新标准生成及加载；等级3拒绝，等级5但q_extra未完成仍拒绝，q_extra完成才开放。相同真实EUI生命周期用例再次通过。
- A→B UI用户文件和Binding SHA256完全相同（skill-B-ui-code-hashes.json）；差分为 A-to-B-*.diff；阶段源表和生成结果在 stage-A/、stage-B/。只有一个集成Module、一个功能key、3个slot和一个用户入口handler。
- A/B开放/锁定截图 stage-A/B-open/locked.png 已实际查看；正常打开/隐藏、灰态/锁图标/原因可见，文本无截断。Play轨迹见 play-stage-A/B.txt。

性能结论仅限计数：同功能3个展示订阅共用2个源（Building/Quest各1）；无关key读取/回调增量0；一次匹配变化每功能只重算一次；关闭/释放后两源订阅均回0。B新增任务叶提高Quest读取次数，未宣称UniRx天然更快或零分配。

## Unity 编译与限定验证

所有代码批次通过Unity MCP refresh_unity compile=request主动请求。按同一实例 ember-unity-framework@b23e9b768e85ed30 确认编译/域重载、非compile/update、已加载新程序集MVID，再查Console。域重载短暂断连时不重复编译请求，间隔30秒恢复；没有使用Editor.log/BatchMode/dotnet替代。

| 验证 | 结果与证据 |
| --- | --- |
| 原FSM条件兼容 | 13/13，job522a2be624c74350b8c7fb5f84289dbe；旧命名空间首次过滤为0例，纠正后13例，不能把0例作通过证据 |
| 新Runtime/Module + capability +旧EUI兼容 | 31/31，job6a059cbd796b4f14bfe2e7273743607d，1.335秒；editmode-final.json |
| A真实EUI | 1/1，job5e0afbd9089346ae88c8a6337d2e5441，0.936秒；play-A-final.json |
| B真实EUI | 1/1，job46c666253c3b44bcb098a4085a2ac87c，0.989秒；play-B-final.json |
| 两条补充生命周期 | 2/2，jobe810b283d1794c4ebfb1704f1bdded2c，0.658秒；editmode-final-extra-two.json；范围仅ObservedReadinessFallsBackAndRecoversWithCurrentData / RecycledTargetAndServiceReplacementRejectOldUpdates |
| 四表Editor语义/装配检查 | valid=true、diagnostics0、tables4、feature1、integration1/Phase982071、missingApi[]；final-table-and-integration-inspection.json |
| 源fixture安装 | 维护源catalog13项可读，真实installer写隔离目标并再次Inspect=Current；包含于31例，source-install-fixture/留证 |
| Skill格式/链接/差分 | quick_validate在Python -X utf8下通过；新增手册链接无失效；git diff --check通过 |
| 正式bundle | -Check按规则拒绝未提交技能源；没有运行build，AISkills~/无改动；bundle-boundary.txt |

实施中修复了两个实际问题：Windows默认Python编码损坏新测试BOM造成CS1529，改为显式UTF-8后重新编译；真实Play目标销毁时恢复active触发Unity错误，改为销毁中只释放、不写目标后重跑A/B通过。初次无效Play初始化和失败堆栈单独留证，不作为通过结果。

## 逐项自检

| AC | 本阶段判定 | 证据/范围 |
| --- | --- | --- |
| AC01 | 通过（本仓库自检） | 原FSM13例、观察参数/AND/OR/NOT/错误优先、Table非法引用/环/孤儿/Order；原签名与短路未改 |
| AC02 | 通过 | 实际Definition/CSV→标准管线→生成Catalog/Binding→Engine.Load→TryBuild→UI；A/B门槛与新增任务组合改变结果，UI代码hash不变 |
| AC03 | 通过 | Building/Quest独立接口与流；首查无订阅/无历史事件、短路反例完整采样、精确key无关增量0、共享计数 |
| AC04 | 通过 | 当前查询、首值、多消费者、完整状态去重、进度、回锁、流异常/完成、Dispose重入；补充用例实际覆盖观察中的Ready回退/恢复 |
| AC05 | 通过 | 真实中心Prefab经EUIManager/EUIViewEngine打开，Hide解锁、EUIButtonEx提示、普通Button禁用、锁图标/文字/业务Query |
| AC06 | 通过 | Hide/Restore、Pause/Resume、显示重开、缓存Cleanup后Logic重建、重复slot/旧句柄、目标Destroy、最终释放；补充用例实际覆盖目标复用及换服务 |
| AC07 | 通过（限定范围） | 抽象可选Module、显式Enabled/自定义Phase、服务冲突保护、幂等/停用/重启、EventBus适配只释放自己；Collector通过注入单个已知测试entry驱动相关phase，未启动全产品扫描 |
| AC08 | 本地通过，正式分发未执行 | capability真API正/缺层/未知能力/旧签名、source fixture安装、实际技能A/B无重复；不等同已发布bundle或外部项目首次安装 |
| AC09 | 通过 | MCP显式编译、完成时间/MVID及Console、限定行为与测试；没有全量重测；最后编译完成1795161039464、域重载完成1795161047699（Unix毫秒），测试程序集MVID807140cc-66c7-4493-bebe-0d296d7141a9 |
| AC10 | 通过（实施自检） | 手册/技能/样例最终API一致；外部消费和正式发布边界明确；独立验收尚未开始 |

## 保留与复验入口

- 基线保护：evidence/baseline-preservation.json。原 .gitattributes、bundle脚本、QualitySettings SHA256相同；ai-skills.md去除本任务新增段及历史数量澄清后与原文一致，换行任务内容完整保留。生产Table生成文件/manifest/meta与页面注册/meta逐字节一致。两个原未提交字体文件未主动编辑。
- 执行期间新观察到 EditorBuildSettings 添加TopdownArena，属于其他工作，保留。slnx由Unity为新增程序集更新，列入本任务文件清单。自动收集的FeatureGate日志配置已移除，不把测试日志标签留进生产base配置。
- 收尾已注销夹具服务、释放源，退出Play并恢复FrameworkScene；不常规启用任何业务。测试代码受UNITY_INCLUDE_TESTS与测试程序集隔离，Module仅自定义Phase；不修改Global/Gameplay生产装配。UI资源保留在中心标准路径供独立验收，不作模板保存。
- 复跑最终B：经MCP编译/检查后运行 Game.FeatureGateSkillFixture.Tests.FeatureFixturePlayTests.RealEuiUnlockRelockAndRepeatLifecycle；fixture现有生成代码/bytes足够，无需恢复活动Definition。
- 重做源表通路：调用测试Editor FeatureFixtureTableAuthoring.Apply(3,false)恢复A或手工最小编辑源行后BakeSources("B")，然后MCP编译及同一Play测试；完成后IsolateDefinitions()退出生产表发现。该工具仅操作上述夹具与已备份的标准生成产物，禁止拿它当通用消费技能实现。
- 独立重做未接入技能：使用skill-input-A/B、skill-raw-input快照和最终SKILL.md；快照包括原始用户骨架及Prefab/Binding，不把已经写好的接线测试当作首次接入。当前完成接线的用户文件/Module需在明确夹具范围保存后回退，避免与保留测试属性冲突。
- 未执行：外部消费项目、正式技能源提交/bundle构建/发布/tag/升级安装、模板Save/Bump/部署、全量/长时测试。未授权动作不影响本地功能与等价接入已经完成的事实。

本阶段完成后由主对话核对、派发独立验收并归档；不创建下一阶段、不反向发消息、不清理仍需验收的任务证据。
