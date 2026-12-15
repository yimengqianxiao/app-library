# 应用库 AppLibrary

简体中文 · [English](README.md)

> 借助 Claude Code + DeepSeek 所做的个人项目，按源码公开。功能、设计取舍和踩坑记录见 **[FEATURES.md](FEATURES.md)**（中文详细版）与 **[FEATURES.en.md](FEATURES.en.md)**（英文摘要）。

全屏 Launchpad。将快捷方式都收录在应用库里，让 Windows 拥有和 macOS 一样清爽的桌面。C# WinForms 只做壳和扫描，界面是 `web/` 里的 HTML/CSS/JS，跑在 WebView2 里。

![桌面只留壁纸和「应用库」一个图标](docs/desktop-clean.jpg)

*桌面只留壁纸和「应用库」，所有快捷方式都在一个仓库文件夹里。*

![应用库界面：开发工具和几款游戏](docs/app-demo.png)

*文件夹、应用和游戏，都从一个仓库启动。*

## 30 秒快速开始

1. **下载**：到 Releases 页面下载最新的 `AppLibrary-v*-win-x64.zip`，解压到任意可写目录（也可以按下面的「构建」自己编译）。
2. **运行 `AppLibrary.exe`**：首次启动向导会依次让你确认界面语言、快捷方式仓库位置，并可选择：同时显示开始菜单应用（只扫描）、显示桌面快捷方式、创建桌面快捷方式、加入资源管理器右键菜单、开机自启、是否使用桌面快照背景（默认关闭）、录制全局启动快捷键。
3. **加应用**：直接从资源管理器把文件 / 文件夹拖进窗口（会复制进仓库，原件不动）；或者把 `.lnk` / `.url` 丢进仓库目录；或者用顶部按钮。接着拖动图标整理即可。

![把应用拖到文件夹中间归类](docs/drag-group-en.gif)

![拖到其它图标边缘调整顺序](docs/drag-reorder-en.gif)

![文件夹内拖到顶部移出文件夹](docs/drag-out-en.gif)

*拖到文件夹中间归类，拖到其它图标之间/边缘排序；文件夹内拖到顶部「移出」区域即可移出。*

## 仓库模型

应用库只认一个快捷方式仓库：首次启动会问你放在哪，默认 `文档\Shortcuts`。往这个文件夹里丢 `.lnk` / `.url` 就会出现在库中；子文件夹就是界面里的文件夹。

- 桌面**默认不扫描**，可以只留壁纸和「应用库」一个图标
- 开始菜单、额外目录都是可选项，默认不开启；可以在首次向导、设置里添加，或写进 `library.cfg`
- 仓库是普通文件夹：备份、同步、在资源管理器里整理都行

## 界面与操作

- **分类**：全部 / 应用 / 网页 / 脚本 / 项目（「项目」只在库里有项目条目时显示）
- **搜索**：支持名称、路径、自定义别名、模糊子序列匹配，以及中文拼音首字母/全拼（例如 `wx` 搜「微信」/ WeChat，`vsc` 搜 Visual Studio Code）。右键图标可以「设置别名」，别名显示在图标下方并参与搜索。
- **手机式文件夹**：把图标**拖到文件夹中央**即归类（仓库里的文件真的移动，外部条目复制 / 新建快捷方式进仓库，原件不动）；文件夹格子两侧约 25% 边缘留给排序，中间 50% 是归类区
- **拖动排序**：零散图标和文件夹混排，文件夹内也能拖；实时插入 + 其他格子位移动画让位，顺序自动保存
- **移出文件夹**：文件夹内把图标拖到面包屑或顶部「拖到此处移出文件夹」投放区
- **从资源管理器拖入**：把任意文件 / 文件夹拖进窗口任意位置 → 复制 / 新建快捷方式导入仓库根目录；拖到文件夹图标上 → 导入该文件夹。拖动时有覆盖层提示，原件不变，重复项会跳过
- **撤销**：移动、归类、重命名、自动分组、隐藏、导入后，Toast 都带「撤销」按钮（宿主保留最近的操作栈）
- **自动分组建议**：按关键词规则建议「游戏 / 设计摄影 / 网络 / 开发 / AI 工具 / 影音 / 办公学习 / 系统工具」；发现可分组的应用时会主动弹出提示 / 工具栏显示小圆点，弹窗里可逐组取消勾选，应用后还能撤销。英文界面下文件夹名和规则文案也是英文。
- **右键菜单**：打开 / 打开文件位置 / 设置别名 / 移出文件夹 / 从库中隐藏；文件夹右键：打开 / 重命名 / 打开位置 / 删除（仅空文件夹）
- **从库中隐藏**：只写 `library.cfg` 的 `hidden=`，**绝不删除快捷方式文件**；有确认、撤销，设置里还能逐项「恢复」或「恢复全部」
- **空库引导**：空仓库时显示「从开始菜单导入 / 添加文件 / 打开仓库文件夹」三个快捷按钮；空文件夹提示可返回上一级或直接拖文件进来
- **新手引导**：首次使用有 4 步高亮引导（搜索、分类、工具栏、拖拽整理），右上角 `?` 或 设置 → 新手引导 可随时重看
- **右键「在应用库中创建快捷方式」**：HKCU，无需管理员，对所有文件和文件夹生效；`.lnk`/`.url` 直接复制进仓库，其他文件/文件夹建快捷方式，重名自动加 ` (2)`。可在设置里开关
- **快捷键**：`Enter` 打开第一个 / 选中项，`Esc` 清空 / 返回 / 关闭，方向键选择，`/` 或 `Ctrl+F` 聚焦搜索
- **窗口**：右上角 × 左边的按钮即时切换「最大化（不遮任务栏）↔ 1280×800 窗口」；全屏 / 窗口启动默认可在设置里改

## 全局快捷键、托盘与开机启动

- 设置 →「全局快捷键」→「录制」→ 按 `Ctrl / Alt / Shift + 键`（录制时按 Delete 清除）。快捷键由应用自己用 `RegisterHotKey` 注册，冲突会提示并保留旧设置。
- 启用快捷键或开机自启后，应用会驻留系统托盘：关闭窗口默认隐藏到托盘而不是退出；点击托盘图标或按快捷键可重新打开。托盘菜单有「打开应用库 / 设置… / 退出」。
- 开机自启写入 HKCU Run（`AppLibrary.exe --tray`），不需要管理员；`--tray` 也可以手动从托盘区启动。
- 单实例：再次启动会唤醒已运行的窗口，不会开第二个。
- 说明：热键只在应用运行于托盘时全局生效；设置里开启快捷键时托盘的「关闭窗口时留在托盘」会自动勾选。

## 设置

右上角齿轮打开设置：

- 显示方式（下次启动生效，也可用窗口按钮即时切换）
- 界面语言（跟随系统 / 简体中文 / English，切换后自动重载界面）
- 全局快捷键录制 / 清除
- 开机自动启动、关闭窗口时留在托盘
- 外观：是否使用模糊桌面快照背景（默认关闭）、资源管理器右键菜单开关
- 更改仓库位置…（可选把原仓库文件移动到新位置）
- 扫描目录管理：添加扫描目录…、逐项启用/停用、移除（仓库根目录不可停用或移除）
- 打开仓库文件夹、打开日志目录
- 隐藏的项目恢复页、新手引导、立即重启、版本号显示

## 桌面背景与隐私

- **默认纯色渐变背景**。桌面快照是**可选**的（首次向导里默认不勾选，设置里可开关）。
- 开启时截取当前桌面工作区并模糊，作为本地 `backdrop.jpg` 存在数据目录（`%LOCALAPPDATA%\AppLibrary\backdrop.jpg` 或便携目录），**只保存在本机、不会上传、不会写进 `web/` 或仓库**。
- 关闭后会立即删除本地快照文件。
- 应用本身不联网；只有构建时 `fetch-vendor.bat` 下载 WebView2 SDK 需要网络。
- 资源管理器右键菜单、开机启动、桌面快捷方式都只写 HKCU，可在设置或首次向导里关闭。

## 首次运行与配置文件位置

标准模式下配置在 `%APPDATA%\AppLibrary\library.cfg`，本地数据（缓存、布局、日志、可选背景）在 `%LOCALAPPDATA%\AppLibrary\`：

| 数据 | 默认位置 | 便携模式 |
|---|---|---|
| 配置 `library.cfg` | `%APPDATA%\AppLibrary\library.cfg` | exe 同目录 |
| 图标缓存 / 布局 | `%LOCALAPPDATA%\AppLibrary\library.cache.txt`、`layout.txt` | 配置文件同目录 |
| 日志（`scan.log`、`add.log`、`app.log`、`scan_dump.txt`） | `%LOCALAPPDATA%\AppLibrary\logs\` | exe 同目录的 `logs\` |
| 可选桌面快照 `backdrop.jpg` | `%LOCALAPPDATA%\AppLibrary\backdrop.jpg` | exe 同目录 |
| WebView2 用户数据 | `%LOCALAPPDATA%\AppLibrary\WebView2\` | — |

便携模式：在 exe 同目录放 `library.cfg`，或放一个空的 `portable.txt`，或运行时加 `--portable`。也可以用 `--data-dir=<路径>` 或环境变量 `APPLIBRARY_DATA_DIR` 覆盖本地数据目录。配置保存用临时文件替换，失败会写日志并提示，不会静默丢失。

首次运行写入的最小配置示例：

```ini
vault=C:\Users\<你>\Documents\Shortcuts|2
display=fullscreen
language=auto
hotkey=0
backdrop=solid
autostart=0
tray=0
explorermenu=1
```

完整键说明见 [library.cfg.example](library.cfg.example) 和下方配置表。

## 配置项（`library.cfg`）

每行 `key=value`；扫描根格式 `path|maxDepth`；在键名前加 `!`（如 `!root=...`）可停用该目录但保留这一行。路径不做环境变量展开，写绝对路径。

| 键 | 含义 |
|---|---|
| `vault=<路径>\|2` | 快捷方式仓库；子文件夹即界面文件夹。要在设置里用「更改仓库位置」修改，不能停用 |
| `programs=<开始菜单>\|6` | 可选；开始菜单快捷方式（过滤安装器/卸载器/帮助/更新程序） |
| `root=<目录>\|N` | 可选；通用扫描目录 |
| `file=<路径>` | 可选；手动添加单个文件 |
| `hidden=<路径>` | 仅在库中隐藏，绝不删除文件 |
| `alias=<路径>\|文本` | 自定义搜索别名 |
| `display=fullscreen\|window` | 启动显示方式 |
| `language=auto\|zh\|en` | 界面语言；`auto` 跟随 Windows 显示语言 |
| `hotkey=<word>` | 全局快捷键字（低字节 VK，高字节修饰键：1 Shift / 2 Ctrl / 4 Alt），`0` 为未设置 |
| `backdrop=solid\|desktop` | 背景：纯色（默认）或本机桌面快照（可选） |
| `autostart=1\|0` | 开机自动启动（HKCU Run，带 `--tray`） |
| `tray=1\|0` | 关闭窗口时留在托盘 |
| `explorermenu=1\|0` | 资源管理器右键菜单集成（HKCU） |

## 命令行

```bat
AppLibrary.exe --scan                     :: 只扫描，输出 logs\scan_dump.txt
AppLibrary.exe --test                     :: 1200×760 测试小窗
AppLibrary.exe --icon "<快捷方式>" out.png  :: 导出 256px 图标
AppLibrary.exe --add "<路径>"             :: 把文件/文件夹加入仓库（日志在 logs\add.log）
AppLibrary.exe --lang en                  :: 本次强制英文（en | zh）
AppLibrary.exe --tray                     :: 启动后隐藏到托盘
AppLibrary.exe --portable                 :: 配置/缓存/日志放在 exe 旁
AppLibrary.exe --data-dir="D:\Data\AppLibrary"  :: 覆盖本地数据目录
```

## 日志与排错

- 日志统一在 `%LOCALAPPDATA%\AppLibrary\logs\`（便携模式在 exe 旁 `logs\`）：
  - `app.log`：配置保存、背景截取、热键注册、右键菜单、托盘、WebView 初始化、撤销等错误
  - `scan.log`：启动时间线和扫描耗时；`SCAN ERROR` 记录扫描异常
  - `add.log`：命令行添加和外部拖入导入记录
- 设置 →「打开日志目录」可直接打开该文件夹。
- 扫描/导入/快捷键失败会通过 Toast 或对话框提示，不再静默失败。

## 构建

```bat
fetch-vendor.bat
build.bat
```

- `fetch-vendor.bat` 从 NuGet 下载 `Microsoft.Web.WebView2` 1.0.2210.55，把三个 DLL 放进 `vendor/`（该目录不进 git）
- `csc`（.NET Framework 4.x），`/platform:x64`，C# 5 语法；不需要 Visual Studio
- 构建时把 `vendor/` 里的 DLL 复制到根目录，运行时必须和 exe 同目录
- 依赖系统已装的 WebView2 Runtime（Win11 / Edge 自带）

## 打包发布

```bat
package.bat
```

`package.bat` 会先调用 `build.bat`，再由 `tools\package.ps1` 按 `VERSION` 生成 `dist\AppLibrary-v<版本>-win-x64.zip`（包含 exe、三个 WebView2 DLL、`web/`、文档和许可，自动排除用户配置/缓存/背景/日志等运行数据）。

GitHub Actions 工作流 [`.github/workflows/release.yml`](.github/workflows/release.yml) 会在推送 `v*` 标签时于 `windows-latest` 上自动拉取 SDK、编译、打包，并创建 GitHub Release 上传 zip：

```bat
git tag v1.1.0
git push origin v1.1.0
```

推送前先把 `VERSION` 改成对应版本号（工作流会校验标签与 `VERSION` 一致）。

## 项目结构

```
AppLibrary.cs             宿主：扫描、图标、WebView2、全局热键、托盘、设置、导入/撤销
web/                      界面（index.html、app.js、style.css、i18n.js 及本地库）
web/libs/                 anime.js 5.0.1、Motion（MIT）
web/assets/icons/         Ionicons（MIT）、Material Symbols（Apache-2.0）
tools/fetch-vendor.ps1    下载 WebView2 SDK 到 vendor/
tools/package.ps1         生成 dist/AppLibrary-v<版本>-win-x64.zip
build.bat、package.bat、fetch-vendor.bat
.github/workflows/release.yml
VERSION                   版本号，设置页显示
FEATURES.md               中文详细设计笔记
FEATURES.en.md            英文设计摘要
docs/                     截图与拖拽演示 GIF
app.ico、app.manifest、LICENSE、THIRD-PARTY.md、LICENSES/
```

## 已知限制

- 普通网页快捷方式没有本地目标，「打开文件位置」只能选中 `.url` 文件
- 窗口模式固定 1280×800
- 默认使用系统 shell 图标，唯一的高清特例是 Steam 封面
- 大量图标首次提取约需数秒，期间只显示启动 Logo
- 全局快捷键必须含 Ctrl/Alt/Shift + 一个键，且不能被别的程序占用（冲突会提示并保留旧设置）；需要应用驻留托盘才能在任意位置唤起
- 首次运行向导里的文件夹选择框跟随系统对话框语言

## 许可

MIT — 见 [LICENSE](LICENSE)。第三方组件与许可见 [THIRD-PARTY.md](THIRD-PARTY.md)。
