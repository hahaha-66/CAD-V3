# XP 虚拟机实测避坑指南（V3.0 PureCS 适配版）

> 依据 Windows XP SP3 + AutoCAD 2007 + JDPaint 5.21 真机实测经验整理，并针对 V3.0 纯 C# 2.0 / `.NET Framework 2.0` 单文件便携版 `dist\CAD插件.exe` 完成全面适配。后续任何 AI 执行 XP 虚拟机实测前，先读本文件，避免从零试错。

## 1. 适用范围与红线

- 仅当用户**明确指示**进 XP 虚拟机测试（或执行正式发版验收）时才启动虚拟机；日常联调仍在本机完成。
- 虚拟机默认路径：`D:\VMs\XP\Windows XP Professional.vmx`（可通过环境变量 `XP_VM_VMX` 覆盖）；`vmrun` 默认路径：`C:\Program Files\VMware\VMware Workstation\vmrun.exe`（可通过 `XP_VM_VMRUN` 覆盖，调用参数加 `-T ws`）。
- **凭据安全红线**：严禁在任何代码、脚本或文档中硬编码明文密码或令牌。XP Guest 登录凭据统一通过环境变量 `XP_VM_USER` / `XP_VM_PASS` 或命令行参数 `-GuestUser` / `-GuestPass` 传入。
- 用户未要求“存档上传”前：**不改版本号、不正式打包、不上传、不提交运行生成的临时配置或回执文件**。
- 图纸测试一律先复制真实 DWG 夹具到 `C:\xp_test_out\work_*.dwg` 再打开，**严禁保存或覆盖任何原 DWG/DXF**（关闭时显式 `Close(False)`）。
- 卡在 AutoCAD 交互命令时先发 `ESC`，不要直接判失败。

## 2. 环境坐标速查

| 项 | 位置 |
| --- | --- |
| 主机共享目录 | `D:\VMs\XP_Share`（可用 `XP_VM_SHARE` 覆盖；Guest 内为 `\\vmware-host\Shared Folders\XP_Share`） |
| 主机取日志/截图 | `D:\VMs\XP_Share\out\`（`xp_exe_e2e.log`、`xp_exe_e2e.done`、4 张 `xp_exe_*.png`） |
| Guest 内测试 Python 3.4.4 | `C:\xp_python\python.exe`（仅用于运行轻量测试驱动，V3.0 产品本身**不依赖 Python**） |
| Guest 内驱动脚本 | `C:\xp_src\run_xp_exe_e2e.py`（用 `-B` 运行） |
| Guest 内待测 EXE | `C:\xp_app\CAD插件.exe` |
| Guest 内真实 DWG 夹具 | `C:\xp_fixtures\*.dwg` |
| Guest 内输出目录 | `C:\xp_test_out\` |
| Guest AutoCAD 2007 | `C:\Program Files\AutoCAD 2007\acad.exe` |
| Guest V3.0 引擎缓存 | `%LOCALAPPDATA%\AutoCutCADPlugin\bin\PureCS.Engine.dll`（只读 + SHA256 校验） |
| Guest V3.0 日志与配置 | `%LOCALAPPDATA%\AutoCutCADPlugin\settings.json`、`logs\purecs.log`、`logs\host.log` |
| 主机一键入口 | `tools\xp_full_suite.ps1`（PowerShell 5.1） |
| 回执签发与校验 | `tools\xp_receipt.ps1` → `build\state\xp_pass_receipt.json` |

## 3. 标准执行流程（V3.0 单文件 EXE 端到端）

1. **前置检查（零副作用）**：
   先运行 `powershell -ExecutionPolicy Bypass -File tools\xp_full_suite.ps1 -DryRun`，确认 `dist\CAD插件.exe`、`tools\xp_tests\run_xp_exe_e2e.py`、`tools\xp_receipt.ps1`、版本三元组及夹具目录就绪。
2. **设置 XP 凭据**：
   在当前终端会话中注入 `$env:XP_VM_USER` 与 `$env:XP_VM_PASS`（或调用时传 `-GuestUser` / `-GuestPass`），切勿写入仓库文件。
3. **运行全套端到端套件**：
   `powershell -ExecutionPolicy Bypass -File tools\xp_full_suite.ps1`
   - 若未传 `-NoSnapshot` 且基线快照 `xp_clean_baseline`（可通过 `XP_VM_SNAPSHOT` 覆盖）存在，脚本先回滚快照再上传产物，并在 `finally` 中自动回滚至干净基线。
   - 宿主上传单文件 `dist\CAD插件.exe`、驱动脚本 `run_xp_exe_e2e.py` 与夹具 DWG 至 Guest（**无需上传 `src/` 或 Python 业务运行环境**）。
   - 生成 `C:\xp_src\run_xp_exe_e2e.bat`，以 `vmrun runProgramInGuest -activeWindow -interactive -noWait` 启动。
4. **4 张截图文件握手**：
   宿主机轮询 `C:\xp_test_out\shot_<name>.ready`（`<name>` 依次为 `cad_home`、`jd_home`、`jd_toggled`、`settings`），调用 `vmrun captureScreen` 截取 PNG 回存至共享 `out\xp_exe_<name>.png`，再向 Guest 写入 `shot_<name>.ack` 放行下一步。
5. **结果校验与自动签发回执**：
   - 轮询 `xp_exe_e2e.done`（最长 600s）；回拷 6 个必需产物：`xp_exe_e2e.done`、`xp_exe_e2e.log`、`xp_exe_cad_home.png`、`xp_exe_jd_home.png`、`xp_exe_jd_toggled.png`、`xp_exe_settings.png`；
   - 校验 `.done` 匹配 `DONE passed/total`（`total >= 18` 且 `passed == total`）、日志含 `SUMMARY` 且无 `[FAIL]`、4 张截图均 > 1024 字节；
   - **必须人工打开 4 张 PNG 目检**无文字裁切、遮挡或布局错乱；
   - 通过后 `xp_full_suite.ps1` 自动调用 `tools\xp_receipt.ps1 -Write` 原子写入 `build\state\xp_pass_receipt.json`。

## 4. 踩坑清单（按高频顺序）

### 4.1 `vmrun` 凭据与参数传递
- **坑**：XP 登录账户未必是 `Administrator`；直接在命令行拼接空密码易被 PowerShell 吞参数，也容易引发凭据泄漏。
- **解**：统一通过 `$env:XP_VM_USER` / `$env:XP_VM_PASS`（或 `-GuestUser` / `-GuestPass`）传入 `vmrun -T ws -gu ... -gp ...`，用参数数组调用可执行文件，避免字符串拼接与日志打印明文密码。

### 4.2 共享目录路径与编码
- Guest 内共享路径含空格：`\\vmware-host\Shared Folders\XP_Share\out\...`。
- **解**：测试日志与 `.done` 一律先写 Guest 本地 `C:\xp_test_out\`（UTF-8 二进制写），测试结束后由宿主 `copyFileFromGuestToHost` 回拷，不直接依赖共享目录写锁；`cmd.exe` 重定向的 `.run.log` 为 **GBK**，查看时注意编码。
- AutoLISP 内文件路径一律使用正斜杠 `C:/...`，避免反斜杠转义。
- 向 XP 传输含中文文件名的 DWG 夹具时，优先映射为 ASCII 安全文件名（如 `fixture_01.dwg`），避免 XP 命令行代码页异常。

### 4.3 AutoCAD 启动弹窗与旧进程
- **坑**：XP 上 AutoCAD 2007 启动易弹“新功能专题研习 / 工作空间 / 指定字体给样式”等模态框，导致 COM 干等不就绪；残留 `acad.exe` 也会锁定旧图纸或引擎 DLL。
- **解**：
  1. 预置注册表 `HKCU\Software\Autodesk\AutoCAD\R17.0\ACAD-5001:804` 的 `LaunchNFW=3` 降低欢迎框出现率；
  2. 用 `ctypes` `EnumWindows` / `EnumChildWindows` 扫描上述标题窗口，优先 `SendMessageW(child, BM_CLICK /*0x00F5*/, 0, 0)` 点掉确认按钮，必要时回退坐标点击；
  3. 轮询 COM 就绪最多 90s，中途失败先发 `ESC` 再重试，不要过早判死。
- 若“指定字体给样式”反复弹出，可在干净基线快照里先手动确认一次再重拍快照。

### 4.4 COM / `cscript.exe` 环境（Guest 无 `pywin32`）
- XP 测试 Python 3.4.4 默认不含 `pywin32`，且严禁依赖 Python 3.5+ 特性（无 f-string、类型注解、`pathlib`、`subprocess.run`）。
- **解**：Guest 驱动脚本通过 `C:\WINDOWS\system32\cscript.exe //Nologo` 执行纯 stdlib 生成的临时 VBScript 调用 `AutoCAD.Application.17` / `AutoCAD.Application`；调用前强制设置 `SystemRoot=C:\WINDOWS`、`WINDIR=C:\WINDOWS`、`PROCESSOR_ARCHITEW6432=""`。

### 4.5 AutoLISP 读结果：走临时文件，不走 stdout
- 用 `(progn (setq __f (open "C:/xp_test_out/probe.txt" "w")) ... (close __f) (princ))` 写结果到临时文件；每次发送前先删除旧结果文件，防止异步时序下读到旧值造成假 PASS。
- `SendCommand` 异步执行，回读前留适当等待与轮询超时。

### 4.6 系统变量读取与还原校验
- **坑**：COM `GetVariable("REGENAUTO")` 在 XP / AutoCAD 2007 上经常报错，直接导致校验失败。
- **解**：7 个关键系统变量（`OSMODE`、`CMDECHO`、`HIGHLIGHT`、`CLAYER`、`PEDITACCEPT`、`REGENAUTO`、`DIMZIN`）统一用 AutoLISP `(vl-catch-all-apply (quote getvar) (list "NAME"))` 经临时文件读取；执行前后逐项对比一致才判 PASS。

### 4.7 截图取景、分辨率与 `.pyc` 缓存
- **分辨率**：推荐将 XP 基线快照固定为 `1024×768`，确保 4 张截图（`cad_home` / `jd_home` / `jd_toggled` / `settings`）完整无裁切。
- **缓存**：运行 Guest Python 驱动脚本一律加 `-B` 参数，防止旧 `.pyc` 干扰。
- **挂死坑**：`vmrun runScriptInGuest` 遇残留 `cmd.exe` 易挂死；改用 `runProgramInGuest -activeWindow -interactive -noWait` 配合轮询 `.done` 与 `.exit` 双标记。

## 5. 交付检查单

- [ ] `xp_exe_e2e.done` 为 `DONE passed/total`，`total >= 18` 且 `passed == total`
- [ ] `xp_exe_e2e.log` 全部 `[PASS]`，无 `[FAIL]`、无 traceback，含 `SUMMARY`
- [ ] 4 张截图（`xp_exe_cad_home.png`、`xp_exe_jd_home.png`、`xp_exe_jd_toggled.png`、`xp_exe_settings.png`）已回拷且 > 1024 字节，已人工目检无裁切遮挡
- [ ] Guest 端未保存、未覆盖任何原始 DWG/DXF，且已回滚基线快照
- [ ] `build\state\xp_pass_receipt.json` 已更新并通过 `tools\xp_receipt.ps1 -Verify`
- [ ] 仓库中无硬编码密码/令牌，未提交运行时日志或测试临时文件

## 6. V2.0 历史基线参考

- V2.0（`CAD插件_V1.7.16_T3交接独立版`）曾通过源码部署模式（`xp_all_features 28/28` + `xp_jd_cards 11/11`）及冻结 EXE 模式（`xp_exe_e2e >= 18`）完成多轮 XP SP3 验收；
- V3.0 PureCS 全面升级为纯 C# 单文件便携架构后，统一由本指南第 7 章所述的新套件执行验收。

## 7. V3.0 纯 C# 单文件 `CAD插件.exe` 专属说明与缓存清理

- **零产品 Python / 零 `src/` 部署**：
  V3.0 主程序 `dist\CAD插件.exe` 基于 `.NET Framework 2.0`（x86）单文件便携编译，内置 `PureCS.Engine.dll` 资源。XP 虚拟机验收时**不再部署工作区 `src/`，也不需要任何产品侧 Python 运行时**；Guest 内 `C:\xp_python\python.exe` 仅用于驱动测试脚本 `run_xp_exe_e2e.py`。
- **标准套件组成**：
  - `tools\xp_full_suite.ps1`：PowerShell 5.1 宿主驱动（支持 `-SkipBuild`、`-NoSnapshot`、`-PackagePath`、`-RealDwgDir`、`-GuestUser`、`-GuestPass`、`-DryRun`）；
  - `tools\xp_tests\run_xp_exe_e2e.py`：Python 3.4 兼容端到端驱动（`>= 18` 项断言，覆盖自检、GUI 窗口与 4 张截图握手、精雕探测、AutoCAD 2007 COM/DWG/7 系统变量/Undo、优雅退出）；
  - `tools\xp_receipt.ps1`：校验源码指纹、构建输入指纹与 4 张截图 SHA256，原子写入 `build\state\xp_pass_receipt.json`（已被 `.gitignore` 忽略）。
- **`.NET Framework 2.0` 与引擎 DLL 释放缓存清理**：
  - XP SP3 默认需确认已安装 `.NET Framework 2.0`（`C:\WINDOWS\Microsoft.NET\Framework\v2.0.50727\`）。
  - 每次执行 `CAD插件.exe`（或 `--selfcheck`）时，宿主会自动把内嵌引擎释放到 `%LOCALAPPDATA%\AutoCutCADPlugin\bin\PureCS.Engine.dll`，并设为**只读** + 校验 SHA256。
  - **XP 环境变量注意**：部分 XP 精简版未定义 `%LOCALAPPDATA%`，宿主会自动回退至 `%TEMP%\AutoCutCADPlugin\bin`；排查缓存时需两处同时检查。
  - **切换版本或手动清理缓存**：若此前运行中的 `acad.exe` 已通过 `NETLOAD` 加载了旧版 `PureCS.Engine.dll`，文件会被占用且带只读属性，直接覆盖会失败。清理顺序：
    1. 先保存图纸并关闭全部 `acad.exe` 与 `CAD插件.exe` 进程；
    2. 去掉只读属性再删除：`attrib -R "%LOCALAPPDATA%\AutoCutCADPlugin\bin\PureCS.Engine.dll"` → `del /Q "%LOCALAPPDATA%\AutoCutCADPlugin\bin\PureCS.Engine.dll"`（回退目录同理）；
    3. 重新运行 `CAD插件.exe --selfcheck` 确认释放的新 DLL 哈希与当前版本一致。
- **常见 V3.0 专属排错**：
  - 若 `--selfcheck` 退出码非 0，优先检查是否缺 `.NET 2.0`、引擎缓存目录是否被旧 `acad.exe` 锁定、以及 `ENGINE_READONLY=True` / `WIZARD_BRIDGE=OK` / `CAD_HOTKEY_CTRL=OK` 哪一项未通过。
  - 若 `Ctrl+Tab` / `Ctrl+,` 截图握手未切到目标窗口，确认 XP 桌面处于交互会话（`vmrun` 必须带 `-activeWindow -interactive`）且无屏保锁屏。
