# Ember 0.29.0 发布说明

2026-11-25（Asia/Shanghai），基线 v0.28.3。本版内容、七套模板及本轮定向验证已完成；发布身份由 origin/main 与 annotated v0.29.0 的 peeled commit 一致性核验，网络回执由发布任务归档。

## 本版内容

- 新增 `Project Settings > Ember > Build` 和 `Ember/Build/构建管线`，复用 Unity 平台、Build Profile、场景登记及 Player 设置。
- Environment 采用稳定 ID 和显示名，默认 `dev / Dev`，可由项目扩展 Test/Staging/Prod 等环境；与 Dev/Release 构建类型独立。环境名称不决定 GM 资格。
- 三段 AppVersion 与非负 ResourceRevision 组成四段 ResourceVersion/BuildVersion；第四段为资源修订号。BuildNo 单独管理，仅在构建成功、临时设置恢复及权威成功状态提交完成后持久化。
- 构建前校验版本、场景、目标、输出与调试选项；临时字段写前登记、回读和恢复，失败/取消保留错误结果，不推进成功编号。记录环境、类型、版本、编号、目标、状态和产物路径。
- GM 在 Editor 和 Development Player 中保留调试体验；非 Development Player 自动屏蔽入口与执行能力。残留 GAME_DEBUG 不赋予 GM 资格，构建管线拒绝手动注入 Unity 内置平台/开发宏。类型、Binding、GUID、无副作用兼容接口及相关资源保留，没有全面资源裁剪。
- 新增可选“单块旋转缩放”预设：中心旋转放大、覆盖保持、旋转缩小退出。进入/退出的角度、方向和阶段用时独立，显示平均角速度；曲线决定瞬时快慢，duration 覆盖对应整个阶段。复用颜色、整图、曲线、对象池、受控时钟、暂停/取消、生命周期和编辑器预览，保留旧网格预设和 Loading 默认效果。

构建使用说明见[构建管线](../../Packages/com.ember/Documentation~/manual/build-pipeline.md)，转场参数与覆盖约束见[Loading 会话](../../Packages/com.ember/Documentation~/ui/loading-sessions.md)。本版不接入热更运行时、HybridCLR、补丁/CDN 发布或完整 CI 系统。

## 模板交付

| 模板 | 内容版本 | 兼容框架 | 父基线 |
| --- | --- | --- | --- |
| base | 0.13.2 | 0.29.0 | 根模板 |
| lane-defense-2d | 0.2.2 | 0.29.0 | base 0.13.2 |
| platformer-2d | 0.14.2 | 0.29.0 | base 0.13.2 |
| source3d-2p5d | 0.7.2 | 0.29.0 | base 0.13.2 |
| topdown-2d | 0.2.2 | 0.29.0 | base 0.13.2 |
| ui-game | 0.3.2 | 0.29.0 | base 0.13.2 |
| visual-novel | 0.23.2 | 0.29.0 | base 0.13.2 |

七套模板实际内容均与实时/封存 hash 一致，六套派生父快照均为 base 0.13.2 / `6a7942a9620e1f28d00bf193f339fced`，谱系校验无问题。正式 Save/Bump/父同步均 completed、文件提交与清理完成、无 Recovery；未直接编辑模板快照或 ParentSnapshot。

用户确认四处 KeepChild：platformer 与 topdown 的 GameInitState.cs 保留玩法初始化，platformer 与 source3d 的 Module 目录保留 GUID；其余 GM 更新全部吸收。初始化中的 ShowGM 调用在 Release 进入新的无副作用接口，目录元数据选择不阻止下层脚本更新。小说六处父级未改的字体/GUID 配置按保留无关改动的原授权保持。13 份冲突关联文件原字节均保留。158 项夹具、字体草稿及页面登记从保存范围排除后已完整恢复，原始工作区其他改动保留。操作和证据索引见[发布任务](../tasks/20261125-release-0.29.0/README.md)。

## 已完成验证与限制

正确框架实例、Unity 6000.5.4f1、embedded com.ember 0.29.0。恢复原工作区后已主动通过 Unity MCP 普通刷新并请求编译，确认本轮编译/域重载、新程序集和 Console。编译无错误，保留一条原有开发夹具 GameTables 类型重名 CS0436 警告；未修改其所属代码、未清空 Console。19 项配置/版本/环境矩阵/Release 选项与保留宏定向 EditMode 用例通过，0 失败、0 跳过，测试执行 1.2207515 秒。场景返回 FrameworkScene、非 Play、非 dirty。

已测实现源码指纹一致，复用构建管线/GM 任务的 Windows64 Mono 六次 BuildPlayer、五份最终通过运行样本，以及转场任务 16/16 自检、三比例实帧和真实 Play Mode 控制验证。这不表示重新构建过 0.29.0 Player；包版本身份与模板谱系另行核对。原始失败、恢复及覆盖边界保留在各任务记录。

Android APK/AAB、Windows IL2CPP、其他宿主/真机及消费项目本轮未实测。Windows Application.version 使用三段 AppVersion，EXE PE 文件版本沿 Unity 引擎规则；单块全覆盖要求容器铺满视口、无父裁剪且贴图不透明。未显式强刷或单独导入字体，引擎实际导入次数未知。

第三方依赖和 14 公共技能/38 文件 bundle 保持 v0.28.3 基线，bundle 源提交仍为 `3e20e2e9890d7d1e8728f111aa82a65f3cf814cc`。共享二进制、字体策略及 bundle 按实际候选检查；最终 index/HEAD 结果和远端身份核验分别保存在发布任务回执中。

## 后续消费升级

发布后通过 `Ember/UPM Manager` 升级框架，再通过项目中心预览并吸收模板更新，保留项目定制；不要修改消费项目 manifest/lock 或 PackageCache。必须先取得 0.29.0 框架实现再吸收本次模板代码，框架升级本身不会改写已部署的 GM 业务。此次发布不代替用户升级或验收消费项目。

既有维护工程全局 Build Settings 的失效 TopdownArena 引用已按原状态保留；后续本地构建需修正该引用或使用有效 Profile，不作为新模板交付内容。正式发布身份最终以 origin/main 和 annotated v0.29.0 peeled commit 一致及实际网络核验回执为准。
