# CONSTRAINTS — 事前预防与质量底线契约

> 最后审阅：2026-12-30（项目单源质量契约，不含易变版本号；唯一版本源见 `src\Contracts\Version.cs`）
> **铁律**：写代码前必读本文件。严禁为了使门禁变绿而私自删减规则、放宽阈值、跳过测试或追加未审批豁免。

## 1. 不可触碰底线（Floor — Diff 级硬阻断，永不豁免）

- **禁压制检查**：严禁在 `src\` 新增 `#pragma warning disable`、门禁跳过标记或静默抑制注解。
- **禁未完成占位**：严禁在 `src\` 新增 `NotImplementedException`、空 `catch {}`、`TODO` 或 `FIXME` 占位提交。
- **禁弱化测试**：严禁删除现有自动化测试文件、削减测试断言或新增 `SKIP`/`Ignore` 绕过校验。
- **禁硬编码凭据**：严禁在源码、脚本或配置文件中写入明文密码/Token/私钥（XP 凭据须走 `XP_VM_USER`/`XP_VM_PASS` 环境变量）。
- **禁机械拆大文件**：严禁在 `src\` 新增 `*.Part*.cs` 文件，且新建 `.cs` 源码文件行数必须 `<= 800` 行。
- **禁悄悄降标**：严禁在功能或修 Bug 提交中删减本文件规则、调宽数值阈值，或在未经显式收紧流程下调高 `tools\capability_baseline.json`。

## 2. 事前研发流程契约（Shift-Left 工作流）

1. **分档轻量事前契约卡**：
   - **微调（1～2 处小修或纯文档更新）**：免契约卡，直接验证提交。
   - **新功能 / Bug 修复 / 跨文件改动**：动手改码前，必须在回复中先输出 `<= 10` 行极简契约卡，写明：
     - 目标与影响模块；
     - 明确不触碰的边界；
     - 可机检的自动化验收断言。
2. **修 Bug 先红后绿（Red → Green）**：
   - 改动 `src\` 修复真实缺陷前，必须先在对应离线测试或门禁脚本中补写能稳定复现该缺陷的失败用例（确认红灯），再做最小化修复至全绿。
3. **`Tasks` 裸奔区止血规范**：
   - 后续凡修改 `src\Tasks\Task01..08`，禁止继续向 AutoCAD 事务块内新增复杂业务分支；必须将参数校验、图层筛选、几何/状态决策抽为无 AutoCAD 依赖的纯 C# 决策函数，并配套离线单测（先测后改）。

## 3. 强制量化约束（Enforced with Numbers）

> 每一行均绑定真实可执行命令与触发阶段；无对应命令的指标不得列入本表。

| 维度 | 量化规则 | 执行命令 | 触发阶段 |
| :--- | :--- | :--- | :--- |
| 编译零警告 | C# 2.0 x86 编译警告 `<= 0`（`/warn:4 /warnaserror+`） | `powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1` | verify / release |
| 静态与文档单源 | 语法红线、孤儿文件、双向封版态与页数漂移违规 `<= 0` | `powershell -NoProfile -ExecutionPolicy Bypass -File tools\static_check.ps1 -DiffGuard` | pre-commit / verify / release |
| 防弱化底线守卫 | 弱化契约、删测试、压制检查、未完成占位、新文件 `> 800` 行违规 `<= 0` | `powershell -NoProfile -ExecutionPolicy Bypass -File tools\floor_guard.ps1` | pre-commit / verify / release |
| 六层架构与规模 | 跨层违规 `<= 0`、存量单文件 `<= 1200` 行、逻辑类 `<= 5000` 行 | `powershell -NoProfile -ExecutionPolicy Bypass -File tools\arch_rules.ps1` | pre-commit / verify / release |
| 防走样契约 | `PARITY_CONTRACT.md` 12 条防走样违规 `<= 0` | `powershell -NoProfile -ExecutionPolicy Bypass -File tools\parity_gate.ps1` | pre-commit / verify / release |
| 离线回归套件 | 全部离线测试套件失败 `<= 0` 且跳过 `<= 0`（总数 `>= 26` 组） | `powershell -NoProfile -ExecutionPolicy Bypass -File tools\run_tests.ps1 -Strict` | verify |
| UI 全矩阵防撞巡检 | 全窗体×3字号×双主题新增 `OVERLAP`/`CLIP`/`TRUNCATE` 违规 `<= 0`（存量基线 `<= 0`） | `powershell -NoProfile -ExecutionPolicy Bypass -File tools\test_ui_matrix\compile_check.ps1` | verify |
| 能力棘轮基线 | `tools\capability_baseline.json` 存量总计 `<= 80`（只减不增） | `powershell -NoProfile -ExecutionPolicy Bypass -File tools\arch_rules.ps1` | pre-commit / verify |
| 真实环境端到端 | 正式封版前 WinXP SP3 端到端通过率 `>= 100%`（21/21） | `powershell -NoProfile -ExecutionPolicy Bypass -File tools\xp_full_suite.ps1` | release |

## 4. 棘轮观测指标（Measured Ratchets — 只许向好，不得恶化）

| 指标 | 当前基线（2026-12-30） | 演进方向 | 说明 |
| :--- | :--- | :--- | :--- |
| 能力基线存量总数 | `80`（`start_transaction: 60`, `thread_sleep: 18`, `dll_import: 2`） | must not grow（只减不增） | 其余 4 类已归零，后续随模块改动收紧 `-UpdateBaseline` |
| `src\` 超大文件数（`>= 1100` 行） | `24` | must not grow（不得增加） | 触碰高危大文件时优先拆出纯职责类 |
| 离线零单测覆盖盲区文件数 | `50`（`Tasks: 40`, `Infra\Cad: 7`, `App\Engine: 3`） | must not grow（逐步下降） | 遵循第 2.3 节纯逻辑剥离规范 |
| 离线自动化测试套件数 | `26` 组（含 `test_floor_guard` 与 `test_ui_matrix`） | must not fall（只增不减） | 修 1 个真实 Bug 至少新增 1 条守门断言 |
| UI 全矩阵存量布局告警 | `0`条 | must not grow（只减不增） | 锁定于 `tools\test_ui_matrix\ui_layout_baseline.tsv`，`V3.0.3` 阶段 1a 已清零（原 `FaultAdvisorForm: 12`, `LogViewerForm: 6`, `QuickParamDialog:inset: 2`） |

## 5. 受控豁免表（Exceptions — 必具负责人与过期日）

> 任何临时豁免必须经人工确认，注明规则、路径、原因、负责人与最长 90 天过期日；禁止 AI 自行追加行。

| ID | 规则 | 路径 | 原因 | 负责人 | 过期日 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| *(当前无生效豁免)* | - | - | - | - | - |
