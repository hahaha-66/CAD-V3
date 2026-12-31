# CAD插件 PureCS — 变更日志（CHANGELOG.md）

## [V3.0.5] - 2027-01-01（开发联调中 / 未封版）

### 变更内容
- **水平对齐与自动排版分批安全加固**：新增 [`AlignBatchSafety.cs`](src/Core/Align/AlignBatchSafety.cs) 与 [`LayoutBatchSafety.cs`](src/Core/Layout/LayoutBatchSafety.cs)；修复水平对齐在目标层已有既有图形时复核误报 `contour/label set mismatch` 并回滚的问题，新增分批向下避让与 `BH*` 编号续接；修复自动排版分批叠盖与 `板1` 重号，新增交互选区文字空间邻域过滤与超板材隔离异常回滚。
- **全 8 卡跨层防冲突与局部化保护**：新增 [`TaskBatchIsolation.cs`](src/Core/Common/TaskBatchIsolation.cs)，按上下游工艺矩阵在 `PluginCommands.Settings.cs` 注入安全排除层；`Task02Inset` 第 1 步参考点选排除 `内缩图形`；`DimAssocProtector` 在 `Task01Bh`/`Task03Cut` 局部框选时仅解绑选区附近关联标注；`Task06Dimension` 增加防重复叠标与 cutline 选区空间过滤；`Task08CleanImpurity` 二次清理保留 `杂质隔离层` 既有隐藏/冻结状态。
- **宿主进程退出死锁与 XP COM 残留修复（`7c23d06`）**：消除 `StartPointClickMonitor.Stop()` 持锁 `Join` 死锁并补每线程独立停止令牌与加锁写 `_threadId`；`HotkeyManager`/`StartPointClickMonitor` 改用 `PeekMessageW` + `MsgWaitForMultipleObjects(80ms)` 响应停止信号并新增 `MarkShuttingDown()` 消除启动/关闭竞态；消除 `CadHotkeyController.Dispose()` 交叉锁 AB-BA 互锁；`AcadComLauncher` 退出即刻排空取消积压队列并幂等记录挂起 STA 态以防 `.NET 2.0`/XP COM RCW Finalizer 挂起；`HostCoordinator.Dispose()` 改为并行停机信号 + 共享短预算（正常 800ms / 关机 400ms）；`MainForm` 对 `_themeSaveLock` 改用限时 `Monitor.TryEnter`；`Program.cs` 退出期静默抑制 UI 异常弹窗、释放 `Mutex` 并刷盘日志后若仍有外部 COM/钩子线程挂死则兜底 `Environment.Exit(0)`。
- **离线测试扩充**：新增 `tools\test_batch_safety\` 离线单测套件（180 断言，覆盖分批安全与跨卡隔离决策）及 `tools\test_host_exit\` 离线单测套件（5 用例，修复前 0/5 复现死锁/挂起，修复后 5/5 全绿 `0~613ms`）。

### 当前状态
- 开发联调中 / 未封版（已完成全量离线门禁 **28/28 PASS**、本机 3 轮快速关窗删文件验证及 Windows XP SP3 端到端实测 **21/21 + 4 截图人工验图通过**，待执行 `release.ps1 -Promote -Archive` 同号零重编转正封版）。

## [V3.0.4] - 2026-12-30（已封版正式版）

### 变更内容
- **排版方向硬约束与纯直边异形刚体旋转**（`4c21d7b`、`ee31f3b`）：三大排版模式（`box_select_order`、`tail_reorder`、`compact`）统一强制左凸朝向（`A1+B1`），圆弧/弯件（显式 `AcDbArc`/`AcDbSpline`/`AcDbEllipse`、非零 `Bulge`、连续 `>= 3` 个同向 `0.5°~35°` 离散小转角及微弯精确矩形）100% 锁左凸、零镜像；超板高 `B1` 四顺位阶梯兜底（竖直左凸 → `1°~45°` 倾斜左凸 → 顺时针 `90°` 横放 → `46°~89°` 极限兜底）；纯直边非矩形异形件开放刚体旋转提升嵌套空间，精确矩形保留 `0°/90°` 填缝。
- **排版紧凑度五大算法升级 + 68 件复杂异形三策略压测套件**（`d876953`）：新增 [`CompactLayoutHeuristics.cs`](src/Core/Layout/CompactLayoutHeuristics.cs) 与 [`TailRepackOps.cs`](src/Core/Layout/TailRepackOps.cs)（`PackingStrategy.cs` 瘦身至 798 行），落地 Y 轴 Top-K 多尺度坐标精搜、前沿死角废料贴合度决胜评分、纯直边斜切件 OBB 主轴旋转、策略层尾板面积门槛合并/末 2 更窄重排/末 3 并 2/450ms 溢出置顶重试，以及 `compact` ≤150 件 `1.0mm` 动态精细步长；新增 `tools\layout_stress_bench\` 压测套件，68 件压测 `tail_reorder` 省 1 板 / 5.4%、`compact` 省 1 板 / 16.2%（`minGap ≥ 15.00mm`，圆弧左凸 26/26）。
- **精雕多源路径自动发现 + 自动跟随当前运行精雕实时切换**（`bbbcb93`）：新增 `src\Jdpaint\JdpaintPathDiscovery.cs` / `.Probes.cs` / `.Parsers.cs`（运行中进程反查 + 注册表含 `.jdp`/Uninstall/MUICache + 纯 C# 2.0 `MS-SHLLINK` `.lnk` 解析 + 非系统盘优先受控浅层扫描），自动兼容非 C 盘与任意自建目录；后台轮询自动跟随当前运行精雕实时切换 `Method.mth` 与 `ToolLib.tst`（含 `VirtualStore` 新旧择优、当前实例手动选择防覆盖保护、后台异步“重新探测”恢复自动跟随）。
- **工程与发布优化**（`5cb325b`）：`tools\upload_release.ps1` 支持 `~/.github_token` 兜底；离线单测扩充覆盖上述全部新能力（**26/26 全绿**，`test_jdpaint_data` **21/21**、`test_layout_part2` **29/29**）。

### 当前状态
- 已完成全量离线门禁（26/26）、UI 全矩阵巡检（0 告警）与 WinXP SP3 端到端实测（21/21 + 4 截图人工验图），已于 `2026-12-30` 同号零重编转正封版。

## [V3.0.3] - 2026-12-30（已封版正式版）

### 已完成（全 4 阶段 UI 交互与视觉优化已落地）
- **阶段 1a（UI 全矩阵防撞清零）**：修复 `FaultAdvisorForm` Dock 顺序重叠、`LogViewerForm` 与 `QuickParamDialog` 大字号标签截断，`test_ui_matrix` 168 视图存量告警从 `20 -> 0` 清零。
- **阶段 1b（设计系统与基础控件升级）**：`ThemePalette` 扩展至 92 语义色键（新增 `FocusRing*`/`KeyCap*`/`Toggle*`）；`UiDrawHelper` 新增双层焦点环、KeyCap 键帽与左侧选中指示条绘制；升级 `RoundedButton`、`ModernInputs`、`SurfaceCard`；新增 `ModernToggleSwitch` 胶囊开关（`src\Ui\Controls\ModernToggleSwitch.cs`）。
- **阶段 2a/2b（全键盘导航与精雕状态 diff 渲染）**：`MainForm` + `CadHomeGrid` 补齐 `ProcessCmdKey` 全键盘导航、数字键帽 `1~8`、手风琴左侧引导条与自动焦点流转；`JdpaintHomePanel` 与 `JdpaintFloatingBarForm` 实现 `BarVisualState` 状态快照严格 diff 零闪烁渲染、折叠态状态圆点与键帽提示。
- **阶段 3a（设置窗胶囊开关与导航键盘流）**：`ModernCheckBox.ToggleStyle` 胶囊开关（保留 `CheckBox` 兼容）接入设置窗主开关；`SettingsForm` 左导航新增 3px 高亮竖条、搜索无结果空态及 `Ctrl+F`/`Alt+Up`/`Alt+Down` 键盘导航；`SideRail` 补齐聚焦环与键盘切页。
- **阶段 3b（精雕方案编辑器卡片化与键盘流）**：`JdpaintSchemeEditorForm` 全部 5 Tab 统一 `SurfaceCard` 分组卡片体系与顶部圆角状态胶囊，新增 `Ctrl+S`/`Esc`/`Ctrl+Tab` 键盘流。
- **阶段 4（日志/异常/快捷参数/弹窗/提示条精修）**：`LogViewerForm` 胶囊级别筛选与标题行微提粗；`FaultAdvisorForm` 异常项卡片语义色条、圆角代码徽标、纯 GDI+ 矢量圆徽，并修复按钮获焦按 `Enter` 误关窗；`QuickParamDialog` 标题分割线、预设实时联动与 3 字段排版卡片；`ThemedMessageDialog` 顶部 2px 语义强调线与默认按钮显式聚焦；`InlineBanner` 左侧 3px 语义强调竖条与关闭按钮悬停细框。
- **V2 视觉语言统一与立体提质**：主窗升级为四层立体色阶（浅色 Cool Slate Studio / 暗色 Deep Graphite Studio），顶栏补齐品牌蓝标与 CAD 连接状态胶囊，双主 Tab 配图标与底部 2px 蓝条，底栏精简图标三键；CAD 首页升级为 8 张独立圆角任务卡（`CadTaskCardControl` + 全圆角胶囊下拉 + 无缝 0 重叠内联展开）；精雕首页（`JdpaintTaskCardControl` 独立分卡 + 模板区一体衔接）与精雕悬浮条（标题栏/正文分层 + 全圆角状态/热键胶囊）同步对齐同一套 V2 视觉语言。

### 验证与发布
- 已通过全量离线门禁（**26/26**）、UI 全矩阵 **168 视图巡检（0 失败）**及 Windows XP SP3 端到端实测（**21/21 + 4 截图人工验图**），准备执行 `tools\release.ps1 -Promote -Archive` 同号零重编转正封版。

## [V3.0.2] - 2026-12-29（已封版正式版）

### 已完成（Phase 0 护栏与 Phase 1 四大统一底座）
- **Phase 0 门禁加固与离线测试脱钩**：新增 `tools\capability_baseline.json` 棘轮基线并接入 `tools\arch_rules.ps1`、`tools\parity_gate.ps1` 与 `tools\static_check.ps1`；在 `tools\_common.ps1` 单源化 `Get-ProjectDocSyncConfig` 并联动 `bump_version.ps1` / `release.ps1` / `static_check.ps1`；`build.ps1` 复用 `tools\_common.ps1` 公共哈希与原子写入函数；补齐 14 套离线单元测试套件并完成脱钩，离线测试达 **24/24（0 SKIP）**。
- **Phase 1 四大统一底座落地与首批痛点迁移**：
  - 新增 9 个源码文件：`src\Core\Common\{GeometryMath,MTextNormalizer}.cs`、`src\Jdpaint\JdpaintWaitOps.cs`、`src\Tasks\Common\{CadTaskRunner,CadLayerOps,CadPickOps}.cs`、`src\Ui\Controls\{ThemedMessageDialog,InlineBanner}.cs`、`src\Ui\Jdpaint\JdpaintSchemeEditorForm.Layout.cs`；
  - 能力白名单棘轮基线（`tools\capability_baseline.json`）存量计数从 **154** 压低至 **103**，全库 `message_box` 与 `dup_ensure_layer` 全部归零（0）；
  - 拆分 `JdpaintSchemeEditorForm.cs` 布局代码，行数从 **1,200** 降至 **828** 行（移出 ≥1,100 行高危区）；
  - 基线收口与旧 V2 脱钩（`24d5dbb`）：`capability_baseline.json` 从 **103** 进一步压低至 **80**（`154 → 103 → 80`），全库 `regex_compiled` 21 处清零（4/7 类归零）；`Win32WindowHelper.cs` 收口 UI 剩余 2 处 `DllImport`（`SetCueBanner` / `MoveTopMostNoActivate`，`dll_import` 4→2 仅剩 `SettingsSchema.cs` 原子落盘）；`tools\jdpaint_regression_live.ps1` 移除旧 V2 Python 路径，切至离线 `jd_data_unit`。

### 下一步待办
- **本机 AutoCAD 2007 / JDPaint 5.21 交互实测验证**：重点验证 Task05 超板材命令行确认、Task07 受保护层跳过提示、Task03/06 点选参考线、UI 主题确认弹窗与日志内联条；
- **封版前终验**：按规范执行 Windows XP SP3 全自动端到端实测并生成回执后，再同号转正封版。

## [V3.0.1] — 2026-12-29（已封版正式版）

### 新增与优化
- **T3 纯中性 Zinc 双主题与全界面重构**：
  - 切换 `ThemePalette.cs` 为 T3 Code 纯中性 Zinc 双主题色板（浅色 Light Studio Zinc / 暗色 Dark Obsidian Zinc），移除 `TaskActionCard.cs` 并优化换肤速度与冷启动（`e90e627`）；
  - 重构主工作台为分组细线列表，原地手风琴编辑区去掉常用值预设按钮并拆分 `MainForm.DockAndFocus.cs`；迷你模板悬浮窗去除 `Region` 硬裁切锯齿（`fceb536`）；
  - 按 T3 风格重构 13 页参数设置窗（移除旧 `3.2 真实刀具库` 并拆分通用设置为 `1.1`/`1.2`/`1.3` 后共 13 页），抽取 `SettingsForm.Helpers.cs`、补齐交互校验并清理技术黑话（`6956aaa`）；
  - 统一运行日志窗（`LogViewerForm.cs`）与异常排查窗（`FaultAdvisorForm.cs`）为 T3 极简风并统一称谓（`b8f569b`）；
  - 同步 `DESIGN.md` 为 V3.0.1 T3 Code 纯中性 Zinc 视觉与 13 页设置规范（`1f16098`）。
- **精雕首页精简与 T3 任务卡列表对齐**：
  - 去除精雕首页模板参数显示及「核对精雕」「方案编辑」入口按钮（`c0f4235`）；
  - 精雕首页对齐 T3 分组细线任务卡列表风格，移除冗余按钮并同步精雕回归与离线 UI 测试（`1f5d1e3`）；
  - 移除设置页 `3.2 真实刀具库`（随后拆分通用设置为 `1.1`/`1.2`/`1.3` 后共 13 页统一参数设置窗）（`928ab1f`）。
- **通用设置子页拆分与侧栏层级统一**：将通用设置拆分为 `1.1` / `1.2` / `1.3` 三个子页，统一左侧导航层级并同步 `DESIGN.md`、`UiSmokeAuditor.cs` 与离屏测试（`64be1eb`）。
- **`#26` 激光斜切应用图标接入**：新增多尺寸 `resources/app.ico`、`resources/app_icon.svg`、`tools/build_app_icon.py` 与 `src/Ui/AppIconHelper.cs`，接入单文件 EXE 与全部 WinForms 窗体（`e82fa0a`）。
- **独立项目迁移与解耦 V2**：将 V3 独立迁至 `C:\Users\HaHa\Desktop\AI\CAD插件` 并与历史 V2 仓库切割，更新 `.gitignore`、文档与构建/归档/发版/上传脚本（`4d3684e`）。

### 性能提升
- **精雕原生模板执行与起刀点触发提速**：优化 `OpenTemplateDialog`、`TemplateDialog`（外部 `RemoteMemory` 复用与纯托管缓冲）、`WaitComputation` settle/扫描频率、`MethodLibrary` 文件戳缓存与起刀点 `(mainHwnd, btnStart, btnInsert)` 句柄缓存及 `ThreadPool` 派发（`3c6366e`）。
- **换肤提速与精雕主题切换优化**：优化 `ThemedForm`、`Win32WindowHelper` 及各主要窗体的换肤冻结/重绘链路（`90f72b6`、`e90e627`）。

### 缺陷修复
- 修复精雕悬浮窗 1.2s 重复重建下拉框、折叠态滚轮/ToolTip 失灵及直点按钮文案硬编码问题（`928ab1f`）；
- 移除精雕首页顶部状态条并修复原地展开卡片缩窄问题（`90f72b6`）；
- 详见纯缺陷台账 [`BUGFIX_LOG.md`](BUGFIX_LOG.md)。

### 实测与验证
- Windows XP SP3 全自动端到端实测 21/21 通过，4 张核心界面截图已完成人工验图（回执 `build\state\xp_pass_receipt.json`，源码指纹 `93fd1c3f61d7e2094a94bc6ab3b2e76a79254df4e7dc168932d18fc9d5a4fc25`）。

## [V3.0.0] — 2026-12-29（已封版正式版）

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
