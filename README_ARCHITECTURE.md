# CAD 插件 PureCS — 工程架构与实测结论

> 当前版本：**V3.0.0（开发联调中 / 未封版）**。
> 交付形态：全功能单文件便携版 `dist\CAD插件.exe`（内嵌只读引擎 `build\PureCS.Engine.dll`）+ 12 条防走样门禁（[`PARITY_CONTRACT.md`](PARITY_CONTRACT.md) / `tools\parity_gate.ps1`）+ 统一门禁入口 `tools\gate.ps1`。
> 目标运行环境：Windows XP SP3 + AutoCAD 2007 + JDPaint 5.21 + `.NET Framework 2.0`。
> 编译工具链：`C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe`，`/platform:x86 /warn:4 /warnaserror+ /optimize+ /codepage:65001`，C# 2.0。

## 1. AutoCAD 2007 原生托管实测结论

### 1.1 COM 假死唤醒

- 初始现象：`AutoCAD.Application.17` 的 `Version` 可读，但 `Documents.Count` 等调用报
  `GetIDsOfNames(Count) hr=0x80010001`（`RPC_E_CALL_REJECTED`）。
- 根因：AutoCAD 2007 停留在交互命令提示（如 `指定对角点:`），命令处理器拒绝同步 COM 调用。
- 有效唤醒方式：
  1. 向 AutoCAD **命令行子窗口**（命令行工具条下的 `Afx:...:00010005` 编辑窗，而非主窗口）发送
     `WM_KEYDOWN/WM_KEYUP` + `VK_ESCAPE`（代码中动态查找句柄，严禁硬编码）；
  2. 发送后 1 个重试内 `Documents.Count` 恢复正常，COM 调用恢复。
- 原图保护：唤醒与测试期间禁止保存、关闭或改动用户已打开图纸。

### 1.2 `_.NETLOAD` 约束与最终交付选型

- AutoCAD 2007 `NETLOAD` 会自动在文件名后追加 `.dll`，直接加载 `.exe` 会报 `FileNotFoundException`；
- 同源码编译为 `.dll` 加载可正常注册并执行命令；
- `acedCmd` 可无弹窗同步执行 `_.LINE`、`_.PEDIT _M _J`、`_.DIMDISASSOCIATE` 等命令，返回码 `5100`。

因此采用 **“单 EXE 内嵌只读 DLL + 按需 SHA256 校验释放”** 架构：

- 最终只向用户交付 1 个单文件 `dist\CAD插件.exe`，内部以程序集资源 `PureCS.Engine.dll` 嵌入编译后的 `build\PureCS.Engine.dll`；
- 运行时按需释放到 `%LOCALAPPDATA%\AutoCutCADPlugin\bin\PureCS.Engine.dll`，释放前后校验 SHA256 并设为只读；遇被占用冲突时经 `ChineseErrorFormatter` 给出中文提示并清理 `.tmp` 临时文件；
- 无需管理员权限，不写 `Program Files` 与 `HKLM`。

## 2. 六层单向依赖与目录结构

依赖方向强制单向：`Contracts(0) -> Infra(1) -> Core(2) -> Tasks(3) -> App(4) -> Ui(5)`，全 `src\` 任意 `.cs` 严格 `≤ 1,200` 行，零空 `catch` 块。

```text
CAD插件_PureCS/
  src/
    Contracts/                    # L0 契约：VersionInfo、Defaults、设置模型、纯中文报错格式化
    Infra/
      Cad/                        # L1 CAD 基础设施：原生命令、预选清理、图层过滤、SysVar/Undo 守卫、XData、日志
      Graphics/                   # L1 图形辅助：GDI 文字轮廓提取
      Storage/                    # L1 存储：原子 JSON、MiniJson
    Core/
      Bh/                         # L2 任务 1 核心：闭合多段线/编号筛选
      Inset/                      # L2 任务 2 核心：图形内缩几何与规划
      Cut/                        # L2 任务 3 核心：轮廓切割与平面图重构
      Align/                      # L2 任务 4 核心：水平对齐
      Layout/                     # L2 任务 5 核心：排版对齐与自愈
      Dimension/                  # L2 任务 6 核心：一键标注尺寸
      Overlap/                    # L2 任务 7 核心：重叠检查与去重
      Impurity/                   # L2 任务 8 核心：净图杂质分类
    Tasks/
      Common/                     # L3 跨任务共享只读/扫描桥接层（CadScanner*.cs 已归位至 src\Tasks\Common\，消除 Infra->Core 倒挂）
      Task01Bh*.cs ... Task08*.cs # L3 8 张 CAD 任务卡编排（跨任务物理隔离）
    App/
      Engine/                     # L4 AutoCAD .NETLOAD 命令入口
      Host/                       # L4 单 EXE 宿主（组合根白名单：Program.cs、HostCoordinator.cs）
      AppStateMachine.cs ...      # L4 应用状态机、设置服务与任务注册表
    Jdpaint/                      # 独立特性域：精雕 5.21（刀库、模板、方案、向导、热键、Win32）
    Ui/
      *.cs                        # L5 WinForms UI（主窗、4×2 任务卡、12 页设置窗、排错窗、日志窗）
      Jdpaint/                    # L5 精雕首页、悬浮条、方案编辑与工作区控制器
  tests/golden/                   # 冻结的 V2.0 黄金 JSON 对拍基线（14/14 0 差异）
  tools/                          # 门禁、防走样、静态检查、对拍与编译/回归测试集
  build/                          # 编译中间产物（PureCS.Engine.dll、EmbeddedPluginHash.cs）
  dist/                           # 最终单文件交付产物（CAD插件.exe）
```

> 注：`CadScanner.cs` / `CadScanner.Part2.cs` 已归位至 `src\Tasks\Common\`，`build.ps1` 与 `tools\arch_rules.ps1` 已同步更新，彻底消除 `Infra -> Core` 分层倒挂。

## 3. V3.0.0 两段式构建与统一门禁体系

```powershell
# 一键两段式构建（含自动执行 parity_gate.ps1）
.\build.bat
# 或
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# 统一门禁体系
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 fast     # 提交前快检
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 verify   # 全量离线验证 + 构建 + 防走样
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 release  # 发版校验（要求 XP 回执）
```

两段式构建流程：

1. 使用 `.NET 2.0 csc.exe /platform:x86 /warn:4 /warnaserror+ /optimize+ /codepage:65001` 编译引擎侧目录（`Contracts`、`Infra`、`Core`、`Tasks`、`App`、`App\Engine`）产出 `build\PureCS.Engine.dll`；
2. 计算引擎 DLL 的 SHA256，自动生成 `build\gen\EmbeddedPluginHash.cs`；
3. 编译宿主侧目录（`Contracts`、`Infra\Storage`、`App` 核心三文件、`Jdpaint`、`Ui`、`Ui\Jdpaint`、`App\Host` 与 `EmbeddedPluginHash.cs`），并以资源名 `PureCS.Engine.dll` 内嵌引擎 DLL，产出单文件 `dist\CAD插件.exe`；
4. 任何编译警告均直接阻断构建；构建末尾自动调用 `tools\parity_gate.ps1` 强校验全部 12 条防走样契约。

版本信息以 `src\Contracts\Version.cs` 为唯一单源（`V3.0.0` / `3.0.0` / `3.0.0.0`，当前开发联调中 / 未封版）。

## 4. 永久红线

- `CAD插件_V1.7.16_T3交接独立版` 永久只读，任何阶段不得修改、覆盖或回写。
- 所有 AutoCAD 实测必须在新建临时空白图执行，结束时仅 `Close(False)`，严禁保存、关闭或改动用户已打开图纸。
- 仅使用 C# 2.0 / `.NET 2.0` 语法与 BCL，零新增第三方 DLL。
- 不写 `Program Files`、不写 `HKLM`、不申请管理员权限；运行数据只写当前用户目录。
- 不自动保存 CAD 图纸；CAD 任务修改只发生于内存事务 / `UndoGuard` 组内。
