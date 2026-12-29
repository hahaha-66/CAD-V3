# CAD插件 PureCS（V3.0.1）— AI 协作与开发规范（AGENTS.md）

> 当前版本：**V3.0.1（开发联调中 / 未封版）**。
> 接手本项目请先阅读本文件、[`PRODUCT_SPEC_AND_BOUNDARIES.md`](PRODUCT_SPEC_AND_BOUNDARIES.md)、[`PARITY_CONTRACT.md`](PARITY_CONTRACT.md) 与 [`DESIGN.md`](DESIGN.md)；代码导航见 [`START_HERE_FOR_AI.md`](START_HERE_FOR_AI.md)，架构说明见 [`README_ARCHITECTURE.md`](README_ARCHITECTURE.md)，版本速览见 [`VERSION_SUMMARY.md`](VERSION_SUMMARY.md)。

## 1. 环境与兼容性硬约束

- **生产目标环境**：Windows XP SP3、AutoCAD 2007、JDPaint 5.21（`.NET Framework 2.0`）。
- **构建工具链**：必须使用 `C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe`，参数固定包含 `/platform:x86 /warn:4 /warnaserror+ /optimize+ /codepage:65001`。
- **语法与依赖红线**：
  - 严禁 C# 3.0+ 语法与库特性：`var`、lambda `=>`、LINQ、自动属性、可选参数、命名参数、`async`/`await`、字符串插值 `$""`、`.NET 3.5+` API；
  - 零新增第三方 DLL、NuGet 包或 C 扩展依赖（引擎侧仅引用 `System.dll`、`System.Drawing.dll`、`acdbmgd.dll`、`acmgd.dll`；宿主侧仅引用 `System.dll`、`System.Drawing.dll`、`System.Windows.Forms.dll`、`System.Xml.dll`）。
- **交付形态**：两段式构建——先编译 `build\PureCS.Engine.dll`，再将其作为程序集资源内嵌编译为单文件便携版 `dist\CAD插件.exe`；运行时按 SHA256 校验释放引擎 DLL 到当前用户目录，不写 `Program Files`、不写 `HKLM`、不申请管理员权限。
- **版本号单源与同号转正原则**：
  - 唯一版本源为 `src\Contracts\Version.cs`（`VERSION` / `PRODUCT_VERSION` / `EXECUTABLE_VERSION`），构建脚本自动同步。
  - **测试版与正式版同号，验收通过后转正封版**：仅当改动影响产品程序本身（修改 `src\` 或 `build.ps1`）且上一正式版已在 `release_history.json` 封版时，开启新一轮改码前必须先运行 `tools\bump_version.ps1` 递增版本号，严禁沿用已封版旧号改码或覆盖已发布 Release；
  - 未封版联调修复期同号复用，不重复升号；仅改动工具、测试、规范或文档（`tools\`、`tests\`、`*.md`）严禁无故升号；
  - 验收通过后执行 `tools\release.ps1 -Promote -Archive` 校验指纹一致后零重编同号转正、在 `release_history.json` 封版并生成双 zip 归档，不再升号。

## 2. 不可违背的核心硬性规则（完整继承 V2.0 并适配 PureCS）

1. **【硬性规则 1】环境、C# 2.0 语法与历史基准仓隔离红线**：严格遵守第 1 节工具链与零 C# 3.0+ 约束；本项目已独立迁至 `C:\Users\HaHa\Desktop\AI\CAD插件` 并与历史 V2.0 仓切割（不再要求同级摆放），如需查阅旧 V2.0 参考仓须保持永久只读，严禁任何修改、新建或回写。
2. **【硬性规则 2】修复 Bug 必须登记台账**：每次修复真实缺陷，必须在根目录 [`BUGFIX_LOG.md`](BUGFIX_LOG.md) 顶部追加记录（日期、版本、所属任务/模块、问题现象、根本原因、修改文件、验证方法）。`BUGFIX_LOG.md` 严守纯缺陷台账边界，不混入纯功能迭代或重构计划。
3. **【硬性规则 3】任务 100% 完成优先且绝不自动保存图纸**：面对非标图纸偏差、细笔画退化或局部碰撞，优先通过自动修正、降级兜底与异常件隔离保证整批任务 100% 完成交付，绝不因局部偏差整批停机；所有 CAD 写操作只改内存图纸并包在 `UndoGuard` 撤销组内，严禁自动保存图纸。
4. **【硬性规则 4】任务卡严格隔离**：
   - **图纸产出隔离**：任意任务产出不得污染后续任务；全部 8 张 CAD 卡选图必须调用 `CadSelectionGuard.ClearImpliedSelection` 清理隐含预选，并通过 `LayerFilter` 排除锁定层与隔离层，扫描/删改类任务跳过关闭、冻结、锁定与隔离层；
   - **运行时状态隔离**：任务结束或异常退出后，必须通过 `SysVarGuard` / `UndoGuard` 完整恢复 `OSMODE`、`CMDECHO`、`HIGHLIGHT`、`CLAYER`、`PEDITACCEPT`、`REGENAUTO`、`DIMZIN` 等系统变量，严禁停留在新建/锁定/隔离层；
   - **跨任务物理隔离**：`Task01`～`Task08` 互不直调，共享只读扫描/图纸桥接统一收口到 `src\Tasks\Common\`。
5. **【硬性规则 5】UI 极速、零跳动、零遮挡**：所有 WinForms 窗体与自定义控件强制 `AutoScaleMode = AutoScaleMode.None`；自绘文字使用 `ClearTypeGridFit`；支持 3 档字号（`standard` / `large` / `xlarge`）；严禁悬停改变控件几何尺寸或高频全量重绘；严禁阻塞 UI 主线程；完整规范见 [`DESIGN.md`](DESIGN.md) 与 [`PARITY_CONTRACT.md`](PARITY_CONTRACT.md)。
6. **【硬性规则 6】实测分流门禁（日常本机，发版强制 XP）**：
   - 日常开发与联调完成离线门禁后，默认在本机 AutoCAD 2007 / JDPaint 5.21 实测确认实际效果（测试只用新建临时空白图，结束时仅 `Close(False)`，严禁保存/关闭/修改用户已打开图纸）；
   - **正式“存档上传”强制在 Windows XP SP3 虚拟机完成端到端实测并生成 `build\state\xp_pass_receipt.json` 回执**（含截图人工验图无裁切遮挡），未通过回执校验禁止发版上传（仅用户书面免除可例外）。
7. **【硬性规则 7】测试版/正式版同号转正命名与双 zip 上传门禁**：
   - 开启新程序周期先运行 `tools\bump_version.ps1`；联调期输出测试版，验收通过后用 `tools\release.ps1 -Promote -Archive` 零重编转正为正式版、在 `release_history.json` 封版并生成双 zip 归档；
   - 每次“存档上传”必须同时生成并校验双 zip：`CAD插件_<VER>_正式版_<DATE>.zip` 与 `CAD插件_<VER>_AI交接与程序存档_<DATE>.zip`，同步上传 GitHub + Gitee 后通过 API 回查双端双包齐全。
8. **【硬性规则 8】发版全面同步核心文件**：每次“存档上传”须核查同步 `src\Contracts\Version.cs`、`README.md`、`START_HERE_FOR_AI.md`、`AI_HANDOFF.md`、`VERSION_SUMMARY.md`、`CHANGELOG.md`、`BUGFIX_LOG.md`、`package_info.json`，并严守 [`PRODUCT_SPEC_AND_BOUNDARIES.md`](PRODUCT_SPEC_AND_BOUNDARIES.md) 全部边界契约。
9. **【硬性规则 9】文案随代码同步与防落后门禁**：
   - 凡改动交互方式、图层落点、算法核心行为、设置页结构或报错文案，必须在同轮同步更新 CAD 命令行提示、GUI 文案、`ChineseErrorFormatter` 兜底及核心文档；
   - 必须通过 `tools\static_check.ps1` 与 `tools\parity_gate.ps1` 防落后校验；未封版文档必须标注“开发联调中 / 未封版”，严禁提前标为“正式版”。
10. **【硬性规则 10】单点改动与零新增静默 `catch`**：单轮只完成单一明确闭环，严禁修 Bug 时顺手大改无关代码；`src\` 下全部 `.cs` 严禁空 `catch` 块，异常必须记录日志、中文提示或显式降级。
11. **【硬性规则 11】单闭环验通即主动本地提交**：每完成 1 个独立改动闭环并通过门禁/测试后，主动执行本地 `git commit`（仅暂存相关文件；严禁未经用户要求擅自 `git push`）。
12. **【硬性规则 12】核心大文件改动超 30 行必须独立审 diff**：凡修改核心大文件（核心算法、任务主入口、主窗口、精雕控制器等）且单次改动超过 30 行时，提交前必须派发 1 个独立干净上下文的只读审查子智能体专审 `git diff`，核查边界条件、兼容性、零静默 `catch` 与无越界改动后再提交。
13. **【硬性规则 13】统一门禁、Git Hook 与 V3.0 六层架构红线**：
    - 克隆后运行 `tools\install_hooks.ps1` 启用 `.githooks\pre-commit`；日常验证与交付统一走 `tools\gate.ps1 fast|verify|release`；
    - 强制执行 6 层单向依赖：`Contracts(0) -> Infra(1) -> Core(2) -> Tasks(3) -> App(4) -> Ui(5)`，仅 `src\App\Host\Program.cs` 与 `src\App\Host\HostCoordinator.cs` 为组合根白名单；`src\Tasks\Common\` 为跨任务共享只读/扫描桥接层；`src\Jdpaint\` 为独立特性域，严禁 CAD Core 反向依赖；
    - 单文件行数严格 `≤ 1,200` 行，零豁免；
    - 严格遵守 [`PARITY_CONTRACT.md`](PARITY_CONTRACT.md) 12 条防走样红线。

## 3. 常用 PowerShell 命令（工程根目录执行）

```powershell
# 启用本地 Git pre-commit Hook
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\install_hooks.ps1

# 统一门禁入口
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 fast     # 提交前快检
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 verify   # 全量离线验证 + 构建 + 防走样
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 release  # 发版门禁（校验 XP 回执）

# 构建与防走样单项
.\build.bat
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\parity_gate.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\static_check.ps1

# 夹具同步、精雕回归与 XP 实测
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\ensure_fixtures.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\jdpaint_regression_live.ps1 -Offline
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\xp_full_suite.ps1 -DryRun

# 实测与排查辅助工具
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\shot_cad.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\cleanup_cad_temp.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\send_esc.ps1

# 版本递增与同号转正
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\bump_version.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\release.ps1 -Promote -Archive
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\release.ps1 -Promote -Archive -DryRun
```

> **仓库切割与归档说明**：本项目已独立迁至 `C:\Users\HaHa\Desktop\AI\CAD插件`，并已移除旧 V2 远端（`hahaha-66/CAD`、`hahaha1998/cad`）。发布前须先绑定新的 V3 远端（`git remote add github/gitee <URL>`），或通过 `upload_release.ps1 -GithubRepo/-GiteeRepo` / 环境变量 `CAD_V3_GITHUB_REPO`、`CAD_V3_GITEE_REPO` 指定，**严禁复用旧 V2 仓库**；归档 zip 输出到项目根目录 `releases/`（已加入 `.gitignore` 并从 AI 归档包排除）；交接便签 `CURRENT_TASK.md` 位于项目根目录（已加入 `.gitignore` 并从 AI 归档包排除）。

## 4. “存档上传”标准流程（同号转正封版）

1. 确认 `src\Contracts\Version.cs` 为当前新周期版本且全量离线门禁 `tools\gate.ps1 verify` 全绿；
2. 同步核查并更新 `README.md`、`START_HERE_FOR_AI.md`、`AI_HANDOFF.md`、`VERSION_SUMMARY.md`、`CHANGELOG.md`、`BUGFIX_LOG.md`、`package_info.json`、`README_TEMPLATE.txt`；
3. 在 Windows XP SP3 虚拟机运行 `tools\xp_full_suite.ps1`（执行 `tools\xp_tests\run_xp_exe_e2e.py`，参见 [`XP虚拟机实测避坑指南.md`](XP虚拟机实测避坑指南.md)）完成端到端实测与人工验图，产出 `build\state\xp_pass_receipt.json`；
4. 运行 `tools\release.ps1 -Promote -Archive`（校验指纹一致后零重编同号转正、写入 `release_history.json` 封版），生成双 zip（正式版程序包 + AI 交接存档包）并校验完整性；
5. 本地 `git commit` 并打 Tag 后上传 GitHub + Gitee，API 回查双端双包齐全。

## 5. C# 2.0 / WinXP / AutoCAD 2007 高频暗坑速查

- **AutoCAD 2007 不支持直接 `NETLOAD` `.exe`**：AutoCAD 会自动追加 `.dll` 导致 `FileNotFoundException`，必须由宿主释放内嵌 `PureCS.Engine.dll` 后再加载。
- **COM 假死（`RPC_E_CALL_REJECTED` `0x80010001`）**：AutoCAD 停留在交互命令提示时拒绝 COM 调用，必须向命令行子窗口发送 `WM_KEYDOWN/WM_KEYUP` + `VK_ESCAPE`（动态查找句柄，严禁硬编码），仅向主窗口发 ESC 无效。
- **`.NET 2.0` 编译零容忍警告**：必须带 `/warn:4 /warnaserror+ /codepage:65001`，源码统一 UTF-8，避免中文常量在非中文区域乱码。
- **WinForms 高分屏与 XP 字体发虚**：窗体必须设置 `AutoScaleMode = AutoScaleMode.None`，自绘文本启用 `ClearTypeGridFit`，字号统一走 `ThemePalette` 三档缩放。
- **引擎 DLL 被占用替换失败**：AutoCAD 进程锁定已加载 DLL，释放时需先校验哈希、遇占用给出纯中文提示（`ChineseErrorFormatter`）并清理 `.tmp` 临时文件。
- **选图高亮与撤销组顺序**：任务 3 等交互任务必须先执行 `ResolveInputs(...)` 与 `CadSelectionGuard.ClearImpliedSelection`，再 `UndoGuard.Begin()` 与关闭 `HIGHLIGHT`。
- **AutoCAD 2007 `REGENAUTO`/`REGENMODE` 读写异常**：部分环境下直接读写 `REGENAUTO` 会抛出异常，`SysVarGuard` 已自动重定向映射为 `REGENMODE`（仍须通过 `SysVarGuard` 统一守卫恢复，禁止裸读写）。
- **精雕跨线程与向导残留**：同步/探测禁止阻塞 UI 线程（使用 `ThreadPool.QueueUserWorkItem`），取消时需检查并关闭残留向导，`ToolpathWizardBridge.Register()` 必须在双处完成注册。
