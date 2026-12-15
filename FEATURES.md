# 应用库 · 功能与设计笔记

> 维护约定：**每次改动功能、交互或踩到新坑，都要回来更新这份文件**。  
> 它是给未来开源时看的“为什么这样做”，不只是功能清单。

最后更新：2026-12-15

---

## 1. 它是什么

一个 Windows 全屏 Launchpad：C# WinForms 只做壳，界面是本地 HTML/CSS/JS，跑在 WebView2 里。  
目标是让桌面回归“放文件的地方”，所有入口集中在一个快捷方式仓库，打开应用库就像手机主屏。

入口：桌面上的「应用库」快捷方式  
程序：仓库根目录的 `AppLibrary.exe`

---

## 2. 仓库模型

应用库只认一个快捷方式仓库：首次启动问用户放在哪，默认 `文档\Shortcuts`。桌面、开始菜单、项目目录都默认不扫描。

开始菜单和额外目录是 `library.cfg` 里的可选项，默认不写。

---

## 3. 数据来源（library.cfg）

```ini
vault=C:\Users\<你>\Documents\Shortcuts|2   # 快捷方式仓库；首次运行由引导向导写入
display=fullscreen                           # fullscreen | window
language=auto                                # auto | zh | en
hotkey=0                                     # 全局热键字（低字节 VK，高字节修饰键）
backdrop=solid                               # solid | desktop（桌面快照，可选，默认关）
autostart=0                                  # 开机自启（HKCU Run，带 --tray）
tray=0                                       # 关闭窗口留在托盘
explorermenu=1                               # 资源管理器右键菜单（HKCU）

# 可选：
# programs=<开始菜单>|6
# root=C:\Users\<你>\Desktop|1
# file=<路径>
# hidden=<路径>
# alias=<路径>|搜索别名
# !root=<目录>|N                            # 键名前加 ! 停用该目录但保留行
```

扫描根格式 `path|maxDepth`；路径不做环境变量展开。

**配置与数据位置**（面向大众分发，不再往 exe 目录写数据）：

- 标准模式：配置 `%APPDATA%\AppLibrary\library.cfg`；本地数据（`library.cache.txt`、`layout.txt`、`backdrop.jpg`、`logs\`）在 `%LOCALAPPDATA%\AppLibrary\`
- 便携模式：exe 旁存在 `library.cfg`、`portable.txt`，或带 `--portable` 参数；配置/缓存/日志/背景都在 exe 旁
- `--data-dir=<路径>` 或环境变量 `APPLIBRARY_DATA_DIR` 可覆盖本地数据目录
- `Config.Save` 用 `.tmp` + 替换写入；保存失败写 `app.log` 并提示，不再静默失败

> 旧配置里的 `projects=` / `.applibrary` 项目扫描仍能读，但不再默认开启、不再出现在分类栏，也不再写进公开文档。

---

## 4. 手机式文件夹

- 文件夹 = 仓库目录的真实子目录，天然和资源管理器同步
- 顶部「新建文件夹」→ 在仓库下建目录
- 把图标拖到文件夹格子中央即归类（自定义 pointer 拖拽；仓库里的文件是真移动，开始菜单 / 其他扫描目录 / 手动添加等外部条目会复制 `.lnk`/`.url` 或新建快捷方式进仓库，原件不动）；文件夹格子的左右各 25% 边缘留给排序，只有中间 50% 是归类区
- 所有来源的条目都能拖（之前只有 `source === "vault"` 绑定了 pointerdown，`MoveEntry` 也拒绝仓库外路径）
- 拖动排序（手机主屏式）：根目录的零散图标和文件夹格子混排，文件夹内拖图标，拖动时实时插入到目标格子的左/右半区，其他格子用 FLIP 位移动画让位；松手把当前顺序按上下文（根目录 / 各文件夹）写入 `%LOCALAPPDATA%\AppLibrary\layout.txt`，不改文件系统
  - 顺序 token：文件夹 `F:<名字>`，条目 `P:<完整路径>`；根目录序列表里 F/P token 混排；新条目 / 改名后的条目找不到旧 token 时按默认顺序排在后面
  - 搜索或切到非「全部」分类时暂不启用排序（此时列表是临时展开的扁平视图）
  - 拖文件夹格子只会排序，不会把文件夹拖进文件夹；拖条目到文件夹格子两侧边缘时文件夹照常让位排序，拖到中央才归类；文件夹内拖到面包屑 / 顶部投放区仍是移出
  - 拖拽期间的「移出文件夹」投放区在面包屑行高度，不盖住网格第一行图标
- 文件夹内也能拖出：拖到面包屑，或拖到拖动时出现在顶部的「拖到此处移出文件夹」投放区 → 移回仓库根目录
- 拖动过程中会显示提示条（根目录：拖到文件夹中间归类 / 拖到图标之间或边缘排序；文件夹内：拖到顶部「移出」区域 / 拖到图标之间排序），文件夹目标高亮；文件夹新建后的提示也会出现
- 外部拖入：原生 OLE 拖放（`RegisterDragDrop`，`NativeDropTarget` 注册在窗体与 WebView2 子 HWND 上，周期性补注册新出现的子窗口；WebView2 自带外部拖放关闭，注册失败时 `RevokeDragDrop` 后重试并记日志）
  - 拖到窗口任意位置 → 复制 `.lnk`/`.url` 或新建快捷方式（文件 / 文件夹）到仓库根目录
  - 拖到文件夹图标 → 导入该文件夹（目标不存在时回退根目录）
  - 原件不动；同目录或同目标快捷方式重复时跳过；有全屏/局部覆盖层提示「松手导入…」
  - 导入/移动/归类/重命名/自动分组后 Toast 带「撤销」，宿主保留最近 30 条撤销记录
- 文件夹格子是半透明毛玻璃，显示前 4 个成员图标 + 数量
- 点进去有面包屑，Esc / ← 返回
- 文件夹右键：打开 / 重命名 / 打开位置 / 删除（仅空文件夹）
- 文件夹内条目右键：移出文件夹
- 搜索/切分类时临时展开文件夹内容，搜得到里面应用

---

## 5. 图标系统

### 5.1 提取顺序

- `.lnk`：`IconLocation`（带索引）→ 目标 exe → 快捷方式自身
- 优先 **PrivateExtractIcons 256px**（user32），失败才退 shell 图像列表 / `ExtractAssociatedIcon`
- 提取后 Trim 透明边，再按 94% 等比放进 96px 画布
- 图标加载后给父容器加 `has-icon`，隐藏首字母占位，避免“图标叠字”

### 5.2 Steam

- 识别 `.url` 的 `steam://rungameid/<id>` 和 `steam.exe -applaunch <id>`
- 从 `SteamPath\appcache\librarycache\<id>\library_600x900.jpg` 取封面
- 居中裁方、22% 圆角；没有封面才用小图标

### 5.3 启动 Logo

- `app.ico` 的 256 条目是 PNG 压缩的，`new Icon(ico,256,256)` 会抛异常并静默回退到 32px
- `LogoForm.LoadIcon256` 自己解析 ICONDIR，取最大条目的 PNG 字节，`Image.FromStream` 再 clone
- 显示 144px，高清

---

## 6. 启动流程

0. 首次运行（没有 `library.cfg`）：`FirstRunForm` 向导让用户确认界面语言、快捷方式仓库位置（默认 `文档\Shortcuts`，可浏览），并可选：导入开始菜单应用（只扫描，不复制）、显示桌面快捷方式（只扫描，不移动）、创建桌面快捷方式、加入资源管理器右键菜单、开机自启、录制启动快捷键、使用桌面快照背景（默认不勾选，下方有本机隐私说明）；创建目录并写配置到 `%APPDATA%\AppLibrary\library.cfg`（或便携目录）。`--test` 时跳过注册表/系统修改。
1. 单实例锁（Mutex `AppLibrary.SingleInstance`）+ 事件 `AppLibrary.ShowRequest`：再次启动会唤醒已运行窗口，不会开第二个
2. `LogoForm`：360×360 **逐像素透明分层窗**（`UpdateLayeredWindow`），只有 Logo + 柔光晕，没有矩形底板；加载时呼吸（scale 1±0.03）、光晕脉冲。`--tray`/`--background`/`--minimized` 启动时不显示 Logo 和主窗，直接驻留托盘
3. `LauncherForm` 全屏但先放在屏幕外（x=-W-200）加载 WebView2
4. 等 **页面首次渲染 + 所有图标提取完成** 两个条件都满足才显示（避免全屏后再黑一段时间/字母占位）
5. 显示瞬间：`ForceForeground()`（AttachThreadInput + SetForegroundWindow + Activate）拿到焦点；Logo 自己是 topmost，`logo.BringAbove()` 保证动画在页面之上
6. Logo 320ms easeOut 放大到 1.55 倍并淡出，页面同时 240ms 淡入
7. 900ms 后释放置顶
8. 托盘：`tray=1`、`autostart=1`、设置了全局快捷键或 `--tray` 启动时显示托盘图标；启用时关闭窗口隐藏到托盘（第一次提示仍在托盘运行），托盘菜单有打开 / 设置… / 退出，双击托盘图标重新打开；`--tray` 启动会先隐藏，通过托盘或热键显示

兜底：8 秒没等到也强开。切换虚拟桌面/点到别的窗口时自动关闭：`IVirtualDesktopManager.IsWindowOnCurrentVirtualDesktop` 每 500ms 轮询 + 失焦 220ms 后检查，仍无焦点才关闭（文件/文件夹对话框期间抑制），不会跟着跑到别的桌面。  
`--test`：1200×760 小窗，不占满屏幕，测试用。

---

## 7. 显示方式

- **× 左边有一个窗口切换按钮**：最大化 ↔ 窗口，**立即生效，不用重启**（只改 Bounds，不重建 WebView2，页面状态保留）
- 「最大化」= 铺满**工作区**，底部任务栏保持可见
- 窗口是**普通窗口，不永久置顶**
- 切换虚拟桌面再回来时：VDM 每 500ms 检测到“回到本桌面”，用 `AttachThreadInput + SetForegroundWindow` 让应用库重新获得焦点、自然回到前台
- 默认**不自动关闭**（失焦/切桌面都不关）
- 窗口模式：1280×800 居中、无系统标题栏、任务栏有图标；按住顶部空白/标题区域可以拖动窗口（host 发 WM_NCLBUTTONDOWN/HTCAPTION）
- 按钮图标随之切换：窗口时显示「放大」，全屏时显示「缩小」
- 设置里的「显示方式」单选 = **启动默认**；切换按钮会同时把当前模式写进 `display=`，下次启动沿用
- 设置里的「立即重启」仍保留，用于强制重载

---

## 8. 全局快捷键、托盘与开机启动

- 设置 →「全局快捷键」→「录制」→ 按组合键；首次向导里也可录制
- 必须含 Ctrl / Alt / Shift；Esc 取消；录制时按 Delete/Backspace（无修饰键）清除
- 由应用自己 `RegisterHotKey`（`HotkeyId=0x4C42`）+ `WndProc WM_HOTKEY` 实现，不依赖桌面 `.lnk`，可在任意应用前台时唤起
- 存 `hotkey=<word>`（低字节 VK，高字节修饰键：1 Shift / 2 Ctrl / 4 Alt；0 = 未设置）；Win 修饰键映射 Shift/4、Ctrl/2、Alt/1
- 冲突防护：注册失败（被别的程序占用或组合不合法）就提示「快捷键被占用」并保留旧设置；不写坏配置
- 开启快捷键或开机自启会自动打开托盘驻留（`tray=1`），并在提示里说明应用留在托盘、快捷键全局生效；关闭托盘/自启时若仍有热键，热键不可用时会明确提示
- 托盘：`NotifyIcon` + 菜单（打开应用库 / 设置… / 退出）+ 双击打开；关闭窗口在 `tray` 或 `autostart` 开启时隐藏到托盘而不是退出；托盘首次隐藏有气泡提示
- 开机自启：HKCU `Software\Microsoft\Windows\CurrentVersion\Run` 写 `"exe" --tray`，无需管理员；从设置关闭会删除该值
- 单实例：第二次启动通过 `AppLibrary.ShowRequest` 事件让已运行实例显示窗口

---

## 9. 隐藏 / 恢复（防呆）

- 右键「从库中隐藏」：**只写 `library.cfg` 的 `hidden=`，绝不删除快捷方式文件**
- 二次确认框明确写“不会删除快捷方式文件”并显示路径
- 隐藏后 5 秒 Toast 带「撤销」
- 设置 → 库 →「已隐藏的项目›」二级页：逐项「恢复」或「恢复全部」
- 隐藏/恢复都会静默重扫，文件夹计数同步
- 全程没有删除快捷方式的入口；「移出文件夹」只是移动，「删除文件夹」只删空目录

---

## 10. 打开文件位置

- `.lnk` 会解析 `TargetPath`：
  - 目标是文件 → 在资源管理器里选中目标
  - 目标是文件夹 → 打开目标文件夹
  - 解析失败 → 退回选中 `.lnk`
- Steam 游戏（`.url` 或 `-applaunch`）：解析 appmanifest，直接打开游戏安装目录
- 普通 `.url` 没有本地位置，退回选中 `.url` 文件

---

## 11. 添加与右键入仓

- 顶层「添加文件」（复制/建快捷方式进仓库）/「扫描目录」/「新建文件夹」
- 外部文件 / 文件夹可直接拖进窗口：任意位置进仓库根目录，拖到文件夹上进该文件夹；同时有 `importexternal` 消息处理与撤销记录
- 资源管理器右键「在应用库中创建快捷方式」/ "Create shortcut in AppLibrary"（HKCU，所有文件+文件夹；名称随界面语言；可设置开关）
- 命令行等价：`AppLibrary.exe --add "<路径>"`（日志写入数据目录 `logs\add.log`）
- `.lnk`/`.url` 复制进仓库；其他文件/文件夹建快捷方式；重名加 ` (2)`
- 空仓库引导按钮：从开始菜单导入（添加开始菜单扫描根并重扫）/ 添加文件（`addfiles`）/ 打开仓库文件夹；空文件夹提示返回上一级、拖图标或直接拖文件进来
- 导入 / 扫描 / 配置 / 热键 / 右键菜单失败都有 Toast 或对话框提示，并记录到 `logs\app.log` / `add.log` / `scan.log`；设置 →「打开日志目录」可直接查看
- 卸载：

```bat
reg delete "HKCU\Software\Classes\*\shell\AppLibraryAdd" /f
reg delete "HKCU\Software\Classes\Directory\shell\AppLibraryAdd" /f
```

---

## 11.5 自动分组建议

- 顶部「自动分组建议」按钮（闪光图标，有可分组项时显示小圆点）
- 扫描仓库**根目录**里还没分组的快捷方式，按关键词规则建议：游戏 / 设计摄影 / 网络 / 开发 / AI 工具 / 影音 / 办公学习 / 系统工具；英文界面下建议文件夹名与规则说明为英文
- 可发现性：首次/导入后发现可分组项会主动弹提示「发现可以自动归类的应用 → 查看建议」（只提示一次，可在设置/引导中重新触发）
- 弹窗列出每组数量和应用名，**每组可取消勾选**；只有 ≥2 项的组才会建议；应用前可预选/取消
- 点「应用所选」后 host 批量建文件夹 + 移动文件 + 一次静默重扫；不删除任何文件；完成后 Toast 带「撤销」
- 已经分组的条目、旧配置里的项目条目、开始菜单条目不会被动
- 规则是集中式关键词表，后续可以继续补充；实际分组仍以文件系统为准，可手动再调整

## 12. 搜索与交互

- 搜索名称 + 路径 + 自定义别名，实时过滤，命中高亮；支持模糊子序列匹配与中文拼音首字母/全拼（`wx` 可匹配「微信」/别名 WeChat，`vsc` 匹配 Visual Studio Code）
- 右键图标 →「设置别名 / 修改别名」：`alias=<路径>|文本` 存配置，`SetAlias` 去首尾空白、限 80 字；别名显示在图标下方并参与搜索；缓存 v6 保存 alias
- 搜索框右侧 `×` 清空
- 分类：全部 / 应用 / 网页 / 脚本 / 项目（「项目」只在库里存在项目条目时显示）
- `Enter` 打开第一个；`↑↓←→` 选择；`/` 或 `Ctrl+F` 搜索；`Esc` 返回/清空/关闭
- 首次使用新手引导（4 步聚光高亮：搜索、分类、工具栏、拖拽整理），`localStorage` 记录已看；工具栏 `?` 或 设置 →「新手引导」可强制重开
- 设置弹窗包含：显示方式、界面语言（重新加载页面）、全局快捷键、启动与托盘、外观与资源管理器（桌面快照/右键菜单）、更改仓库位置、扫描目录管理（添加/启停/移除，仓库根目录不可停用/移除）、打开仓库文件夹、打开日志目录、隐藏项目恢复、新手引导、重启、版本号与配置/数据路径
- 右键菜单带图标；文件夹和条目菜单不同；图标菜单额外有「设置别名」
- 顶部按钮全部是图标按钮，悬停有提示；空状态有操作按钮，空文件夹有返回提示

---

## 13. 缓存与数据目录

- 本地数据目录 `AppPaths.LocalDataDir`：默认 `%LOCALAPPDATA%\AppLibrary`，可用 `--data-dir=` 或 `APPLIBRARY_DATA_DIR` 覆盖；便携模式随配置目录
- `library.cache.txt`（约 2-3MB），当前缓存头 **v6**（含 alias）
- 行格式：`v6` + 签名 + 文件夹 + 条目（路径/名字/别名 base64，图标 raw base64）
- 启动先读缓存整包渲染，后台静默重扫；签名不变就不重绘
- 图标只补缺失的；全部完成后重写缓存
- 改图标或分类逻辑要 bump 缓存头（当前 v6），强制重建一次
- 手动排序单独存 `layout.txt`（`v1`，每行是制表符分隔的 `B64(上下文)` 和若干 `B64(token)`，上下文空串 = 根目录），和扫描缓存分开；删除它即恢复默认顺序
- 日志统一存 `logs\`：`scan.log`、`add.log`、`app.log`、`scan_dump.txt`
- `.lnk` 的 kind 已按目标解析：目标是 `.bat/.cmd/.ps1` → 脚本，`.html/.htm/.url` → 网页

---

## 14. 界面与视觉

- 深色 Launchpad，背景有缓慢的极光光斑
- **背景默认纯色渐变**（`backdrop=solid`）。模糊桌面快照是**可选**的：首次向导默认不勾选并有本机隐私说明，设置里可开关；开启时启动截取工作区到数据目录 `AppPaths.BackdropPath`（`%LOCALAPPDATA%\AppLibrary\backdrop.jpg` 或便携目录），页面用 CSS `blur(30px) + 半透明暗色层` 铺在底层；关闭时立即删除本地快照；**不写进 `web/` 或仓库**，不上传。`SetBackdrop` 截取失败会回退纯色并提示
- 截图只留在本地、已被 `.gitignore` 排除（开源时不会带上用户桌面）
- 拟物按钮：上亮下暗渐变、顶部高光、内阴影、外投影、按压缩进
- 分类是凹陷轨道 + 蓝色渐变选中块
- 控件图标用 **Material Symbols Rounded（filled）**，内联 SVG sprite
  - 外层 `<svg>` viewBox 必须是 `0 0 24 24`；符号自身是 `0 -960 960 960`，两层相同会空白
- 动效遵守 `prefers-reduced-motion`；单元素 400–700ms，只动 transform/opacity

---

## 15. 调试工具

```bat
AppLibrary.exe --scan                  :: 只扫描，输出 logs\scan_dump.txt
AppLibrary.exe --test                  :: 1200×760 小窗，测试用（跳过注册表/系统修改）
AppLibrary.exe --icon "<快捷方式>" out.png  :: 导出 256px 图标
AppLibrary.exe --add "<路径>"          :: 加入仓库，日志 logs\add.log
AppLibrary.exe --lang en|zh            :: 本次强制语言
AppLibrary.exe --tray                 :: 启动隐藏到托盘
AppLibrary.exe --portable             :: 便携模式（配置/数据在 exe 旁）
AppLibrary.exe --data-dir=<路径>       :: 覆盖本地数据目录
```

日志统一在数据目录 `logs\`：`scan.log`（启动时间线/扫描耗时/SCAN ERROR）、`add.log`（添加与外部拖入）、`app.log`（配置保存、热键、拖放注册、背景、托盘、右键菜单等错误）。设置 →「打开日志目录」直达。

---

## 16. 工程坑（踩过的）

- WebView2 虚拟主机 `https://applib.local` 在本机要 ~2 秒解析；改 `file://` 后 ~90ms
- 外链 SVG 的 CSS `mask-image` 在 file:// 下不渲染，必须内联 sprite
- `new Icon(app.ico, 256, 256)` 对该 ico 抛 Range，回退 32px 导致 Logo 糊
- 重复 `.act` CSS 规则会覆盖新样式（padding 挤偏图标、渐变失效）——样式不对先查重复 selector
- `ShowInTaskbar=false` 时 `Process.MainWindowHandle == 0`，自动化要用 EnumWindows 按 PID 找 hwnd
- PowerShell 的 `SetCursorPos/mouse_event` 前要 `SetProcessDPIAware()`，否则坐标被 DPI 虚拟化
- Windows Forms 的 `Timer` 与 `System.Threading.Timer` 同名，需写全名
- 图标提取对 `.lnk` 要解析目标；否则拿到的是快捷方式通用图标
- 控制面板 / 此电脑 / 运行这类 shell 命名空间 `.lnk` 的 `TargetPath` 为空；去重时若回退成 `.lnk` 自身路径，仓库里的副本和开始菜单原件不会合并 → `KeyFor` 对空目标 `.lnk` 取内容 SHA-256
- 拖拽排序用自定义 pointer 拖拽 + DOM 重排 + FLIP（`Element.animate` 位移），不用 HTML5 DnD；每次重排前要先取消旧的位移动画再量 `getBoundingClientRect`，否则量到的是动画中间位置。`elementFromPoint` 命中的 `.tile` 若就是被拖的格子要当成空白，否则会自己和自己比

---

## 17. 已知限制

- 全局快捷键必须含 Ctrl/Alt/Shift + 一个键且不能被别的程序占用（冲突提示并保留旧设置）；需要应用驻留托盘才能全局生效
- 普通网页快捷方式没有“目标位置”，只能选中 `.url`
- 窗口模式目前固定 1280×800，暂不可调
- 图标缺失时显示首字母占位（底色按名字哈希）
- 大量图标首次提取约 3–5 秒，期间只显示 Logo（有意为之）
- 首次向导的文件夹选择器跟随系统对话框语言

---

## 18. 更新日志

- 2026-12-12 初版：WebView2 + motion-kit 界面；仓库/项目/开始菜单三来源
- 2026-12-12 手机式文件夹、拖拽归类、面包屑、重命名/移出
- 2026-12-12 图标缓存、透明 Logo 启动、图标就绪后再全屏、置顶修复
- 2026-12-12 设置：全屏/窗口、启动快捷键（冲突检测）、隐藏项目二级页
- 2026-12-12 打开文件位置解析快捷方式目标；Steam 游戏目录
- 2026-12-12 单实例锁、右键入仓、隐藏防呆（确认/撤销/恢复）
- 2026-12-12 半透明毛玻璃桌面背景（启动截图 backdrop.jpg）
- 2026-12-12 自动分组建议（关键词规则 + 勾选应用）
- 2026-12-12 切换虚拟桌面自动收起；设置单选项对齐；隐藏项目二级页；启动快捷键
- 2026-12-12 全屏/窗口即时切换按钮（× 左边）+ 窗口拖动
- 2026-12-12 切桌面/失焦自动关闭（VDM 轮询 + Deactivate），修复虚拟桌面残留
- 2026-12-12 移除失焦/切桌面自动关闭（用户要求）
- 2026-12-12 启动器始终置顶，切桌面再回来仍保持最上层
- 2026-12-12 改为不永久置顶：切回桌面时重新获得焦点
- 2026-12-12 「全屏」改为「最大化工作区（不遮任务栏）」普通窗口，去掉 TOOLWINDOW/TopMost，解决虚拟桌面跟随
- 2026-12-12 开源准备（A 档）：去掉仓库路径和个人用户名硬编码，默认仓库改为 `文档\Shortcuts`；设置页显示当前仓库路径；WebView2 DLL 改由 `fetch-vendor.bat` 从 NuGet 拉取；新增英文 README、LICENSE、THIRD-PARTY、library.cfg.example
- 2026-12-12 首次运行引导：`FirstRunForm` 问仓库位置，默认 `文档\Shortcuts`，确认后建目录并写最小配置
- 2026-12-12 公开版收敛：默认只扫描仓库，不再默认扫开始菜单/用户目录项目；空库显示「把 .lnk / .url 拖进仓库」的引导；`projects=` 保留为旧配置兼容
- 2026-12-12 分类修复：`.lnk` 按目标归类（.bat/.cmd/.ps1 → 脚本，.html/.url → 网页），「脚本」从 1 条恢复到 10 条；「项目」分类改为有项目条目时才显示；缓存头 bump 到 v4
- 2026-12-12 中英文界面（A 档）：跟随系统 UI 语言，`language=auto|zh|en` 覆盖，`--lang` 单次强制；首次引导、窗口标题、设置、菜单、空状态和常见提示英文化
- 2026-12-15 拖拽修复：所有来源条目都能拖进文件夹（外部条目复制 / 新建快捷方式入仓，原件不删）；文件夹内可拖到面包屑或顶部投放区移出到根目录；缓存头 bump 到 v5
- 2026-12-15 手机式拖拽排序：文件夹格子和文件夹内图标都能拖着换位置，实时插入 + 位移动画，顺序按根目录 / 各文件夹分别持久化到 `layout.txt`；根目录零散图标与文件夹可混排互换（文件夹中央 50% 仍是归类区，两侧边缘让位排序）；搜索 / 分类过滤时不排序
- 2026-12-15 英文界面校对：运行时菜单、设置、隐藏项目、分组建议、拖拽投放区等全部走英文文案；启动快捷键桌面快捷方式按语言命名；英文 README 改用英文界面截图（`docs/app-demo-en.png`）
- 2026-12-15 公开版大众化（v1.1.0）：
  - 配置迁到 `%APPDATA%\AppLibrary`、本地数据（缓存/布局/日志/背景）迁到 `%LOCALAPPDATA%\AppLibrary`，支持便携模式与 `--data-dir`/`APPLIBRARY_DATA_DIR`；`Config.Save` 原子写入并记录失败
  - 原生 OLE 外部拖放：文件/文件夹拖进窗口导入仓库根目录或文件夹图标，原件不改、重复跳过、覆盖层提示；WebView2 外部拖放冲突时 revoke 后重试注册
  - 首次运行向导扩展（语言、仓库、开始菜单/桌面可选扫描、桌面快捷方式、资源管理器菜单、开机自启、快捷键录制、桌面快照默认不勾选）；空状态按钮；4 步高亮新手引导（`?`/设置可重开）
  - 全局快捷键改为应用自有 `RegisterHotKey`；系统托盘、关闭留托盘、`--tray`、开机自启（HKCU Run）、单实例唤醒
  - 桌面快照改为 `backdrop=solid|desktop` 可选，默认纯色，关闭即删除本地快照，不写 `web/`
  - 移动/归类/重命名/自动分组/隐藏/导入支持 Toast「撤销」（宿主撤销栈最近 30 条）
  - 设置扩展：更改仓库位置（可移动文件）、扫描目录增删启停（仓库根不可停用/移除）、界面语言切换、启动与托盘、打开日志目录、版本号显示
  - 自动分组主动提示 + 工具栏小圆点、英文文件夹名/规则、撤销；搜索支持别名（`alias=path|text`，缓存 v6）、模糊子序列、中文拼音首字母；右键「设置别名」
  - 日志统一到数据目录 `logs\`，扫描/导入/配置/热键错误通过 Toast/对话框提示
  - 发布打包：`VERSION` 1.1.0、`tools\package.ps1` + `package.bat`、`.github/workflows/release.yml`（v* 标签自动打包发布）、`.gitignore` 补全、`library.cfg.example` 更新；新增 `FEATURES.en.md`、设置/引导截图与拖拽 GIF（`docs/drag-*-en.gif`）；README 增加 30 秒快速开始、Releases 安装、数据/隐私/日志说明

---

## 19. 素材与许可

- Ionicons 8.1.1（MIT）
- Material Symbols svg-400 0.50.0（Apache-2.0）
- anime.js 5.0.1、Motion 15.0.2（MIT）
- WebView2 SDK：`fetch-vendor.bat` 从 NuGet 拉 `Microsoft.Web.WebView2` 1.0.2210.55，不再从 SimHub/ImageGlass 抠 DLL

完整清单见 [THIRD-PARTY.md](THIRD-PARTY.md)。开源时请保留这些许可与来源说明。

---

## 20. 中英文界面（A 档）

- **语言判断**：`Config.SystemLanguage()` 看 `CultureInfo.CurrentUICulture`，`zh` → 中文，其他 → 英文；`library.cfg` 的 `language=auto|zh|en` 可覆盖，设置里的「界面语言」切换后保存并自动重载页面；`--lang en|zh` 只对本次运行生效
- **宿主文案**：`AppLibrary.cs` 里的 `L.T(zh, en)`；首次引导、窗口标题、toast、MessageBox、文件对话框都走它
- **前端文案**：静态文案在 `web/i18n.js`（`window.APP_I18N.en`）；`app.js` 的 `tr()/trf()` 翻译动态文案；`translateStatic()` 在 `settings` 消息到达时翻译静态 DOM，排除 `#grid` / `#hiddenList`
- **内部 key 仍是中文**：`state.category`、`CATS`、`kindLabel` 不做重构，只翻译显示，避免影响筛选和缓存签名
- **桌面快捷方式 / 资源管理器菜单**：随界面语言命名（中文 `应用库.lnk`、`在应用库中创建快捷方式`；英文 `AppLibrary.lnk`、`Create shortcut in AppLibrary`）
- **自动分组**：英文界面下建议文件夹名与说明使用英文；规则关键词本身保持兼顾中英文
- **浏览器预览**：直接打开 `web/index.html` 可带 `#lang=en`、`#settings`、`#suggest`、`#tour`，用合成示例数据；预览里也支持拖到文件夹/排序的本地模拟
