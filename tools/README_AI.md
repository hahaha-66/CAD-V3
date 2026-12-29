# PureCS (`CAD插件`) `tools\` AI 运维与验证脚本速查

所有 `.ps1` 脚本均面向 **Windows PowerShell 5.1**（UTF-8 BOM，禁止 PS7+ 语法）。日常验证与交付优先走统一门禁 `tools\gate.ps1`。

## 核心脚本清单

| 类别 | 脚本 | 用途 |
| :--- | :--- | :--- |
| 门禁 | `tools\gate.ps1` | 统一入口：`fast`（提交前快检）、`verify`（全量离线门禁）、`release`（预检后转调发版） |
| 静态/架构 | `tools\static_check.ps1` | 静态语法、静音 catch、编码及文案防落后检查（支持 `-Staged`、`-DiffGuard`） |
| 静态/架构 | `tools\arch_rules.ps1` | 架构分层边界与单文件行数红线检查（支持 `-Staged`） |
| 静态/架构 | `tools\parity_gate.ps1` | V2/V3 关键行为与契约一致性门禁 |
| Hook | `tools\install_hooks.ps1` | 安装本地 `.githooks\pre-commit`（调用 `gate.ps1 fast`） |
| 测试 | `tools\run_tests.ps1` | 统一离线测试入口（发现 `tools\test_*\` 编译/单测/Golden 与 14 套 `compare_v2.py`；支持 `-Fast`、`-SkipSelfCheck`） |
| 测试 | `tools\test_infra_bh.ps1` | Infra / 边界基础检查 |
| 黄金对拍 | `tools\golden_diff.py` | 通用黄金 JSON 对拍差异校验工具 |
| 精雕回归 | `tools\jdpaint_regression_live.ps1` | 精雕数据对拍 + Win32/向导单测 + 离线 UI 检查 + 默认 `Alt` 触发键与首页 2 卡/桥接静态核查 + 可选窗口探测（`-Offline`、`-RequireLive`） |
| 夹具 | `tools\ensure_fixtures.ps1` | 校验/零流量复用/下载/打包 12 张真实 `.dwg` 测试夹具（`-Check`、`-Force`、`-TargetDir`、`-Source`、`-Pack`、`-SourceDir`、`-OutZip`） |
| 夹具 | `tools\fixtures_manifest.json` | 12 张真实 DWG 文件名、大小、SHA256 与双端 Release 下载地址清单 |
| 发版 | `tools\bump_version.ps1` | 递增 `src\Contracts\Version.cs` 版本号（禁止覆盖已封版旧号） |
| 发版 | `tools\release.ps1` | 同号转正/正式版构建与归档发布入口（zip 输出至 `releases\`） |
| 发版 | `tools\make_ai_archive.ps1` | 生成纯源码与文档 AI 交接包并刷新 `package_info.json`（默认输出至 `releases\`，排除 `tests/live/fixtures/real_dwg/`、`releases/` 与 `CURRENT_TASK.md`） |
| 发版 | `tools\upload_release.ps1` | 上传双 zip 到新绑定的 V3 GitHub / Gitee Release（已与旧 V2 仓库解耦，须先配远端或传 `-GithubRepo`/`-GiteeRepo`，严禁硬编码令牌） |
| XP 门禁 | `tools\xp_receipt.ps1` | 生成与校验 XP 虚拟机实测回执（`build\state\xp_pass_receipt.json`） |
| XP 实测 | `tools\xp_full_suite.ps1` | Windows XP SP3 虚拟机全套端到端实测编排脚本（支持 `-DryRun`） |
| XP 实测 | `tools\xp_tests\run_xp_exe_e2e.py` | XP 真 `CAD插件.exe` 端到端自动化测试脚本（由 `xp_full_suite.ps1` 调度） |
| CAD 运维 | `tools\shot_cad.ps1` | 聚焦 `acad` 主窗口并截取 PNG（`-Out`） |
| CAD 运维 | `tools\cleanup_cad_temp.ps1` | COM 仅关闭未保存的 `DrawingN.dwg` 临时空图（`-DryRun`），绝不保存或改动用户图纸 |
| CAD 运维 | `tools\send_esc.ps1` | 查找 `acad.exe` 可见 `#32770` 模态窗或主窗口并发送 `ESC` 中止卡死命令（`-Count`、`-DryRun`） |

## 常用目录

- `tools\test_*\`：各模块离线编译、单元测试、Golden 与 V2 对拍脚本。
- `tools\xp_tests\`：Windows XP SP3 真 `.exe` 端到端测试脚本。

> 注：早期迁移期一次性验证/抓取脚本（`verify_bh_live.py`、`verify_stage1_serial_live.py`、`verify_stage2_live.py`、`capture_v2_golden.py`、`probe_v2_bh.py`、`probe_single_exe`）已清理退出日常工具集。

## 安全注意事项

1. **禁止将真实图纸入库或打包**：`tests/live/fixtures/real_dwg/` 已在 `.gitignore` 与 `tools\make_ai_archive.ps1` 中双重排除。
2. **禁止硬编码凭据**：上传脚本只读环境变量或本机令牌文件。
3. **禁止静默吞错与强杀 AutoCAD**：CAD 运维脚本不强制结束 `acad.exe`；`cleanup_cad_temp.ps1` 严格校验 `FullName` 为空且文件名匹配 `^Drawing\d+\.dwg$` 才调用 `Close($false)`。
4. **已与 V2.0 历史仓切割**：本项目已独立迁至 `C:\Users\HaHa\Desktop\AI\CAD插件`，不再要求与历史 V2.0 仓同级摆放；如需查阅旧 V2.0 参考仓，严禁修改其中任何文件。
5. **环境变量开关**：`CAD_PLUGIN_NO_AUTO_FIXTURES=1` 禁止 `ensure_fixtures.ps1` 联网自动下载；`CAD_PLUGIN_FIXTURES_URL` 可指定自定义夹具镜像直链。
