# EUI 单块旋转缩放

任务 `20261124-transition-single-block-rotation`，2026-11-24（Asia/Shanghai），记录修订 r3。当前状态：已完成实现、本轮 Unity 编译与增量自检、证据归档及本任务临时目录清理；尚未提交或发布。

执行模式为用户已选的简化单对话；来源对话 `01a20b69-199d-70a0-892d-e895004b04b7` 留作之后发布入口。本记录是任务唯一正式交接入口。验收性质为本对话实施自检，没有独立验收、消费端验收或用户人工签收。

## 范围和基线

归属为框架包通用 UIExtension 能力。本次增加可选单块预设和参数，不更换 Loading 默认，不修改项目业务接线、Burner、PackageCache、模板及 ParentSnapshot。排除参考视频中央卡牌、燃烧和扫描线美术以及加载系统重构。用户授权实施、调试、相关增量验证、文档和归档；未授权提交、发布、模板保存/Bump、全量测试或长时构建。

环境为 Unity 6000.5.4f1，UPM 实际解析到本地 `Packages/com.ember`，包版本 0.28.3（工作区新增，尚未发布）。开始分支 `codex/release-0.26.0`，HEAD `541efdd26ecf19e1cada1f64c11563ce554de2fd`。正式编辑身份为 base 0.13.1，`Assets/Editor/EmberEditingTemplate.json` 的 contentHash 为 `fff38d81226dc2f71272b6f96503463c`；base 无专属 glossary。GM/构建管线/字体等既有未提交内容保留，原始状态在证据归档 `baseline-status.txt`。

## 最终方案与文件索引

| 文件 | 内容 |
| --- | --- |
| [EUIBlockEnums.cs](../../../Packages/com.ember/UI/Runtime/Components/EUIBlockEnums.cs) | 追加 `SingleBlockRotation=14` 和错开间隔默认 0；保留旧枚举值。 |
| [EUITransitionBlock.cs](../../../Packages/com.ember/UIExtension/Runtime/Components/EUITransitionBlock.cs) | 默认 false 的运行时单块开关、Inspector 预设、角度/方向、平均角速度、1×1 整图、覆盖尺寸、共享曲线采样、生命周期与预览；复用现有对象池和受控时钟。 |
| [EUITransitionSingleBlockTests.cs](../../../Packages/com.ember/Tests/EditMode/EUITransitionSingleBlockTests.cs) | 单块几何、曲线、时长、序列化枚举兼容、预览实帧和进入真实 Play Mode 的控制/生命周期用例；附同名 `.meta`。 |
| [loading-sessions.md](../../../Packages/com.ember/Documentation~/ui/loading-sessions.md#可选预设单块旋转缩放) | 正式参数、时间、曲线、覆盖、预览、贴图不透明约束与会话分工。 |

最小实现决策：不把 Editor-only `_preset` 当作 Player 的运行判据，新增默认关闭的序列化开关。进入/退出角度与顺逆时针独立，默认 90° 顺时针进入、90° 逆时针退出；进入 0.5 秒、退出 0.4 秒分别复用 `_transitionDuration/_exitDuration`，负退出时长继承进入。非负 duration 覆盖对应整个阶段，0 瞬时；无第二套旋转计时。平均角速度为角度除以实际用时，曲线决定瞬时加减速。

单块 Rotation 曲线使用归一化旋转进度，其余六曲线能力复用，旧网格 Rotation 仍为 1=360°。进入覆盖角度为带符号进入角度；退出从该角度继续按退出角度/方向旋转并缩小。覆盖尺寸按旋转后四角逆投影等比扩展，另加 0.2% 边缘余量；隐藏/覆盖端点强制正确，运行时覆盖保持期间复核视口尺寸。保持、实际渲染屏障、暂停/取消/释放继续由已有会话负责。

## 自检结果

| AC | 范围与实际方法 | 当前结论 |
| --- | --- | --- |
| AC01 | 单矩形中心旋转放大→覆盖→旋转缩小；三比例各进入/退出 5 帧实际 Unity 渲染 | 通过；单块数量、帧图及原始像素检查。 |
| AC02 | 独立角度/方向、0.5/0.25 秒预览、duration 覆盖、负退出继承、180°/秒显示 | 通过；时间字段为同一阶段用时，预览和 runtime 端点一致。 |
| AC03 | 16:9 / 9:16 / 21:9，0°/37°/45°/90°/450° 几何；全像素覆盖和退出零像素；保持时横竖屏切换 | 通过；几何涵盖宽高互换，真实 Play Mode 覆盖保持时切换 1280×720→720×1280→1280×720。 |
| AC04 | 实际 Play Mode 暂停/继续、取消、重入、禁用/销毁；4 项相关旧预览回归 | 通过；退出后 HasActiveBlocks=false，旧代次不隐藏新覆盖；停止预览清池。 |
| AC05 | MCP 主动编译/域重载、新程序集 MVID、Console，文档及证据归档 | 通过；最终 16/16、无失败/跳过，Console 无 error/warning，正式记录与 SHA-256 证据索引已核对。 |

首轮作业 `f3fbff317d2c40c8abe007b4ff8bfdaa` 为 9/16，通过实帧和旧预览；失败暴露测试夹具没有初始化 RectTransform 及编辑模式不适合测真实播放时钟。补齐初始化并用 EnterPlayMode/ExitPlayMode 后，第二轮 `3c78973c53af49f9877ff255b0cf15a7` 为 11/16，控制生命周期通过，剩余 5 项是编辑模式不自动分发运行时布局回调。编辑几何测试显式调用回调，并增加运行时 LateUpdate 尺寸复核及真实 Play Mode 保持时横竖屏切换验证。历史失败原始结果保留，不以已通过部分掩盖它们。

最终作业 `d2f25016cf1b4c9fa0bfc5cf1724a4b7`：16/16 通过，0 失败、0 跳过，测试执行 3.0234051 秒。范围为新增单块类的 12 项实例与 `EUITransitionBlockPreviewTests` 的布局重建、Inspector 按钮、公共预览清理、正式 Loading Prefab Contents 四项；没有运行该旧类会写入历史证据目录的 HorizontalBands 用例，没有全量测试或打包。

最终主动请求 `refresh_unity(scope=scripts, compile=request, wait_for_ready=false)`；新增测试源码发现阶段另经 MCP 普通 `AssetDatabase.Refresh()`（未传 ForceUpdate）后显式请求编译。编译完成 Unix ms `1795528226983`、域重载完成 `1795528232823`，观察时 idle / 非 updating。加载的 UIExtension MVID 从修改前 `106df848-414d-4517-b544-9db1ac16c131` 变为 `06b1dd18-970c-4bbe-94db-7f5669b81524`，测试程序集为 `409a7a32-4944-43a7-8a4c-c1c1faf7129e`。测试前及后 Console 核对无错误，测试后 error/warning 为 0；先前一次编译见已有 GameTables CS0436 和 MCP 重连警告，未改动其所属文件。编译后 MCP 曾短暂断连，均在有界恢复内恢复，没有用日志轮询、BatchMode 或 dotnet 替代。

测试后已退出 Play Mode，返回 `Assets/Game/Scenes/FrameworkScene.unity` 且场景未脏；本任务测试根对象为 0，正式模板身份仍为 base 0.13.1。没有保存正式 Prefab 或模板。

## 证据和交接

完整本地证据目录：`.utmp/ember-task-archives/20261124-transition-single-block-rotation/`。内容包括原始状态、修改前源码备份、最终源码快照、参考帧/元数据、各轮编译与测试 JSON、三比例 30 张原始 PNG、覆盖像素 CSV 和 `render/contact-sheet.jpg`。视频来源为用户提供的《屏幕录制 2026-11-21 165758.mp4》（16.3 秒，1136×742，30fps），实际查看已提取参考帧，没有控制播放器。

| 证据 | SHA-256 / 内容 |
| --- | --- |
| `evidence.zip` | `21ec8d5e345914d28cbac44355220efef872db8b8abf72895f36ed56cbfd9ba0`；53 个原始文件及 manifest，358925 字节，已检查 ZIP 可读和 CRC。 |
| `manifest.json` | `1c5200cfdef3b7adb48b5664b54dfe2b1dc4090916d314f0cf86612a905bd3a8`；逐文件相对路径、大小、SHA-256，全部匹配。 |
| `compile-final.json` / `tests-final.json` / `post-tests.json` | 本轮编译/域重载、MVID、完整16项结果及场景/模板/对象清理核对。 |
| `render/*-samples.csv` | 640×360 与360×640：覆盖230400/230400像素，退出0；840×360：覆盖302400/302400像素，退出0。 |

根 `.gitignore` 的 `.utmp/` 已覆盖实际归档路径，`git ls-files -- .utmp/ember-task-archives/` 为空。正式记录在 Git 工作区，本地证据不随包自动分发；需要换机器时由持有人提供上述 ZIP 并先核 SHA-256。收束仅删除本任务 `.utmp/ember-workflow/20261124-transition-single-block-rotation/`，保留完整归档和其他任务。正式链接不依赖该临时目录。

限制：实帧使用 Unity 临时 Preview Scene、World Space Canvas 和 Camera.Render；真实 Play Mode 用例验证组件的时钟、布局和生命周期，不等于产品实景或消费项目验收。覆盖保证要求容器铺满视口、无父级裁剪且贴图不透明。编辑模式改变布局后可重新点击预览获取新尺寸。没有测量引擎字体导入次数，不能宣称零导入。

发布入口后续核对：本记录列出的框架代码、测试及正式文档；工作区其他任务的授权与交付分别核对。当前任务没有项目业务或模板维护源改动，无需为此任务保存/Bump 模板。提交、包版本及发布说明、发布前检查、tag/push 等由来源发布对话按新授权办理；本对话不自动开始发版或跨对话发消息。
