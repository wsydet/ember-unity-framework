# 技能包换行修复需求

2026-11-20，完整模式接续，复用原实施/独立验收聊天。用户请求：“把技能包检查的换行问题也修一下，避免以后每次发布都需要单独核对和解释这个限制。”

范围为构建工具、相关CLI回归、精确attributes和当前维护说明；保留真实源码/产物完整性，不改已发布v0.27.0、生产bundle或公共技能源。本轮未要求提交或发布，修复保留在工作区。

## 稳定AC


- NL01：当前工程直接运行pwsh版build-ai-skill-bundle.ps1 -Check退出0，无需手动整理换行或额外溯源解释；Check只读，不改源、bundle、manifest、sourceCommit、index或Git配置。
- NL02：隔离的小型已提交技能源仓库测试core.autocrlf=false/true、源LF/CRLF检出，以及跨环境生成→检出→检查；生成产物与manifest字节一致且跨环境一致，不仅Check忽略错误。
- NL03：真实技能源改动（未提交以及已提交但bundle陈旧）仍失败，bundle实际改动/额外/缺失文件仍失败；二进制含CR/LF或无效UTF8字节保持原样，二进制改动仍失败。
- NL04：sourceCommit为真实已提交源，原dirty-source、路径和链接保护不弱化；PS7与Windows PS5.1如果支持则实际验证，至少明确兼容边界和UTF8读写；不引入不必要外部依赖。
- NL05：相关测试通过，当前有效维护文档说明新命令行为，旧发布证据保留历史事实；三项用户修改和EditorSettings原字节、旧commit/tag及index保护。

