> 正式归档记录；当前验收基线为 R3，仅 Unity 编辑器。当前结论见 [README](README.md)；原始证据路径对应完整证据包内条目。

# 独立验收 A4：R3 编辑器范围通过

- 日期：2026-11-26 / Asia/Shanghai；独立验收对话 `01a2125b-2b19-7f93-900d-9b3de8b78d4c`。
- 有效基线：requirements.md R3、D1 架构、I10 最终冻结。用户明确取消独立包实玩/独立进程重启/Windows帧性能与新构建要求，原稳定 R/AC 编号及功能范围保留。
- 当前结论：**AC01～AC17 全部通过，17通过 / 0失败 / 0待验证。** 本阶段未改产品；仅编辑器范围独立通过。主对话尚需核对收取并执行任务收束/归档，本对话未自行归档。
- 正式候选：hidden-object0.1.0，contentHash `ccf1c8eeeb2f39e87fe184dedd9d878d`；普通 Save `5776a3fc42436bf758fab85fd1510780` 最新磁盘历史 completed/filesCommitted=true/cleanup=completed；未封存、未Bump、未提交或发布。
- 证据：A4完整方法与边界（证据包内 `evidence/acceptance/a4/report.md`）、最终独立指纹（证据包内 `evidence/acceptance/a4/final-fingerprint.json`）、独立真实输入trace（证据包内 `evidence/acceptance/a4/run-17b0b5a0d3/independent-trace.json`）、恢复结果（证据包内 `evidence/acceptance/a4/run-17b0b5a0d3/restore-final.json`）、证据索引（证据包内 `evidence/acceptance/a4/report-index.json`）。I10原始证据前缀 `evidence/implementation/i10/editor-r3/`，下表 I10运行资料简称 `run/`，指 `run-3183577e8e/`。

## 当前逐项结论

| AC | R3独立结论 | 实际证据、独立判断与边界 |
|---|---|---|
| AC01 | 通过 | 直接核正式metadata/父链 hidden-object→ui-game0.3.2→base0.13.2、Save入口记录与History~最新0000000005 completed。活动/保存1226重新完整清单及SHA一致；相对I6仅两个Prefab+validation.md。parentSnapshot1010当前SHA一致。普通保存与封存明确分开。 |
| AC02 | 通过 | 审查I10正式FrameworkScene、真实输入三关/Result/Replay/设置/Chapters/Home/Quit链、旧World Dispose/释放trace；A4自有空档正式Start→Chapter→L1→教学→Home→Back动态通过，结束World null，无历史污染。 |
| AC03 | 通过 | A1独立规则结论与23项相关证据复用；源码102不变。I10实际L1单槽、L2三槽补位、L3组2→3→1的transaction/真实结果表明已有计数保留，未用规则直接推进替代实际场景。 |
| AC04 | 通过 | 未变AND/OR/NOT和当前事务独立证据复用；I10 L2真实红圆片推进当前两任务、完成mask3、分别奖励合计8，未来计数不变；完整三关事务与保存互证。 |
| AC05 | 通过 | I10 second-resume/second-continue原始trace与脚本：设置停表60帧、focus回调停表45帧、真实Continue确认、空白无罚、误点扣6秒、12误点Lost/结束停表；加时约+20但实际时间仅正常帧增量。focus明确为生产Unity回调模拟，未称真实OS切焦。 |
| AC06 | 通过 | A1/A2已独立验证整队列库存/非法配置与144生成，未变复用。I10实际制作窗移出gold-key后TaskNoCandidates定位，再GUI加入池/Generate恢复，截图和控件trace与生产Generate共核一致。 |
| AC07 | 通过 | A1固定seed/间距与A2真实mesh/UV/pivot/轮廓结论复用。I10三关60/100/160实例经正常碰撞输入可点通；160/300实际渲染与密度记录、预览点击图可核。300仅克隆数量/同比区域，未修改正式关卡。 |
| AC08 | 通过 | I10真实MouseState经过InputSystem/InputSurface，双向相机中心变化、惯性衰减到0、±68.856边界、拖动不收集/误点、提示后接管均有trace；独立审查实际画面与输入方法。属于编辑器自动化行为和画面观察，不称人工/设备手感。 |
| AC09 | 通过 | I10实际Use入口：提示消耗/定位/高亮后接管，加时约20秒且不改实际用时，清除12个干扰并逐项证明全队列目标并集保留；实际失败Replay恢复2/1/1，未变纯规则结论互证。 |
| AC10 | 通过 | I10首次启动仅L1可进，L1胜后L2开/L3锁，L2胜后跨章，三关记录各1且可重玩。A4新隔离正式存储再次确认首次开放状态，不写解锁或完成记录。 |
| AC11 | 通过 | I10正常Quit停止后退出/重进完整域重载PlayMode，重新配置同一隔离根并创建正式PlayerData/Progress；bootstrap-second/third及persistent-final-read真实读回三关历史与设置.35/.65；未完局counts1→新CompletionId/counts0/道具恢复。未以同内存或磁盘复制冒充重建。 |
| AC12 | 通过 | 审查实际ShowUtility、GUI draw/clip、EditorWindow.SendEvent、GUIView渲染与完整筛选→批量→池→任务→预览→定位修正→Save流程，预演OnGUI点击0→1。Save/Undo、外部源内存冲突/三版本备份/显式恢复、Play态失效保草稿证据齐全，A3保存缺陷关闭保持。未动态Load其他模板；源码身份/模块门禁与当前正式身份已核，真实失效覆盖Play态，不冒充切换父模板。 |
| AC13 | 通过 | run/first-win、15-second-win、18-third-win与实际图、真实输入事务：3/3、5/5、6/6 Won/保存，各1次、误点0，两种队列/标签/一物多用/道具/失败Replay/跨章均覆盖；教学Begin/拖动/收集/Hint完成，A4独立重放/Skip通过。用时为自动化，非人工通关速度。 |
| AC14 | 通过 | A2独立Loading10数值复用，I9静态10图与I10真实Loading1%图区分；实际GameView16:9/16:10/20:9/640小窗及安全区图未见功能性遮挡溢出，真实Touch拖动/收集与小窗触控trace有效。A4独立复验最终两个Prefab：空白滚轮命中Levels并上下滚动；640安全区Tutorial进入Guide/Skip恢复输入。GUID/Binding未变、两资源缺脚本0。无真机/独立包声明。 |
| AC15 | 通过 | 核I10三批主动MCP编译、完成/域事件与clear前Console0；当前四程序集MVID匹配I6有效源码。A4未改C#/asmdef，仅方法体内存执行，不制造无变化重编译；定向真实输入通过，最终error/warning0且未clear。七条历史夹具诊断另行如实解释。 |
| AC16 | 通过 | I10正式入口→两章三关完整UI/SceneFlow/Physics/规则/正式存储与跨PlayMode同档证据成立，A4独立审查实际方法/图/trace，定向新增复验不重复全三关。160/300各240个不同递增帧样本独立重算P50/P95一致；完整Editor帧间隔P50 15.1951/15.1829ms、P95 18.9654/17.3995ms，硬件/分辨率/限帧明确。不签独立包或每帧60FPS；取消项不恢复为待验证。 |
| AC17 | 通过 | 实读正式README/authoring/extension-lifecycle/validation与既有rules-generation/glossary，入口、物品/标签/任务/池/章节/预演/道具/严格存档及消费扩展位置明确，保存冲突/独立回读/部分写入边界真实。可视制作链已核，交接可按正式文档使用。 |

## 稳定问题与异常记录

无新增产品问题。A1-01/P1、A1-02/P2、A2-01/P2在A2/A3关闭，本轮源码指纹未变且可视链未见回归，继续关闭；原失败证据及历轮原文保留。

| ID | 严重性/受影响AC | 当前状态及独立证据 |
|---|---|---|
| I10-UI02 | P2 / AC02、AC14 | 已关闭。原正式Levels无Graphic，空白滚轮先命中Backdrop无ScrollHandler；最终透明Image alpha0/raycastTarget=true。A4从正式入口空白点首命中Levels，下滚0.99997896→0.00002227741，上滚返回，随后的Play按钮真实点击有效。见独立trace与actual-loaded-final。 |
| I10-UI03 | P2 / AC13、AC14 | 已关闭。原教学入口受开发FPS/Bottom覆盖；中间仅移位仍被Bottom拦截的失败trace保留。最终锚点(.85,.025)～(.97,.105)、同父sibling17在Bottom9之后。A4 640×360安全区范围(528.3201,22.6813)～(599.7441,49.1748)，真实点击→Guide→Skip→CanInput=true，见本轮03/04截图与trace。 |
| I10-FIXTURE01 | 验证夹具诊断 / AC15证据解释 | 非产品缺陷。I10错误使用RemoveCustomSize相对索引生成7条Invalid index，完整143条Console先导出，再按总索引修正清理、clear。本轮核原文与栈，未把clear当编译证明；A4正确清自有尺寸后7个原尺寸、QHD index5，最终未clear读取error/warning0。 |
| I5-INPUT01 | 历史输入现象 / 原AC08、AC16 | R3编辑器真实Mouse/Touch路径通过；旧Windows原生桥原因仍未知，不称修复其根因。用户已取消该地点验收，历史保留且不阻断R3。 |

## 冻结、恢复与适用限制

活动/保存canonical `d07615ababed555057f480fc4526b9b493c765148165ef6dc802670abdf93dec`，源码canonical `39161c871cae0cd4fe23098fd4e295598d46fd76974958d94c94a6df9acbda9d`。I10 291证据SHA匹配、15项原字节guard、父快照1010、原Windows档3项当前SHA一致；原稿14349以I6全内容基线复用、当前manifest及长路径清单核完整，没有再次全量读大包。无产品/真实档/父模板/PackageCache改动，无Bump/发布/新构建。

本轮所有临时输入与设置已恢复：原公司/产品、DisableDomainReload、FrameworkScene clean、选择、InputSettings序列化完全一致、两个偏好键仍不存在；仅自有尺寸删除，原制作窗口dirty=false保留。未创建Assets夹具。自己的空档和证据保留。

R3通过限定编辑器环境；自动化几何选点速度、虚拟触控、失焦回调模拟、离屏Loading静态图、Editor限帧性能均有明确证据类别，不冒充人工实玩、真实OS切焦、手机真机或Windows实测。制作中心其他模板动态Load未做，按源码身份门禁及真实Play态失效判断，不扩大到消费部署。历史Odin构建/analytics网络诊断保留，不因最终空Console改写历史。详细方法和边界见A4 report。

---

历史 A1～A3 全文与原始问题保存在完整证据包内 `acceptance.md`。
