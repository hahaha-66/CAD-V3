# CAD插件 PureCS（V3.0.5）— AI 协作与开发规范（AGENTS.md）

> 当前版本：**V3.0.5（已封版正式版）**。
> **开局必读仅 3 份**：本文件（`AGENTS.md`）+ [`CONSTRAINTS.md`](CONSTRAINTS.md)（事前预防与质量底线契约，**写代码前必读，严禁弱化**）+ [`AI_HANDOFF.md`](AI_HANDOFF.md)；其余文档按需查阅：

| 任务场景 | 按需查阅文档 |
| :--- | :--- |
| 查代码定位 / 类与文件分布 | [`docs\CODE_INDEX.md`](docs/CODE_INDEX.md) + [`START_HERE_FOR_AI.md`](START_HERE_FOR_AI.md) |
| 改 UI / 设置页 / 主题字号 | [`DESIGN.md`](DESIGN.md) |
| 防走样 / 核心算法 / 契约边界 | [`PARITY_CONTRACT.md`](PARITY_CONTRACT.md) + [`PRODUCT_SPEC_AND_BOUNDARIES.md`](PRODUCT_SPEC_AND_BOUNDARIES.md) |
| 跑命令 / 发版流程 / 排查暗坑 | [`docs\REFERENCE_DEV_CHEATSHEET.md`](docs/REFERENCE_DEV_CHEATSHEET.md) |
| Windows XP SP3 虚拟机实测 | [`XP虚拟机实测避坑指南.md`](XP虚拟机实测避坑指南.md) |
| 历史架构 / 版本摘要 / 缺陷台账 | [`README_ARCHITECTURE.md`](README_ARCHITECTURE.md) / [`VERSION_SUMMARY.md`](VERSION_SUMMARY.md) / [`BUGFIX_LOG.md`](BUGFIX_LOG.md) |

## 1. 环境与兼容性硬约束

- **目标环境**：Windows XP SP3、AutoCAD 2007、JDPaint 5.21（`.NET Framework 2.0`）。
- **构建工具链**：`C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe`，固定参数 `/platform:x86 /warn:4 /warnaserror+ /optimize+ /codepage:65001`。
- **语法与依赖红线**：严禁 `var`、lambda `=>`、LINQ、自动属性、可选/命名参数、`async`/`await`、`$""` 及 `.NET 3.5+` API；零第三方 DLL/NuGet/C 扩展（引擎仅 `System`/`System.Drawing`/`acdbmgd`/`acmgd`；宿主仅 `System`/`System.Drawing`/`System.Windows.Forms`/`System.Xml`）。
- **交付形态**：两段式构建——`build\PureCS.Engine.dll` 内嵌为资源编译进单文件 `dist\CAD插件.exe`，运行期按 SHA256 释放至用户目录，不写 `Program Files`/`HKLM`，免管理员。
- **版本单源与同号转正**：唯一版本源 `src\Contracts\Version.cs`。仅改动 `src\` 或 `build.ps1` 且上版已在 `release_history.json` 封版时，改码前必先运行 `tools\bump_version.ps1` 升号；未封版联调期同号复用；仅改 `tools\`/`tests\`/`*.md` 禁升号；验收后执行 `tools\release.ps1 -Promote -Archive` 校验指纹零重编同号转正封版并生成双 zip，不再升号。

## 2. 不可违背的核心硬性规则（13 条）

1. **【规则 1】环境、C# 2.0 与旧仓隔离**：见第 1 节；独立路径 `C:\Users\HaHa\Desktop\AI\CAD插件`，旧 V2.0 参考仓永久只读，严禁修改/新建/回写。
2. **【规则 2】修 Bug 必记台账**：真实缺陷修复后在 [`BUGFIX_LOG.md`](BUGFIX_LOG.md) 顶部追加记录（日期/版本/模块/现象/根因/修改文件/验证），严禁混入功能迭代或重构计划。
3. **【规则 3】100% 完成优先且绝不自动存图**：遇非标图纸/细笔画退化/局部碰撞，优先自动修正、降级兜底与异常隔离保证整批完成；CAD 写操作仅改内存图纸并包在 `UndoGuard` 内，严禁自动保存。
4. **【规则 4】任务卡严格隔离**：全部 8 张 CAD 卡选图必调 `CadSelectionGuard.ClearImpliedSelection` 并经 `LayerFilter` 跳过关闭/冻结/锁定/隔离层；退出/异常必经 `SysVarGuard`/`UndoGuard` 恢复 `OSMODE`/`CMDECHO`/`HIGHLIGHT`/`CLAYER`/`PEDITACCEPT`/`REGENAUTO`/`DIMZIN`，禁停留在新建/锁定/隔离层；`Task01`～`Task08` 互不直调，共享桥接收口至 `src\Tasks\Common\`。
5. **【规则 5】UI 极速、零跳动、零遮挡**：强制 `AutoScaleMode = AutoScaleMode.None`、自绘 `ClearTypeGridFit`、3 档字号（`standard`/`large`/`xlarge`）；禁悬停改尺寸、高频全量重绘与阻塞 UI 线程，详见 [`DESIGN.md`](DESIGN.md) 与 [`PARITY_CONTRACT.md`](PARITY_CONTRACT.md)。
6. **【规则 6】实测分流门禁**：日常联调默认本机 AutoCAD 2007/JDPaint 5.21（仅用临时空白图，结束 `Close(False)`，禁动用户图纸）；正式“存档上传”强制 XP SP3 端到端实测并生成 `build\state\xp_pass_receipt.json`（含人工验图），仅用户书面免除例外。
7. **【规则 7】同号转正与双 zip 上传**：升号与转正封版流程见第 1 节（`bump_version.ps1` / `release.ps1 -Promote -Archive`）；上传须校验双 zip（`CAD插件_<VER>_正式版_<DATE>.zip` 与 `CAD插件_<VER>_AI交接与程序存档_<DATE>.zip`）并在 GitHub + Gitee API 回查双端双包齐全。
8. **【规则 8】发版全面同步**：发版核查同步 `Version.cs`、`README.md`、`START_HERE_FOR_AI.md`、`AI_HANDOFF.md`、`VERSION_SUMMARY.md`、`CHANGELOG.md`、`BUGFIX_LOG.md`、`package_info.json`，并严守 [`PRODUCT_SPEC_AND_BOUNDARIES.md`](PRODUCT_SPEC_AND_BOUNDARIES.md)。
9. **【规则 9】文案同步与防落后门禁**：改交互/图层/算法/设置页/报错时同轮更新 CAD 提示、GUI、`ChineseErrorFormatter` 与核心文档；过 `tools\static_check.ps1` 与 `tools\parity_gate.ps1`；未封版必标“开发联调中 / 未封版”。
10. **【规则 10】单点改动与零静默 `catch`**：单轮只做单一明确闭环，禁顺手大改无关代码；`src\` 严禁空 `catch`，异常须日志/中文提示/显式降级。
11. **【规则 11】单闭环验通即本地提交**：验通后主动 `git commit`（仅暂存相关文件；未经要求严禁 `git push`）。
12. **【规则 12】核心大文件改动超 30 行必审 diff**：核心算法/任务入口/主窗/精雕控制器单次改动 >30 行，提交前必派独立干净上下文只读审查子智能体专审 `git diff`。
13. **【规则 13】统一门禁、Hook 与六层架构**：
    - **门禁与红线**：启用 `tools\install_hooks.ps1`（`.githooks\pre-commit`），统一走 `tools\gate.ps1 fast|verify|release`，严守 [`PARITY_CONTRACT.md`](PARITY_CONTRACT.md) 12 条红线。
    - **分层架构与四大统一底座**：单向依赖 `Contracts(0) -> Infra(1) -> Core(2) -> Tasks(3) -> App(4) -> Ui(5)`，组合根白名单仅 `Program.cs`/`HostCoordinator.cs`，共享层 `src\Tasks\Common\`，`src\Jdpaint\` 独立域禁 CAD Core 反依，单文件 `≤ 1,200` 行；新增/重构优先复用四大统一底座入口：`src\Core\Common\`（通用几何/MText 归一化）、`src\Jdpaint\JdpaintWaitOps.cs`（精雕统一等待轮询）、`src\Tasks\Common\`（`CadTaskRunner`、`CadLayerOps`、`CadPickOps` 等事务/图层/点选底座）、`src\Ui\Controls\`（`ThemedMessageDialog`、`InlineBanner` 弹窗/提示条）。
    - **棘轮基线与回归契约**：能力白名单与棘轮基线 `tools\capability_baseline.json` 严格“只减不增”，消除存量后经 `-UpdateBaseline` 收紧；遵守“一 Bug 一自动化守门用例”契约，修真实缺陷必补回归单测或门禁断言防复发。

## 3. 常用命令、发版流程与高频暗坑

完整 PowerShell 命令速查、仓库切割与 5 步“存档上传”流程、以及 8 条 C# 2.0 / WinXP / AutoCAD 2007 高频暗坑见 [`docs\REFERENCE_DEV_CHEATSHEET.md`](docs/REFERENCE_DEV_CHEATSHEET.md)。
