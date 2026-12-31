# START_HERE_FOR_AI — PureCS V3.0.5 代码接手地图

> 当前版本：**V3.0.5（开发联调中 / 未封版）**。
> **开局必读**：[`AGENTS.md`](AGENTS.md) + [`AI_HANDOFF.md`](AI_HANDOFF.md)；按需查阅：代码符号地图 [`docs\CODE_INDEX.md`](docs/CODE_INDEX.md)、命令/发版/暗坑速查 [`docs\REFERENCE_DEV_CHEATSHEET.md`](docs/REFERENCE_DEV_CHEATSHEET.md)、UI 规范 [`DESIGN.md`](DESIGN.md)、防走样 [`PARITY_CONTRACT.md`](PARITY_CONTRACT.md)、边界契约 [`PRODUCT_SPEC_AND_BOUNDARIES.md`](PRODUCT_SPEC_AND_BOUNDARIES.md)。
> 独立项目路径：`C:\Users\HaHa\Desktop\AI\CAD插件`（已与 V2.0 历史仓切割，不再要求同级摆放；如需查阅旧 V2.0 参考仓，**永久只读，严禁修改/新建/删除**）。

## 1. 六层单向依赖架构

依赖方向强制单向：`Contracts(0) -> Infra(1) -> Core(2) -> Tasks(3) -> App(4) -> Ui(5)`，全 `src\` 任意单文件严格 `≤ 1,200` 行，零空 `catch` 块。

| 层级 | 目录 | 职责说明 | 关键入口文件 |
| :---: | :--- | :--- | :--- |
| **L0** | `src\Contracts\` | 版本单源、默认图层/色号/热键、设置契约、纯中文报错格式化 | `Version.cs`、`Defaults.cs`、`SettingsSchema.cs`、`Types.cs`、`ChineseErrorFormatter.cs` |
| **L1** | `src\Infra\Cad\`<br>`src\Infra\Storage\`<br>`src\Infra\Graphics\` | AutoCAD 原生命令/系统变量守卫/Undo 组/预选清理/图层过滤/XData/日志；原子 JSON；GDI 文字轮廓 | `AcadNativeCmd.cs`、`CadSelectionGuard.cs`、`LayerFilter.cs`、`SysVarGuard.cs`、`UndoGuard.cs`、`XDataIc.cs`、`AtomicJson.cs`、`GdiTextPolylines.cs` |
| **L2** | `src\Core\*` | 8 大任务纯算法内核（无 UI、无精雕依赖） | `Bh\BhFilter.cs`、`Inset\InsetPlanner.cs`、`Cut\FacesAndPlanning.cs`、`Align\AlignPlanRunner.cs`、`Layout\PackingStrategy.cs`、`Dimension\DimensionCore.cs`、`Overlap\OverlapCore.cs`、`Impurity\ImpurityClassify.cs` |
| **L3** | `src\Tasks\`<br>`src\Tasks\Common\` | 8 张 CAD 任务卡编排（`Task01`～`Task08` 跨任务物理隔离）；`Tasks\Common\` 为跨任务共享只读/扫描桥接层（`CadScanner*.cs` 已归位至 `src\Tasks\Common\`，消除 `Infra -> Core` 倒挂） | `Task01Bh.cs`、`Task02Inset.cs`、`Task03Cut.cs`、`Task04Align.cs`、`Task05Layout.cs`、`Task06Dimension.cs`、`Task07Dedup.cs`、`Task08CleanImpurity.cs` |
| **L4** | `src\App\`<br>`src\App\Engine\`<br>`src\App\Host\` | 状态机、设置服务、任务注册；AutoCAD `.NETLOAD` 命令入口；单 EXE 宿主（组合根白名单：`Program.cs`、`HostCoordinator.cs`） | `AppStateMachine.cs`、`SettingsService.cs`、`TaskRegistry.cs`、`PluginCommands.cs`、`HostCoordinator.cs`、`Program.cs`、`EmbeddedPluginCache.cs`、`AcadComLauncher.cs`、`CadHotkeyController.cs` |
| **独立域** | `src\Jdpaint\` | 精雕 5.21 同色刀路（刀库、模板、方案、路径向导、Win32/UIA、全局热键）；严禁 CAD Core 反向依赖 | `MethodLibrary.cs`、`ToolLibrary.cs`、`PathTemplate.cs`、`PathTemplateWizardOps.cs`、`SchemeStore.cs`、`ToolpathWizard.cs`、`StartpointClick.cs` |
| **L5** | `src\Ui\`<br>`src\Ui\Jdpaint\` | WinForms UI（主窗、侧栏、4×2 任务卡、13 页设置窗、快捷参数弹窗、排错窗、日志窗、精雕首页/悬浮条/方案编辑） | `MainForm.cs`、`CadHomeGrid.cs`、`SideRail.cs`、`ThemePalette.cs`、`SettingsForm.cs`、`QuickParamDialog.cs`、`FaultAdvisorForm.cs`、`LogViewerForm.cs`、`JdpaintWorkspaceController.cs` |

> 说明：`CadScanner.cs` / `CadScanner.Part2.cs` 已归位至 `src\Tasks\Common\`，并已同步更新 `build.ps1` 与架构门禁规则 `tools\arch_rules.ps1`。

## 2. 关键构建、工具与产物

- **编译脚本**：[`build.ps1`](build.ps1) / `build.bat`（两段式：引擎 DLL → 生成 SHA256 → 内嵌编译单 EXE → 构建末尾自动执行 `parity_gate.ps1` + `arch_rules.ps1` + `static_check.ps1` 三重门禁）。
- **中间产物**：`build\PureCS.Engine.dll`、`build\gen\EmbeddedPluginHash.cs`。
- **交付产物**：`dist\CAD插件.exe`（当前构建命名规范：测试版 `dist\CAD插件_V3.0.5_测试版_YYYYMMDD.exe`，正式版 `dist\CAD插件_V3.0.5_正式版_YYYYMMDD.exe`，与窗口标题自动同步）。
- **根目录与说明资产**：[`LICENSE`](LICENSE)、[`README_TEMPLATE.txt`](README_TEMPLATE.txt)（发版打包说明模板）、[`XP虚拟机实测避坑指南.md`](XP虚拟机实测避坑指南.md)。
- **测试、夹具与运维工具**（完整索引见 [`tools\README_AI.md`](tools/README_AI.md)）：
  - `tests\golden\`（V2.0 黄金 JSON 对拍基线，禁止手改）、`tools\test_*`、`tools\golden_diff.py`
  - `tools\ensure_fixtures.ps1`（真实 DWG 夹具同步与 SHA256 校验，已与历史 V2 目录解耦）
  - `tools\jdpaint_regression_live.ps1`（精雕 5.21 回归脚本，支持 `-Offline`）
  - `tools\xp_full_suite.ps1`、`tools\xp_tests\run_xp_exe_e2e.py`（XP SP3 真 EXE 端到端实测套件）
  - `tools\shot_cad.ps1`、`tools\cleanup_cad_temp.ps1`、`tools\send_esc.ps1`（AutoCAD 截图、临时文件清理、动态发送 ESC）

## 3. 标准验证流程

```powershell
# 提交前快检
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 fast

# 全量离线验证（静态检查 + 架构门禁 + 单测 + 构建 + 12 条防走样）
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 verify

# 正式发版校验（需先具备 XP SP3 实测回执 build\state\xp_pass_receipt.json）
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 release
```

> 夹具同步、精雕回归、XP 实测、发版 `-Promote -Archive`、代码符号索引及高频暗坑速查统一见 [`docs\REFERENCE_DEV_CHEATSHEET.md`](docs/REFERENCE_DEV_CHEATSHEET.md)（核心规范见 [`AGENTS.md`](AGENTS.md)）。

## 4. 改码前必查清单

1. 只改目标模块，严禁触碰历史 V2.0 参考仓（已与本独立项目切割）；
2. 严守 C# 2.0 / `.NET 2.0` 语法（零 `var`、lambda、LINQ、`async`/`await`、`$""`）；
3. 新增/修改错误提示一律经 `ChineseErrorFormatter` 转纯中文，零空 `catch`；
4. 修真实 Bug 同步顶部追加 [`BUGFIX_LOG.md`](BUGFIX_LOG.md)；
5. 核心大文件改动超过 30 行，提交前派发独立只读审查子智能体专审 `git diff`。
