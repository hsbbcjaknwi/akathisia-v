# akathisia-v

🎯 专为《无畏契约（VALORANT）》拉伸分辨率玩家做的轻量小工具——**进游戏自动切到你的拉伸分辨率，Alt+Tab 切出回消息或退游戏立刻恢复正常桌面分辨率**，再也不用每次手动去系统显示设置里来回改。

- ⬇️ 下载最新版：[GitHub Releases](https://github.com/hsbbcjaknwi/akathisia-v/releases/latest)
- 📌 版本：`1.6` · 作者：`hsbbcjaknwi` · 更新日期：`2026-12-09`

---

## 🛡️ 会不会封号？（安全性说明）

**先说结论：它做的事情和你手动「右键桌面 → 显示设置 → 改分辨率」完全一样，只是帮你自动切。**

> 💡 作者本人已在《无畏契约（VALORANT）》高强度实战连续使用 **2 个多月**，期间零异常、零封号。需要客观说明的是，任何第三方工具都无法做出“官方 100% 担保”的夸大承诺；但本软件的所有代码完全公开透明，不触碰反作弊的任何红线：

- 🚫 **完全不碰游戏**：连游戏进程都不会打开（0 次 `OpenProcess`），不读内存、不写内存、不注入 DLL、不改任何游戏文件。
- ⌨️ **不是宏、不碰键鼠**：没有任何键盘/鼠标钩子，也不会模拟任何按键或鼠标移动。
- 📴 **纯离线运行**：完全不联网，不会向任何服务器发送或接收数据。
- 📖 **全源码公开**：一共只有 6 个极简纯 C# 源码文件，无加壳、无混淆，懂技术的人可以直接逐行核查或自己编译。

> 🔎 想查看全部系统 API 调用清单、一键自查命令，或用 Process Monitor / Wireshark 自行验证的方法，请直接拉到文末 [技术细节与安全审计](#技术细节与安全审计)。

---

## ✨ 为什么用 akathisia-v？（核心优势）

- 🪶 **极致轻量化**：整个主程序单文件仅约 **142 KB**，不套 Electron 壳、无需安装额外运行库，常驻右下角托盘零 UI 轮询唤醒、几乎零存在感。
- ⚡ **全自动无感切换**：进游戏自动切拉伸，Alt+Tab 切出回消息/看网页或退游戏立刻恢复正常桌面分辨率，不用每次手动改系统设置。
- 🎯 **全屏 / 窗口化全屏双模式无吞画面**：无论游戏里选「全屏」还是「窗口化全屏」，均自动启用驱动拉伸标志（`DMDFO_STRETCH`）、Windows CCD 强制铺满与防吞画面窗口对齐，告别左右黑边与右侧画面被裁；内置 N 卡非标准分辨率强化、一键 `1440×1080` 与监视器禁用一键修复。
- 🧩 **绿色免安装、无残留**：解压双击即用，配置和日志全放同目录，不想用了关掉自启直接删文件夹即可。
- 🎮 **支持多游戏守护**：默认开箱适配《无畏契约（VALORANT）》，也支持逗号分隔同时守护其他 FPS 游戏。
- 🌙 **纯粹简洁无打扰**：紧凑暗色界面、Win11 原生圆角，完全离线、零广告、零弹窗。

---

## 🚀 3 分钟上手指南

### ✅ 开始前只需要确认 2 件事

1. **系统里有你的拉伸分辨率**：在显卡控制面板或 Windows 显示设置里，能找到你常用的拉伸分辨率（比如 `1568×1080` 或 `1440×1080`）。如果找不到，下面常见问题里有添加方法。
2. **游戏内画面设置**：《无畏契约》设置 → 画面 → 显示模式选 **「全屏」或「窗口化全屏」均可**（1.6 起双模式均自动适配防吞拉伸），纵横比方法建议选 **「填充」**。

### 📋 使用 3 步走

1. 打开 [Releases 页面](https://github.com/hsbbcjaknwi/akathisia-v/releases/latest)，下载 **`akathisia-v-1.6.zip`** 并解压到任意独立文件夹（请不要直接在压缩包预览里双击运行），然后双击 **`akathisia-v.exe`**。
2. 第一次运行会弹出 4 步引导：选好 **「① 电脑 · 平时使用的分辨率」**（例如 `1920×1080`）和 **「② 游戏 · 进游戏切换的分辨率」**（例如 `1568×1080`），其他保持默认，一路点「下一步」到「开始使用」。
3. 正常启动《无畏契约》即可自动切换。点窗口右上角 `✕` 会缩到右下角系统托盘安静待命；右键托盘图标可以随时一键切回桌面、开启/关闭守护、设置开机自启或彻底退出。

---

## 🖥️ 主界面怎么看

打开主界面（`740×490`）后，顶部有 **4 个实时状态格**：

| 状态格 | 显示内容与用法 |
| --- | --- |
| **守护状态** | 显示「守护中 / 游戏模式 / 已关闭」，右侧开关是**本次运行的总闸**，关掉会立刻把屏幕还原回桌面分辨率 |
| **当前分辨率** | 显示显示器当前正在使用的分辨率与刷新率 |
| **显示器设备** | 正常显示「正常」；如果显示「已禁用(22)」，直接**点击这一格**就能拉起一键修复 |
| **游戏进程** | 显示游戏当前是「未运行 / 后台运行 / 前台运行」 |

下方 **4 个标签页**：

- 📜 **控制台**：记录每一次自动切换与时间，支持滚轮或拖拽滚动条查看；右上角「复制全部」可一键复制日志发给别人排查。
- 🖼️ **分辨率**：修改平时电脑分辨率与游戏拉伸分辨率，选好点「应用并保存」；也可点「立即切回电脑」或「刷新列表」。
- ⚡ **行为**：一般保持默认即可。可开关「切出游戏就恢复」、微调延迟时间、修改目标进程名（支持多个游戏，英文逗号分隔），底部还会自动显示当前显卡与 N 卡强化状态。
- 🔄 **启动**：可设置「开机自动启动」「启动时最小化」「启动后自动开启守护」，也可一键打开配置目录或「重新运行向导」。

> 💡 **小提示**：顶部的「守护总开关」只管本次运行；「启动」页里的「启动后自动开启守护」决定下次软件打开时要不要自动开始工作。如果你想开机自启但先待命，把「开机自动启动」打开、「启动后自动开启守护」关掉即可。

---

## ❓ 常见问题

🤔 **1. 进游戏了但没有自动切分辨率？**
- 先看主界面顶部第一格「守护状态」的开关是不是开着的。
- 再看「控制台」里有没有动作日志。如果游戏运行了但底部还显示「未运行」，到「行为」页核对「游戏进程名」是否与任务管理器一致（《无畏契约》国服与国际服游戏主体进程名均为 `VALORANT-Win64-Shipping`）。

⏱️ **2. 切游戏时屏幕黑屏 1~2 秒正常吗？**
- 正常。显示器切换分辨率和刷新率（尤其是 180Hz / 220Hz 等高刷）需要重新同步显示信号，切回桌面也会有短暂停顿。

🎨 **3. 列表里找不到 `1568×1080`，或者 N 卡切过去右边少一块画面怎么办？**
- **方法 A（最稳定）**：在 **NVIDIA 控制面板 → 显示 → 更改分辨率 → 自定义 → 创建自定义分辨率** 中添加固定模式：水平像素 `1568`、垂直扫描线 `1080`、刷新率填你的显示器刷新率（不稳可适当降低一档）、时序标准选 **CVT - 缩减消隐**，测试并保存后在软件里点「刷新列表」选中即可。
- **方法 B（省事替代）**：用驱动内置标准 4:3 分辨率 **`1440×1080`**，在「行为」页右下角点「改用 1440×1080」即可一键切换，不需要额外创建自定义分辨率。
- 软件对 N 卡非标准分辨率也已自带强化重试与二次校验（笔记本双显卡切换不稳时，可在「行为」页右下角把显卡强化模式从「自动」点成「强制强化」）。

🖤 **4. 电脑休眠唤醒不了黑屏，或顶部显示「已禁用(22)」？**
- 这是 Windows 里「监视器」设备节点被禁用了（和本工具是否在运行无关，重启也会一直禁用）。
- **修法**：直接点击主界面顶部的 **「显示器设备」** 那一格，或双击文件夹里的 **`修复黑屏.bat`**，在弹出的 UAC 窗口点「是」即可自动重新启用；修完建议重启一次电脑。
- **修完还唤醒黑屏**：部分显示器 220Hz 属于超频档，唤醒易失锁，可在「分辨率」页把桌面刷新率降到 `180Hz` 试一下。

🗑️ **5. 想彻底卸载删掉？**
- 如果之前开过「开机自动启动」，先在「启动」页关掉它（会自动清理注册表自启项），退出程序后直接删除整个文件夹即可，系统无任何残留。

---

## 🔧 以下为进阶与技术细节（普通玩家可忽略）

<a id="技术细节与安全审计"></a>
### 🔍 技术细节与安全审计

1. **全源码公开、无混淆、零外部依赖，可本地自编译验证**
   - 全部核心代码仅 6 个 C# 源码文件：`Core.cs`、`Program.cs`、`MainForm.cs`、`SetupForm.cs`、`Theme.cs`、`AssemblyInfo.cs`。
   - 无需安装 Visual Studio，使用 Windows 自带 `.NET Framework 4.0` 编译器执行根目录 `.\build.ps1` 即可编译出独立的 `akathisia-v.exe`，Release 页同步提供 SHA-256 校验值。

2. **全量 Win32 API 审计清单（可直接在 `*.cs` 中搜索 `DllImport` 逐行核验）**

| DLL | 调用的 API | 实际用途 |
| --- | --- | --- |
| `user32.dll` | `EnumDisplaySettingsExW`、`ChangeDisplaySettingsExW`、`EnumDisplayDevicesW`、`GetDisplayConfigBufferSizes`、`QueryDisplayConfig`、`SetDisplayConfig` | 枚举/切换系统显示模式并强制设置全屏拉伸缩放（`DMDFO_STRETCH` + `DISPLAYCONFIG_SCALING_STRETCHED`） |
| `user32.dll` | `GetForegroundWindow`、`GetWindowThreadProcessId`、`GetWindowRect`、`GetWindowLongW`、`IsIconic`、`MonitorFromWindow`、`GetMonitorInfoW`、`SetWindowPos`、`SendNotifyMessageW` | 获取前台窗口 PID 与矩形边界，防止切换分辨率后游戏窗口溢出屏幕造成「吞画面」 |
| `user32.dll` | `RegisterWindowMessage`、`PostMessage`、`ReleaseCapture`、`SendMessage` | 单实例唤醒、无边框拖拽与控制台滚动条位置同步 |
| `kernel32.dll` | `CreateToolhelp32Snapshot`、`Process32FirstW`、`Process32NextW`、`CloseHandle`、`AttachConsole` | 从系统只读进程快照表匹配进程名（**全程序 0 次 `OpenProcess`**，不向游戏申请任何进程句柄） |
| `setupapi.dll` / `cfgmgr32.dll` | `SetupDi*`、`CM_*` | 枚举显卡型号与监视器状态（默认 `DeviceMode=keep` 时不动任何设备节点） |
| `dwmapi.dll` | `DwmSetWindowAttribute` | 为工具自身窗口开启 Windows 11 原生圆角 |

3. **反作弊高危接口 0 命中自查命令**
   - 程序内无 `OpenProcess` / `ReadProcessMemory` / `WriteProcessMemory` / `VirtualAllocEx` / `CreateRemoteThread` / `LoadLibrary`；无 `SetWindowsHookEx` / `SendInput` / `keybd_event` / `mouse_event`；无 `HttpClient` / `WebClient` / `Socket`；无 `.sys` 内核驱动，仅以 `asInvoker` 普通权限运行。
   - 在源码目录运行以下 PowerShell 命令，预期输出为 **0 命中（空输出）**：

```powershell
Select-String -Path *.cs -Pattern "OpenProcess|ReadProcessMemory|WriteProcessMemory|VirtualAllocEx|CreateRemoteThread|SetWindowsHookEx|SendInput|keybd_event|mouse_event|HttpClient|WebClient|Socket"
```

4. **第三方运行时监控自验**
   - 可使用微软官方 Sysinternals **Process Monitor / Process Explorer** 或 **Wireshark** 实时监控 `akathisia-v.exe`：对游戏进程申请句柄 `0` 次、网络收发 `0` 字节、访问游戏目录 `0` 次。

---

### 🎮 N 卡非标准分辨率强化机制说明

像 `1568×1080` 这类不在 VESA 标准表和多数显示器 EDID 里的分辨率，AMD 驱动通常由缩放引擎处理后输出标准信号，而 NVIDIA 驱动会临时拼出显示模式时序，部分显示器可能偶尔拒收或错位回退。

检测到 **NVIDIA 作为当前主输出** 且 **游戏分辨率不在标准白名单**（或行为页手动切为「强制强化」）时，引擎会自动启用强化流程：

| 参数 | 普通模式 | N 卡强化模式 |
| --- | --- | --- |
| 引导分辨率等待 | `PrepareWaitMs`（默认 `2200ms`） | 至少 `3000ms`（先切 `1280×882` 促显示器重新锁信号） |
| 切换后校验等待 | `VerifyMs`（默认 `1500ms`） | 至少 `1500ms` |
| 失败重试次数 | `RetryCount`（默认 `2` 次） | 至少 `3` 次重试（共 4 轮） |
| 切换后二次校验 | 无 | 有（`1200ms` 后重读，防止驱动悄悄回滚） |

行为页右下角按钮支持三态切换：**自动 / 强制强化 / 强制关闭**（对应配置 `NvBoost=0/1/2`）。笔记本 Optimus 核显输出、独显渲染场景若自动检测不到 N 卡输出，可手动设为「强制强化」。

---

### 🩺 黑屏 / 监视器被禁用（`CM_PROB_DISABLED`）技术排查

手动检测当前监视器设备状态：

```powershell
Get-PnpDevice -Class Monitor | Format-List Status,Problem,FriendlyName,InstanceId
```

若 `Problem` 为 `CM_PROB_DISABLED`（错误码 `22`），代表监视器 PnP 设备节点被禁用，可能导致 DDC/CI 失灵、睡眠唤醒黑屏或切分辨率失锁。`fix-monitor.ps1`（及入口 `修复黑屏.bat`）会自动提权并枚举所有异常监视器，依次通过 `pnputil /enable-device` 与 `cfgmgr32.dll` 的 `CM_Enable_DevNode` 重新启用，并读取 `WmiMonitorID` 验证 EDID 通信恢复。

---

### ⚙️ 配置文件说明（`akathisia-v.ini`）

首次运行向导完成后会在程序同目录生成（兼容读取旧版 `akathisia.ini`）：

```ini
[显示]
DeskW=1920          ; 电脑分辨率宽
DeskH=1080          ; 电脑分辨率高
DeskHz=220          ; 电脑刷新率
GameW=1568          ; 游戏分辨率宽
GameH=1080          ; 游戏分辨率高
GameHz=220          ; 游戏刷新率
PrepareW=1280       ; 过渡引导分辨率宽（0 表示跳过）
PrepareH=882        ; 过渡引导分辨率高
PrepareHz=220
PrepareWaitMs=2200  ; 引导等待时间（ms）
StretchFix=1        ; 1=开启全屏/窗口化通用防吞拉伸（DMDFO_STRETCH + CCD铺满 + 窗口对齐）  0=仅切分辨率

[行为]
FocusMode=1         ; 1=切出游戏即恢复桌面  0=仅进程退出时恢复
FocusDebounceMs=600 ; 焦点判定防抖延迟（ms）
SettleMs=1000       ; 切换后稳定期（ms）
PollMs=500          ; 轮询间隔（ms）
VerifyMs=1500       ; 切换校验等待（ms）
RetryCount=2        ; 失败重试次数
CooldownSec=90      ; 连续失败冷静期（秒）
GameProc=VALORANT-Win64-Shipping  ; 游戏进程名，不含 .exe，多个用逗号分隔

[设备]
DeviceMode=keep     ; keep（不动设备）/ toggle（进游戏禁用、退出启用）/ disable（禁用不恢复）
DeviceInstanceId=   ; 指定监视器 InstanceId，留空则自动查找
DeviceSettleMs=1200

[启动]
AutoStart=0         ; 开机自启（1/0）
StartMinimized=1    ; 启动时收进托盘（1/0）
StartGuard=1        ; 启动后自动开启守护（1/0）
NvBoost=0           ; 0=自动  1=强制强化  2=强制关闭
```

---

### 💻 命令行参数

```bat
akathisia-v.exe --help           显示命令行说明
akathisia-v.exe --version        显示版本号
akathisia-v.exe --minimized      启动并直接收进托盘
akathisia-v.exe --tab=<0-3>      打开指定页面（0控制台 1分辨率 2行为 3启动）
akathisia-v.exe --status         打印当前分辨率、进程与监视器状态
akathisia-v.exe --fg             打印当前前台窗口与判定结果
akathisia-v.exe --set-desk       立即切到配置的电脑分辨率
akathisia-v.exe --set-game       立即切到配置的游戏分辨率
akathisia-v.exe --autosetup      仅写入默认配置文件，不打开界面
```

---

### 📁 文件说明与更新记录

| 文件 | 说明 |
| --- | --- |
| `akathisia-v.exe` | 主程序，单文件无外部依赖（约 142 KB） |
| `akathisia-v.ini` | 配置文件，首次运行向导后生成（兼容旧 `akathisia.ini`） |
| `akathisia-v.log` | 运行日志，超过 512 KB 自动轮转为 `akathisia-v.log.old` |
| `fix-monitor.ps1` | 监视器设备修复脚本（需管理员权限） |
| `修复黑屏.bat` | 一键提权调用 `fix-monitor.ps1` 的快捷入口 |
| `build.ps1` | 使用系统内置 `.NET 4.0` `csc.exe` 一键编译源码脚本 |

**版本规则**：大更新 `+1.0`（引擎逻辑、判断方式、文件结构改动）；小更新 `+0.1`（界面、交互、配置项、文案）。

| 版本 | 更新内容 |
| --- | --- |
| 1.0 | 首个版本：前台焦点判断、托盘、四步引导 |
| 1.1 | 界面重做（圆角 + Tab 切换 + 控制台）、守护开关、下拉框修复 |
| 1.2 | 监视器设备禁用检测与一键修复入口、黑屏排查文档 |
| 1.3 | N 卡识别、非标准分辨率强化切换、二次校验与 1440×1080 快捷切换 |
| 1.4 | 更名为 `akathisia-v` 并更换现代 V 字图标；界面紧凑化重构（`740×490` + Win11 DWM 原生圆角 + 暗色滚动条 + GDI 资源清理）；修复状态圆点透明度崩溃、行为页标签遮挡与显卡文字重叠；修复设备策略保存与 `toggle` 退出恢复；可中断等待、**`0 OpenProcess` 前台快照缓存**；支持多游戏进程、日志轮转与单实例唤醒；修复 `fix-monitor.ps1` 硬编码设备 ID |
| 1.5 | **性能优化**：托盘隐藏时停止 UI 轮询与呼吸动画定时器，前台进程改用窗口句柄+PID 联合缓存，监视器枚举与显示模式列表缓存，控制台批量加载与智能滚底；**引导初始化重构**：智能检测当前桌面分辨率与可用拉伸模式（告别 220Hz 硬编码）、欢迎页环境自检、分辨率页同模式预警与重配模式防误清空；**稳定性修复**：修复「启动时最小化」未生效与启动闪窗、前置单实例互斥锁、精确时间防抖、非 220Hz 屏引导模式兼容、切屏互斥锁与按需桌面还原、主输出显卡识别、配置原子写入与自启路径自动修正 |
| 1.6 | **全屏 / 窗口化全屏双模式正确拉伸与防吞画面**：切换游戏模式时优先匹配并显式启用 `DEVMODE` 拉伸标志（`DMDFO_STRETCH`）+ Windows CCD `DISPLAYCONFIG_SCALING_STRETCHED` 强制铺满（退出自动还原原缩放）；新增纯 `user32` 窗口几何对齐 `WinFit`（0 `OpenProcess`），切换后与局内切换显示模式时自动修正溢出/偏移窗口并发送 `WM_DISPLAYCHANGE` 通知，避免右侧或底部画面被裁；分辨率页新增「全屏/窗口化防吞拉伸」开关（`StretchFix`，默认开启），`--status` 新增 CCD 缩放状态输出 |

---

作者 `hsbbcjaknwi` · 版本 `1.6` · `2026-12-09`
