# CAD插件 PureCS — 变更日志（CHANGELOG.md）

## [V3.0.0] — 2026-12-29（开发联调中 / 未封版）

### 新增与里程碑
- **纯 C# 2.0 / .NET 2.0 x86 单文件架构**：采用 `build\PureCS.Engine.dll` 内嵌于 `dist\CAD插件.exe` 的两段式编译方案（`csc.exe /platform:x86 /warn:4 /warnaserror+`），运行时按 SHA256 校验按需释放至当前用户目录，适配 Windows XP SP3 + AutoCAD 2007 + JDPaint 5.21。
- **6 层单向架构与 100% 源码约束达标**：181 个 `.cs` 源文件（Wave 3 新增 `CadEntityUtils.cs` 与 `DimAssocProtector.cs`），全 `src\` 单文件严格 `≤ 1,200` 行，零静默空 `catch`。
- **V2.0 黄金对拍 14/14 0 差异**：核心几何与任务算法基线固化至 `tests\golden\`，通过 `tools\golden_diff.py` 校验 0 差异。
- **全功能 1:1 复刻**：
  - CAD 侧 8 张核心任务卡（闭合多段线、图形内缩、手动选图切割、水平对齐、排版对齐、一键标注尺寸、删除重叠线/图形、一键净图隔离）；
  - 精雕 5.21 侧 2 张任务卡（设起点并生成刀路、模板悬浮窗）、真实刀具库与模板库联动、核对精雕向导；
  - 统一 12 页非模态设置窗（实时自动保存、3 档字号、浅/深双主题）、快捷参数弹窗、任务故障排错窗、独立运行日志窗。
- **11 项 1:1 找茬清零与交互加固**：
  - 接入任务 8 全局热键（默认 `Alt+Q`）与任务 1～8 全量耗时统计；
  - 修复任务 2 局部细笔画失败误报与英文报错暴露，统一接入 `ChineseErrorFormatter` 纯中文兜底；
  - 修复精雕 `ToolpathWizardBridge` 双处注册、异步同步操作与取消清理残留向导；
  - 修复任务 3 选图前误关虚线高亮与提前开启撤销组；
  - 强化高分屏字体清晰度（全窗体 `AutoScaleMode.None` + 网格/侧栏 `ClearTypeGridFit` + `xlarge` 超大护眼档）。
- **V2.0 同级工程护栏与文档底座迁入**：
  - 新增/同步 `AGENTS.md`、`.gitignore`、`README.md`、`START_HERE_FOR_AI.md`、`AI_HANDOFF.md`、`VERSION_SUMMARY.md`、`CHANGELOG.md`、`BUGFIX_LOG.md`、`PRODUCT_SPEC_AND_BOUNDARIES.md`、`DESIGN.md`、`package_info.json`、`release_history.json`；
  - 更新 `README_ARCHITECTURE.md`；
  - 固化 `PARITY_CONTRACT.md` 12 条防走样契约，对接 `tools\gate.ps1 fast|verify|release`。

- **Wave 3 深度精简、去反射与构建门禁升级**：
  - 全库跨层去重（抽取 `src\Tasks\Common\CadEntityUtils.cs` 与 `src\Tasks\Common\DimAssocProtector.cs`），消除 `src\Core\Layout\` 反射访问并统一改为强类型 `LayoutPart2` / `OptionsAndPieces`（同步修复 `Labels.Part2.cs` 遗漏调用及 `tools\test_layout_labels` 测试衔接）；
  - 优化 CAD 事务批处理消除 3N 事务风暴，升级 `build.ps1` 支持 `-Incremental` 哈希命中与内嵌引擎 SHA256 自检；
  - 强化 `tools\arch_rules.ps1`（Rule 7 Core 禁反射、Rule 8 逻辑类行数上限）、`tools\static_check.ps1`（Check 7 仓库卫生）与 `tools\gate.ps1` / `tools\release.ps1` 门禁。
- **发版前验收加固与命名同步**：
  - 精雕悬浮窗支持左键直点开关，并修复等待节点编修按钮初始化置灰时的首次设起点假可用竞态（`f9ba921`）；
  - 新增 `--ui-smoke` 126 视图纯 C# 几何/像素硬检测并修复 8 项真实 UI 布局缺陷（`561707a`）；
  - 构建产物与窗口标题自动同步版本、渠道与日期命名规范（`CAD插件_V3.0.0_测试版_YYYYMMDD.exe` / `CAD插件_V3.0.0_正式版_YYYYMMDD.exe`）；
  - Windows XP SP3 全自动端到端实测 21/21 通过，4 张核心界面截图已完成人工验图。

### 缺陷修复
- 详见纯缺陷台账 [`BUGFIX_LOG.md`](BUGFIX_LOG.md)。
