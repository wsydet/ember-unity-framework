# A5 独立验收：关前任务确认与计时修复

2026-11-26，Asia/Shanghai。任务 `20261126-hidden-object-briefing`，R1 / 局部D1 / I11最终候选，沿用完整多对话、Editor-only。独立验收对话 `01a2125b-2b19-7f93-900d-9b3de8b78d4c`。

**结论：AC01～AC06 全部通过，6通过 / 0失败 / 0待验证。** 未发现需返工的 B-A5 产品问题。本阶段未修产品、未新建Windows包、未Bump/提交/发布，也未自行归档；交主对话核对收取与收束。

候选仍为 hidden-object0.1.0，contentHash `77caec385420434042cb2e92cbcefd8c`；正式普通Save `ace24f5b8bf1430d9135c3685c610d8b` 最新磁盘History completed、filesCommitted=true、cleanup=completed。活动/保存1234逐项一致，指纹 `b1afd102d31d4a55bbb172c5958ef3eab096943edd1efc00abc6811b2ac1fba9`；受管C#279项指纹 `10b4b3b8de4d77fc0dfeebfc4d64bc0edd3ce0218e81564689f66ae948b8f057`。没有用旧A4或I11摘要替代本轮受影响行为验收。

## 逐AC独立判断

本轮自有证据前缀 `evidence/acceptance/a5/`，自有运行根 `run-14302831ba/`。完整方法和限制见独立报告（ZIP条目 `evidence/acceptance/a5/report.md`）、诊断与恢复（ZIP条目 `evidence/acceptance/a5/diagnostics.md`）、最终指纹（ZIP条目 `evidence/acceptance/a5/final-fingerprint.json`）、证据索引（ZIP条目 `evidence/acceptance/a5/report-index.json`）。

| AC | 结论 | 独立证据与判断 |
|---|---|---|
| AC01 | 通过 | 自有新档正式Framework→首页→选关进入三关均出现正式确认页，标题/ID/75、90、110秒/图标目标/数量/开始返回齐全。读取实际Task0～2 Title/Count与FirstTasks逐项相等：L1[0]、L2[0,1,2]、L3[0,1]；世界使用同一request.Plan对象及请求ID，首次开放集逐项一致。直接核Navigation只Generate一次、SceneParticipant消费request.Plan、请求仅一次Confirm/Claim，未变随机和队列规则不重跑144组。 |
| AC02 | 通过 | 独立连续读真实帧：L1同次请求阅读5.3059034秒、L2 5.3126997秒、L3 5.3011506秒。阅读阶段无实际World/Module.Session、无创建增量或记录变化；不是在背后运行后补秒。确认后prepared阶段时钟/操作仍关闭；实际首可玩帧分别2200/9640/11257，起点75/90/110、实际0。下一观察帧2201/9641/11258中实际Session仍是完整初时/0、CanInput=true、转场false、计数和误点0、道具2/1/1。完整Plan引用和首批索引一致。L1教程未解除时另外5.3秒仍HasStarted=false、75/0。 |
| AC03 | 通过 | 自有5秒阅读→Back请求取消/pending清空/未建世界；重复确认两次真实输入只创建1个世界、无穿透计数/误点。真实误点至Lost、record=null，Replay正常转场后出现新确认请求，5.3秒后重新确认并通关。除Begin后即时官方CancelTransition外，新增独立深层中断：GameplayScene已有64实例的inactive候选、尚无会话/首可玩帧时取消，最终World数量0、pending/实际Session清空；真实重选新请求以110/0恢复并正常退出，计数3创建/3释放、历史完成仍各1。最终重进后未完L1退出1创建/1释放且无额外完成。 |
| AC04 | 通过 | 实际初次教程在prepared状态停留5.3秒，75/0且未开钟，Skip后才出现首可玩帧；教程重播另5.3秒倒计时与实际用时均不变。真实设置Push后模拟生产OnApplicationFocus(false/true)叠加恢复确认，再等5.3秒两时钟不动；真实Continue仅解除恢复确认，Settings暂停仍在，正常关闭后继续。核prepared独立门禁、World采样及I11相关6/6测试，清Pause不替代确认/BeginPlay，不固定回填时间。Focus是回调模拟，非OS切焦。 |
| AC05 | 通过 | 本轮自有隔离档通过真实InputSystem→EventSystem→InputSurface→Physics2D→生产Session/PlayerData完成三关，3/3、5/5、6/6 Won并保存、各完成1次/误点0；自动化实际用时3.4847100/5.2441207/4.1834059秒。期间一次非本阶段请求的编译/域重载中断，候选未变；保留已落盘首关，从正式入口读回后继续第二三关，不冒充未中断的一整段。随后实际首页Quit、PlayMode停止、再次完整重进，正式存储重建后逐项核三关次数/最佳用时/误点/开放状态与退出前一致；再次L1阅读/入场/未完退出不污染记录。 |
| AC06 | 通过 | 独立核正式EUI创建/生成收据、实际Prefab GUID dc4870442cd62034ca7e8b0536926c2f、8绑定及生成登记、缺脚本0。自有实际GameView1280×720/1280×800/1600×720/640×360，原区域及横3.5%纵4%安全区各截图；文本无overflow，开始/返回均在屏内且首射线是对应处理器，返回逐尺寸真实点击有效，已查看四种最终安全区图。Touch路径复核I11原输入/成功trace，A5尺寸复验为Mouse，不冒充真机。三份正式消费文档与实际契约一致。I11四次主动MCP编译/完成/域/Console及6项定向测试有效，当前四MVID匹配；A5无C#/asmdef改动，不制造无变化重编译。直接核正式Save最新History与Active=Saved1234。 |

## 方法与证据边界

真实输入只用InputSystem设备事件跨正常帧发送；按钮监听仅观察，不Invoke。几何选点/只读Hit用于选择可见目标，未直接Collect、置Won、改时间/目标/解锁或改档。场景准备期中断使用官方Fsm.CancelTransition作为生命周期夹具，其余通关走正常输入。确认页与世界同一计划，不是复制另一关卡或重新Generate。没有用实现自身记录的RemainingAtStart单独证明起点：独立monitor还在下一实际帧读Session、CanInput、FSM、目标和道具状态。

原任务未受影响的生成/库存/几何/制作工具规则沿正式历史结论复用；新确认流程、三关及跨PlayMode、布局均在本阶段相关范围动态执行。没有全框架测试、Windows运行或消费部署。编辑器虚拟Mouse/Touch与自动选点不代表人工手感或硬件触控。

## 失败记录、保护与恢复

无新增 B-A5 产品问题。首轮独立夹具的控件名、关闭动画等待、Replay等待、被安全检查拒绝的循环写法，以及只读诊断的obsolete API错误，均按真实结果留存，未删原error/trace，见diagnostics.md（ZIP条目 `evidence/acceptance/a5/diagnostics.md`）。I11修前Back遮挡问题、原触控首次未触发和传输告警也未改写。

一次非本阶段发起的编译/域重载触发来源未知，未推断为产品缺陷。候选1234项当时及最终SHA均未变化；找回唯一原序列化匹配的InputSettings对象后恢复，未覆盖任何源码。MCP空失败/未送达按30秒有界恢复，不盲重放Play/场景请求；中断段缺少完整trace不记为完整通过。后续独立证据补齐全部AC。

最终已恢复原公司/产品、EnterPlayMode true/1、FrameworkScene clean、Selection、原InputSettings完整内容与偏好键不存在状态；无A5设备/设置，7个原GameView尺寸、QHD index5，原作者窗dirty=false未操作。245项本阶段写前guard及52份真实默认/Windows档只读SHA全部一致，其中26份ProjectSettings与83份字体保持；slnx与I11只读快照SHA一致。I11证据105项SHA未变。最终error/warning读取0条，A5未clear Console；不能据此抹去I11历史MCP警告或A5夹具方法体错误。

本轮所有报告、方法体、图片、隔离PlayerData与Guide快照均在新任务证据目录。旧正式任务和旧归档未写入，未Bump/发布。当前验收已通过，主对话仍需收取并统一归档收束。


原始证据路径指完整证据ZIP内的条目，获取方式、SHA与清理状态见[完成记录](README.md)及[evidence-index.json](evidence-index.json)。原稿、失败尝试及全部隔离档已完整归档，当前正式记录不依赖临时目录。
