# CAD插件 PureCS — 开发运维与暗坑速查（REFERENCE_DEV_CHEATSHEET.md）

> 本文档承接自 [`AGENTS.md`](../AGENTS.md) 抽离的常用命令、发布流程与高频暗坑清单，供日常执行命令、发版操作与排查问题时按需查阅；核心硬性规则以 [`AGENTS.md`](../AGENTS.md) 为准。

## 1. 常用 PowerShell 命令（工程根目录执行）

```powershell
# 启用本地 Git pre-commit Hook
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\install_hooks.ps1

# 统一门禁入口
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 fast            # 提交前快检
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 verify          # 全量离线验证 + 构建 + 防走样
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 verify -Quiet   # 静默低噪全量离线验证
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 release         # 发版门禁（校验 XP 回执）

# 单测筛选与代码符号地图生成
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\run_tests.ps1 -Filter <模块> -Quiet
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gen_code_index.ps1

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

## 2. 仓库切割、归档与“存档上传”标准流程（同号转正封版）

> **仓库切割与归档说明**：本项目已独立迁至 `C:\Users\HaHa\Desktop\AI\CAD插件`，并已移除旧 V2 远端（`hahaha-66/CAD`、`hahaha1998/cad`）。发布前须确认绑定新的 V3 远端（`git remote add github/gitee <URL>`；当前已绑定 GitHub `hahaha-66/CAD-V3` 与 Gitee `hahaha1998/cad-v3`），或通过 `upload_release.ps1 -GithubRepo/-GiteeRepo` / 环境变量 `CAD_V3_GITHUB_REPO`、`CAD_V3_GITEE_REPO` 指定，**严禁复用旧 V2 仓库**；归档 zip 输出到项目根目录 `releases/`（已加入 `.gitignore` 并从 AI 归档包排除）；交接便签 `CURRENT_TASK.md` 位于项目根目录（已加入 `.gitignore` 并从 AI 归档包排除）。

“存档上传” 5 步标准流程：

1. 确认 `src\Contracts\Version.cs` 为当前新周期版本且全量离线门禁 `tools\gate.ps1 verify` 全绿；
2. 同步核查并更新 `README.md`、`START_HERE_FOR_AI.md`、`AI_HANDOFF.md`、`VERSION_SUMMARY.md`、`CHANGELOG.md`、`BUGFIX_LOG.md`、`package_info.json`、`README_TEMPLATE.txt`；
3. 在 Windows XP SP3 虚拟机运行 `tools\xp_full_suite.ps1`（执行 `tools\xp_tests\run_xp_exe_e2e.py`，参见 [`XP虚拟机实测避坑指南.md`](../XP虚拟机实测避坑指南.md)）完成端到端实测与人工验图，产出 `build\state\xp_pass_receipt.json`；
4. 运行 `tools\release.ps1 -Promote -Archive`（校验指纹一致后零重编同号转正、写入 `release_history.json` 封版），生成双 zip（正式版程序包 + AI 交接存档包）并校验完整性；
5. 本地 `git commit` 并打 Tag 后上传 GitHub + Gitee，API 回查双端双包齐全。

## 3. C# 2.0 / WinXP / AutoCAD 2007 高频暗坑速查

- **AutoCAD 2007 不支持直接 `NETLOAD` `.exe`**：AutoCAD 会自动追加 `.dll` 导致 `FileNotFoundException`，必须由宿主释放内嵌 `PureCS.Engine.dll` 后再加载。
- **COM 假死（`RPC_E_CALL_REJECTED` `0x80010001`）**：AutoCAD 停留在交互命令提示时拒绝 COM 调用，必须向命令行子窗口发送 `WM_KEYDOWN/WM_KEYUP` + `VK_ESCAPE`（动态查找句柄，严禁硬编码），仅向主窗口发 ESC 无效。
- **`.NET 2.0` 编译零容忍警告**：必须带 `/warn:4 /warnaserror+ /codepage:65001`，源码统一 UTF-8，避免中文常量在非中文区域乱码。
- **WinForms 高分屏与 XP 字体发虚**：窗体必须设置 `AutoScaleMode = AutoScaleMode.None`，自绘文本启用 `ClearTypeGridFit`，字号统一走 `ThemePalette` 三档缩放。
- **引擎 DLL 被占用替换失败**：AutoCAD 进程锁定已加载 DLL，释放时需先校验哈希、遇占用给出纯中文提示（`ChineseErrorFormatter`）并清理 `.tmp` 临时文件。
- **选图高亮与撤销组顺序**：任务 3 等交互任务必须先执行 `ResolveInputs(...)` 与 `CadSelectionGuard.ClearImpliedSelection`，再 `UndoGuard.Begin()` 与关闭 `HIGHLIGHT`。
- **AutoCAD 2007 `REGENAUTO`/`REGENMODE` 读写异常**：部分环境下直接读写 `REGENAUTO` 会抛出异常，`SysVarGuard` 已自动重定向映射为 `REGENMODE`（仍须通过 `SysVarGuard` 统一守卫恢复，禁止裸读写）。
- **精雕跨线程与向导残留**：同步/探测禁止阻塞 UI 线程（使用 `ThreadPool.QueueUserWorkItem`），取消时需检查并关闭残留向导，`ToolpathWizardBridge.Register()` 必须在双处完成注册。
