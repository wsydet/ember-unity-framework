> 正式归档副本。记录中的 `evidence/`、`prompts/`、`player-witness/` 等相对历史路径统一映射到完整原件目录（原路径 `../../../.utmp/ember-task-archives/20261124-build-pipeline-gm-isolation/originals/`）。当前状态以 [handoff.md](handoff.md) 为准。

# I3 Windows 真实构建与运行回执

本文件前段保留原实时操作记录（历史检查点，不能作为最新结论）；末段为2026-11-24北京时间的最终实施回执。输入R1/D1/H13—H15，Windows P1—P5已授权，Android本轮不实测。沿用完整模式，由主聊天收取后安排独立复验，不自行宣告整个任务验收完成。

Started UTC: 2026-11-24T06:15:33.2841102Z
Input H13/R1/D1/V2; Windows P1-P5 authorized. Android excluded.
Baseline: evidence/i3-baseline-manifest.json / i3-editor-baseline.json; 84 candidate and 12 protected matched.
Task witness and controller are temporary; both must be removed and compiled after the batch.
Computer Use Unity window read denied: Computer Use was not approved to use unity. No alternate desktop route used.
Witness compile attempt 1: ShowPopupPage API mismatch; corrected to verified current ShowPopup before any Player.
No Player build started yet.

Resume H15: user started, then accidental physical Escape stopped Computer Use; user explicitly resumed again.
P1 real build succeeded 91.361s; Prepare actual options262145, buildNo1, restorationErrors empty.
P1 first restricted/long-path launch failed before Unity runtime (Mono library load); retained failure logs.
P1 401-file short mirror verified 0 hash differences; normal desktop process launch succeeded. Runtime Main/app1.2.3/dev metadata/dev Policy, auto probes passed, errors/logs empty.
Desktop now locked on first resumed screenshot; no input sent, unlock requested. P2 build proceeds independently, no second Player launched while P1 remains.

I3-001 confirmed in actual P2 Player: direct GM pages become visually present after EUIPage.CompleteShow resets root CanvasGroup alpha/interactable/raycast. Screenshot and raw witness retained. Provider reads/executions/gesture/time side-effect guards remained zero.
Necessary minimal fix is durable GM-owned Canvas/Graphic/raycaster/selectable suppression, independent of common page presentation. No common UI framework or binding edits. Witness observes effective render/input surfaces, still records raw CanvasGroup.
Affected evidence: initial P2 Release runtime fails; P1/P3 Dev source branches and build/metadata/number results remain historical valid evidence. One P2 Release rebuild is necessary after fix; later P4/P5 use same corrected source. All original attempts retained.

## 最终实际结果

Unity6000.5.4f1 / Windows64 / Mono，HEAD `541efdd26ecf19e1cada1f64c11563ce554de2fd`、分支codex/release-0.26.0，base未切换、框架0.28.3。五个用例均完成真实构建及运行，发现一项相关Release缺陷后必要重建P2一次，共六次真实BuildPlayer。没有模拟Executor冒充Player，没有全量测试。

| 用例 | 环境/类型/来源 | 构建与运行 / BuildNo | 原生秒数 | 实际 options |
| --- | --- | --- | --- | --- |
| P1 | dev / Dev / 全局四个有效场景，无独立Profile | 通过 / 1 | 91.361 | 262145：Development+CompressWithLz4 |
| P2初次 | dev / Release / 无独立Profile | 构建成功 / 2；运行失败I3-001，4条见证错误 | 103.647 | 524288：CompressWithLz4HC |
| P3 | i3qa / Dev / 无独立Profile | 通过 / 3 | 51.610 | 262145 |
| P2修复后 | dev / Release / 无独立Profile | 通过 / 4 | 65.189 | 524288 |
| P4 | i3qa / Release / 真实Player与Quality覆盖Profile | 通过 / 5 | 38.421 | 524288 |
| P5 | 原生非Development+GAME_DEBUG / 同Profile | 通过；无Ember metadata，不推进编号 | 85.177 | 536870912：DetailedBuildReport |

六次原生构建合计约435.406秒（7分15秒），最终五份运行通过产物的构建合计331.759秒；实际构建时间段北京时间19:13—20:05，包含桌面/配置/暂停等待，不能把整个聊天跨度当构建耗时。P2初次在构建、产物与恢复成功后已正常提交编号2；独立运行后才发现UI缺陷，运行自检不属于现有Runner的构建事务，因此没有倒退已提交编号。P2修复后新attempt取4，最终任务独立State高水位5，P5前后State SHA完全相同。正式State始终不存在。

## 实际执行、产物与版本

P1—P4使用真实EmberBuildRunner.RunWithExecutor与EmberUnityPlayerExecutor，不替换BuildPlayer；原生Table/Localization预处理器、PrepareForBuild和Report选项守卫确实执行。P4使用Profile专用重载；P5直接原生Profile BuildPlayer，不伪造metadata/编号。持久operation.json记录队列、运行、结果；工具超时先查询原操作，未重放结果不明构建。

P1—P4（含初次P2）均prepared=true、artifactVerified=true、recoveryRequired=false、restorationErrors=[]，前后API临时字段一致。请求、实际包内build-info和运行读取metadata逐字段一致。时间字符串仅规范化等价UTC精度，PowerShell序列化裁尾零不算差异。三段AppVersion1.2.3、ResourceRevision7、ResourceVersion1.2.3.7，i3qa/I3 QA与endpoint=https://validation.invalid、marker=windows-i3实进包。

实际Application.version为1.2.3，P5原生包为原项目0.1.0。额外实读exe FileVersionInfo：六份均FileVersion=6000.5.4.13979871、ProductVersion=6000.5.4f1 (d550df8bd089)，保留Unity引擎版本。D1 §4允许Windows文件版本沿Unity规则，不能声称PE版本已改AppVersion。正式手册原“Windows应用版本采用AppVersion”过宽，已修为运行版本与PE版本的实际边界；不新增PE资源改写。Android字段投影沿已有模型/Editor证据，本轮无APK/AAB/IL2CPP/设备实测。

P1两次受限启动在Mono加载前失败，日志保留，未因此重建。后使用逐文件SHA一致的短镜像正常桌面启动。P1/P3各401文件，原P2/修复P2各232，P4 231，P5 245，均0差异。所有实际输出与镜像保留供复验，不是发布包。最终Get-Process枚举无Player；早先CIM拒绝权限所得空数组未当成功，players-final.json写明更正。

## I3-001根因、修复与证据影响

初次P2实际截图出现旧GM：EUIPage.CompleteShow会把根CanvasGroup的alpha/interactable/blocksRaycasts恢复，覆盖Release兼容壳的隐藏。原见证4条错误，provider/命令/手势/时间防线仍为零副作用，但不能抵消UI泄漏。

产品最小修复只在Assets/Game/UI/Runtime/Module/UIFoundation/GMReleaseView.cs：除CanvasGroup外，关闭**该GM自有子Canvas、GraphicRaycaster、Selectable交互及Graphic.enabled/raycastTarget**。公共Page生命周期、普通兄弟/父页面、GUID/Binding不改。真实MCP短时隔离场景探针模拟CompleteShow重开根标志，验证GM表面保持关闭、普通兄弟不变、幂等，通过并关闭场景；非全量测试。

见证v2由只看根alpha改为观察实际enabled Graphics/raycasters/raycastTargets全0，仍记录真实根alpha=1/raycast=true。实际截图和普通设置页鼠标可用共同证明无渲染/遮挡，不只接受passed字段。v1/v2冻结源码及索引分别保存。

原P2运行失败证据在P2-before-fix，搬迁时尚被日志占用的余件在P2-move-remainder，不删除。P1/P3为修复前同一Dev程序集MVID `30d1696e-ca2f-4e2f-91a5-0b887fbdfad2`；helper仅在Release分支调用，复用其Dev行为证据，**不声称五包由最终完全相同源码指纹构建**。修复后P2/P4 MVID同为 `fdc04796-6d6d-4a11-a325-a0bd46344014`；P5 `421edc39-eaf0-43f3-aee0-0a1fc83757e3`。

## 真实Player行为

- P1/P3进入真实Main，Debug.isDebugBuild/编译DEVELOPMENT_BUILD/Policy均true，GAME_DEBUG=false；getter被调用、安全动作执行1。P1实际SoftGlass危险动作弹确认并接受，无害计数1；真实右键切换收藏，时间滑动至1.99x再复位1.00x，普通Settings鼠标打开、Balanced显示120FPS/VSync1。旧GM facade亦调用无异常，但旧版全部物理控件未逐个签收。
- 修复后P2/P4真实Main无GM；直接打开两套定义、触发Button/Toggle/Slider等残留回调后，enabled Graphics/raycasters/raycastTargets均0。provider getter/可用性getter/命令/确认/手势计数全部0，时间1→1，GM不改背景。普通背景0→1、帧率73/vSync0业务API有效；P2真实点击Main设置按钮并打开Settings，未被透明GM挡住，无运行异常日志。
- P5真实非Development、GAME_DEBUG=true、Policy=false，包内无build-info，加载产生UnityNative/404缺metadata诊断，但errors/logs数组为空；两套GM及直接回调同样零副作用、无可见或可命中图形，普通背景/帧率正常。原生入口没有虚构Ember编号或metadata。
- Submit/pointer/长按Update部分链由Player内合成事件调用；真实右键/危险确认/时间滑动补充。**不将合成事件当物理鼠标长按、触屏或所有旧GM交互通过。** Release退出相关直接回调未退出Player，最终任务按钮/窗口正常关闭。

每份assembly-evidence.json含实际DLL SHA/MVID及20个定向方法的IL/calls：Release入口/Registry/Favorites/Gesture为空或固定返回、视图为兼容抑制，Binding保留而无危险listener重建；普通背景/帧率仍有实现。P5残留宏包仍是Release分支。GM类型/资源用于兼容保留，**不宣称全部裁除**；验证二进制包含witness，源码已在结束移除并重编译。

## Profile、GUI与限制

任务Profile GUID c557e4e38ba70624988aa8be8940a86e，四个base场景override。用户通过正式Unity UI添加Player Settings和Quality Settings，未写私有字段伪造。Player YAML973行，真实Quality子对象BuildProfileQualitySettings仅PC、default PC，区别于全局Mobile/PC；运行PC/PC_RPAsset一致，不声称默认Mobile或空覆盖成功。

P4前后Profile磁盘SHA均 `58DE0DCC939661CBC21A2E8C63F57F59C8DF59607F8E5FED799E82F78193B290`，Quality JSON一致，版本临时1.2.3后回0.1.0，实际Localization SaveAssets链及恢复无错误。**dirty时点限制**：较早root dirty=false、较晚true，未保留Snapshot精确瞬间dirty，不能断言两次独立观察即恢复失败或完全一致。Quality dirty观察false、Player覆盖dirty观察true。原dirty/第三值/额外内容/跨域Recover安全证据沿I2/V2，不与P4拼成不存在的完整单次见证。

设置页通过真实UI新增new/New并保存，删除产生未保存草稿，离开到Player页再返回仍保留；显式磁盘重载恢复两环境。预检按钮实际清楚显示“活动Profile未保存，需显式保存”；这是P5结束后的Profile状态，不覆盖此前P4预检通过。没有为补GUI构建按钮再启动第七次构建，实际集中Runner由MCP发起。非法ID/选择等模型边界沿既有测试，身份视觉矩阵未通过切模板/伪造身份补测。

## 编译、域重载及Console

首次临时见证ShowPopupPage错误在任何Player前修为现有EUIManager.ShowPopup；普通发现后显式编译。I3-001修复后再次编译/域重载、短时helper探针，再冻结v2。结束移除见证后MCP实际执行AssetDatabase.Refresh及CompilationPipeline.RequestScriptCompilation，未强刷字体。最终compile started=1795522679419、finished=1795522688984、domain reload after=1795522697338，ready、非编译/非更新/非Play。

| 最终已加载程序集 | MVID |
| --- | --- |
| Assembly-CSharp（无witness） | 3aeb7ee2-547f-41e0-b9a9-8628fc327a5e |
| Ember.BuildPipeline.Editor | e8ac808b-98dc-4946-bdf0-0e9c200598ba |
| Ember.BuildPipeline.Editor.Tests | 56cc5014-7656-414b-ad33-12030234a5bd |
| Ember.BuildPipeline.Runtime | d1250cf9-98b2-41e4-a815-a103fcf1f781 |

最终Console错误0、告警3：既有GameTables与Game.FeatureGateSkillFixture的CS0436一条、重载时MCP WebSocket断开两条；未清Console。收尾MCP临时片段曾误写UnityEditor.Resources，被CodeDOM拒绝，改UnityEngine.Resources成功；不是落盘脚本/Player失败。队列/编译ping不响应先查原请求，未重放。桌面权限拒绝、锁屏、物理Esc停止均保留，用户明确继续后恢复，没有绕过安全。前轮Unity重启属于I2历史，未视为本轮成功。

## 恢复清单与工作区保护

50个唯一备份路径/原存在性全匹配，12用户保护全匹配，84产品候选索引0漂移；相对I2只新增修改helper与正式手册两文件。所有恢复写前有窄guard，恢复前内容已归档。

| 项目 | 最终状态 |
| --- | --- |
| 平台/Profile/场景 | Windows64、无独立Profile，FrameworkScene单场景非dirty、非Play |
| 全局列表 | 原五项顺序/GUID/原enabled字节，含原失效TopdownArena，非永久修剪 |
| 临时字段 | DefaultCompany/ember-unity-framework、version0.1.0、AndroidCode1、Dev/Debug/Profiler/Deep/Wait/AAB原false，原Standalone宏精确恢复，无GAME_DEBUG |
| 原文件 | 全部ProjectSettings备份一致，字体/QualitySettings/slnx用户改动原字节保持；Unity原生batching与UnityConnect字段回原 |
| Localization | Source/CSV/输出及meta原哈希；SaveAssets新增ExternalSourcePath空字段已归档并窄guard恢复 |
| URP派生缓存 | PC_RPAsset预过滤与全局runtime列表回HEAD原字段；两文件本轮前Git干净且差异仅原生派生项，保留编码/换行。无原raw SHA备份则不声称有该基线 |
| 任务临时源/Profile | 核对GUID/文件集合后删原不存在的witness与Build Profiles目录/meta；最终程序集无witness/controller类型 |
| 配置/State/偏好/草稿 | 正式两JSON及原不存在prefs.json均不存在；Build.*无残留，SessionState三原缺失键仍缺失 |
| 恢复日志/Player | pending空；所有任务Player已关闭 |
| 留存资料 | 独立validation-state高水位5、六份输出/短镜像/失败历史保留；隔离验证AppData/PlayerPrefs保留，原应用数据未使用 |

失效场景细节：磁盘原enabled:1、GUID/path字节全恢复；公开API设置后即时读true，Unity后续对不存在场景读取自动归为内存false。两读数分别保留，未反复强制覆盖或虚构场景；初始未记录该项单独API读数，不声称跨时间内存enabled完全相同。原磁盘与12保护仍全匹配。隔离AppData位于AppData/LocalLow/EmberI3Validation/EmberI3Player，作为运行资料保留，不擅自删除系统/用户数据；空Library缓存目录可留存，正式数据无新增。

## AC覆盖与后续

| AC | 本轮新增证据 / 剩余边界 |
| --- | --- |
| AC01 | GUI保存/重载/草稿/预检错误、真实集中Runner；没有额外鼠标点击构建/身份视觉矩阵 |
| AC02 | UI新增保存/删除草稿、i3qa参数实进包；非法ID模型沿I1/V2 |
| AC03 | 两环境×两类型真实矩阵与P5完成 |
| AC04 | Release直接回调/IL、I3-001修复后实际重建；Dev右键/确认/时间；物理长按/触屏/全部旧GM控件未全覆盖 |
| AC05 | Main、普通Settings/背景/帧率实测；兼容类型资源保留，非全裁除 |
| AC06 | 无Profile/非空Player与Quality Profile/处理器/最终options实构建，原失效列表恢复 |
| AC07 | 版本metadata/运行/options对账，Windows PE边界修正文档；Android未实测 |
| AC08 | 六次字段/磁盘恢复与成功高水位，P5不推进；原生取消/真实镜像故障未新测，异常/第三值/跨域沿I2/V2；Snapshot dirty时点限制保留 |
| AC09 | 六attempt、产物metadata、State对账；初次P2构建成功与运行失败分开 |
| AC10 | 主动MCP编译/重载/Console、真实Player与短时helper探针；未全量 |
| AC11 | 平台/源修复影响/未覆盖边界明确、正式手册更新 |
| AC12 | 两产品文件变更、84候选/12保护，无模板保存Bump/提交/发布/升级 |

主聊天下一步独立复核I3-001与实际产物，决定原生取消/镜像故障、完整物理手势及身份视觉矩阵是否另轮补足。Android按用户边界继续未实测；不自行改未覆盖AC为通过，不重复索取Windows授权，不创建下一聊天/反向发送/归档任务。

## 文件索引

- evidence/file-index.json：当前84产品SHA；file-index-i2.json保留原84；i3-windows/candidate-delta.json仅helper/手册。
- evidence/i3-baseline-manifest.json、i3-originals/：原字节/原存在性；i3-windows/pre-restore-*、restore脚本保留恢复前内容和guard。
- i3-windows/case-summary.json、artifact-versions.json：自动断言请求/产物/运行metadata、恢复、副作用及PE/镜像数量。
- i3-windows/P1…P5/：operation/result/assembly-evidence/run日志/启动/截图；P2-before-fix与P2-move-remainder保留原失败。
- i3-windows/builds/、P5/native-player：真实原输出；frozen-witness与frozen-witness-v2保存见证源码。
- profile-before-p4.asset、profile-before/after-p4.json、profile-disk-restoration-observed.json：实际覆盖/恢复；p5-before.json与p5-compile-state.json：宏/非Development输入。
- suppression-fix-test.json：相关短时Editor断言；settings-ui-*：GUI截图、保存JSON/草稿。
- compile-request.json、final-compile-state.json、final-runtime-state.json、final-additional.json、restored-scenes.json、final-console.json：收尾编译/加载/真实读数。
- restoration-check.json、restoration-summary.json、protected-final.json、candidate-final-check.json、players-final.json：最终核对；evidence/i3-evidence-index.json为本轮总索引。

I1/I2/V1/V2回执与证据保持。未提交、模板保存封存Bump、发布、升级、切模板、Android构建或全任务归档。
