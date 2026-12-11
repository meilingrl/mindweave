# 审查材料入口

| 批次 | 用途 |
| --- | --- |
| [独立设计复审](review-20261023-023314-sgt/README.md) | 五轮报告、v1–v6 冻结副本、证据与 D1–D8 决策来源；继续分层导航 |
| [详细设计就绪审查](claude-design-readiness-20261024-172436/README.md) | v1–v4、用户答复、详细设计交接；继续分层导航 |
| [claude-auto 架构整改与课程合规审查](claude-auto-architecture-20261101/README.md) | 激进轨（`6843143`）的 Claude／Codex 联合审查：整改提案、课程架构符合性矩阵、往复讨论；仅本轨道 |
| [结构审查：过长文件与职责混杂](claude-auto-structure-20261106/README.md) | 2026-11-06 三路只读分析：生成协调器的拆分步骤、其他大文件的排序与拆分方案、测试代码的重复辅助方法 |
| [工程健康检查 2026-11-12](claude-auto-health-20261112/README.md) | 18 个维度的分级与 225 条发现（英文）；[low-triage.md](claude-auto-health-20261112/low-triage.md) 是低／信息级待办的分诊表 |
| [运行评测基线 2026-11-19](run-eval-20261119/README.md) | 评测 L12 对 deepseek-flash 的第一份基线（改进 L1–L11 之前）：报告、数字与未通过检查的原因 |
| [回复质量第一步对照 2026-11-27](reply-quality-20261127/README.md) | 上一版与本版提示词在 deepseek-flash 上的并排对照（含评判提示）：报告、数字、费用与发现（英文） |
| [提示缓存第二步评测 2026-11-27](cache-stable-start-20261127/README.md) | 请求的固定开头（缓存第二步）前后在 deepseek-flash 上各一次评测：检查、读自缓存的输入、费用与发现（英文） |
| [回复质量第三步长页评测 2026-11-28](page-passages-20261128/README.md) | 长网页按问题取最相关段落后，long-page 场景在 deepseek-flash 上的三次付费运行：报告、费用与发现（英文） |
| [0.7.0 前的健康检查](health-0.7/README.md) | 按 [设计](../history/design/health-check-0.7.md) 进行：六项承诺各自贯穿所有层的审查、四个视角的代码审查、事实表与每条发现的复现或反驳（英文） |
| [大数据性能测量 2026-12-07](perf-20261207/README.md) | 大工作区、长对话、长回答与按意思搜索的测量，侧栏与消息行两处修正的前后数字，查询计划审计（英文） |
| [智能体调优与真实服务检查 2026-12-07](agent-tuning-20261207/README.md) | 0.8.x：各服务在 Chat Completions 上的图片与工具、真实 MCP 服务器、deepseek-flash 的运行评测与运行说明 6：报告、数字、费用与发现（英文） |
| [测试超时与挂起的排查 2026-12-08](timing-20261208/README.md) | Windows CI 运行路径超时与 macOS 上性能冒烟测试挂起：按假设逐一阅读、每个谜题一份复核、第二次挂起的证据（英文） |
| [需求与代码、测试的对照 2026-12-08](requirements-trace-20261208/README.md) | 需求第 4 至 11 章逐条对照实现、会失败的测试、架构与设计；每个缺口经第二人复核（英文） |
| [1.0.0 前的健康检查](health-1.0/README.md) | 按 [0.7 的设计](../history/design/health-check-0.7.md) 再做一次，增加五项承诺：十一项承诺与四个代码视角的审查、每条发现的第二人复核、可测发现的失败测试或变异（英文） |
| [测试套件整理 2026-12-08](tests-20261208/README.md) | 全量计时、可删与可合并测试的清单（每条经第二人复核）、慢测试、结构与补充清单；桌面测试夹具在释放时关闭窗口的前后数字（英文） |
| [未验证项清查 2026-12-08](unverified-20261208/README.md) | `STATUS.md`（`0bb7a90`）“Not verified yet”一节拆成的 156 个单项，各归一组；Mac 上自动测试一组的结果（新增测试 13、已有覆盖 10、受阻 5），真实 macOS 窗口的手测清单、真实服务的命令清单、给 Windows 测试者的信箱任务（未发送）和只有你能做的项；合并时可移出的条目（英文） |
| [0.9.13 的 Windows 测试 2026-12-11](windows-20261211/README.md) | Windows 测试者对 `68e9f5b` 的报告（原样复制）与四条发现的核对：分享后再导入同一工作区的手动备份（按设计如此，选项待你决定）、正式版的版本行、获取列表后选模型、收到的会话的输入框文字（英文） |

现行行为以 [需求](../requirements.md) 和 [架构](../architecture.md) 为准。

## 2026-10-25 迁移说明

原根目录 `reviews/` 整体迁至 `docs/reviews/`，两个批次内部文件保持原字节，不改冻结稿、历史事实或哈希清单。批次内部互链沿用原结构；跨出批次的历史相对路径或绝对路径按当时项目布局解释，不能用旧路径直接验证当前布局。

旧路径与现行位置：

- 根目录 `initial-requirements.md` → `docs/requirements.md`
- 根目录 `architecture-discussion.md` → `docs/architecture.md`
- 根目录 `design-history.md` → `docs/history/design-history.md`
- 根目录 `reviews/…` → `docs/reviews/…`
- 根目录 `prototypes/…` 与 `README.md` 位置不变。

冻结清单记录的是当时的文件路径及内容身份；现行文档已发生后续采纳与链接调整，不能把旧基线哈希误作现行文档的要求。需要原始布局时可查 Git 标签 `baseline-v0.11`；更早冻结版本仍在相应批次中。
