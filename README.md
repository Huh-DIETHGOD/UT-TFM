# UT-TFM

《逃离塔科夫》非官方离线地图，包含 11 张地图、33 个楼层。每次在对局中使用游戏自带截图键，地图就会更新一次位置和朝向。

**[下载 Windows 导航版](https://github.com/Huh-DIETHGOD/UT-TFM/raw/refs/heads/main/UT-TFM-Nav-Windows.zip)**

解压到新的文件夹，双击 Start.cmd。仅限 Windows x64 和 .NET Framework 4.8。首次启动在本机编译 UT-TFM-Nav.exe，之后可直接启动该程序。

- 设置 → 地图 → 旋转方式。支持自定义顺时针 0–359°、北向上、人物朝向向上。0° 恢复底图原向。人物朝向随游戏截图刷新。
- 主地图顶部「任务」按当前地图管理本地清单。输入名称后按 Enter，选择「标点」，在对应楼层点击目标。Esc 取消。已定位时显示水平直线距离。勾选完成后隐藏标记，可恢复或删除。任务进度需手动更新，不同步游戏账户。
- 设置 → 浮窗 → 浮窗不透明度（5–100%）。底色和人物视野浓度可单独调整。
- 主窗口按 F8 或在「浮窗」页切换鼠标穿透。开启后浮窗不响应鼠标。主窗口最小化时可右键系统托盘图标关闭穿透。为避免误锁，重启程序默认关闭穿透。
- 浮窗左键移动窗口，右键平移地图，滚轮缩放。主窗口按 P 开关浮窗。

以下为旧版 Windows 和独立的网页版。

| 下载 | 使用方法 | 彩色地图开关 |
| --- | --- | --- |
| [旧版 Windows 主程序](https://github.com/Huh-DIETHGOD/UT-TFM/raw/refs/heads/main/UT-TFM-Color-Windows.zip) | 解压后运行 UT-TFM.exe，适用于 Windows x64，程序未签名 | 左侧栏或右键菜单 → 彩色地图 |
| [单文件网页](https://github.com/Huh-DIETHGOD/UT-TFM/raw/refs/heads/main/UT-TFM-Color.html) | 下载后用桌面 Edge 或 Chrome 打开 | 右上角设置 → 彩色地图 |

![Windows 主程序](native/preview.png)

主窗口使用无边框标题栏。拖动顶部空白处移动窗口，双击最大化或还原，右上角可最小化、最大化和关闭。点击左侧地图卡片切换地图。按 / 搜索，Enter 显示结果。右侧斜线按钮开启两点测距，Esc 退出。

启动后显示主地图，默认关闭浮窗。点击「置顶浮窗」或在主窗口按 P 键即可切换。主窗口最小化后浮窗仍置顶，关闭浮窗后主地图继续定位。两者共享地图、定位和配色，可分别缩放。

默认水墨模式。彩色模式用蓝色表示水域、绿色表示植被、暖色表示上锁区域和楼梯。网页画中画同步主地图的配色，独立的 Windows 程序单独保存设置。

## 浮窗设置

点击齿轮或右键主地图打开「浮窗 / 地图 / 应用」。圆形直径和矩形宽高分别保存，按 Enter 或点击「应用尺寸」生效。尺寸为 Windows 逻辑像素，受显示缩放影响。鼠标移入浮窗，拖动右下方青色手柄可调整尺寸。锁定后仍可通过设置修改。滚轮缩放地图，按住右键拖动平移。浮窗右键不打开设置，拖动地图会关闭自动跟随。需要找回浮窗时点击「重置浮窗」。

![浮窗设置](native/settings.png)

## 定位

1. 手动选择当前地图。不同地图坐标可能重叠。
2. 连接文档下的 Escape from Tarkov/Screenshots 文件夹。首次连接可能显示历史位置。
3. 在游戏内截图，通常为 Print Screen。系统截图与 Steam 截图一般不包含坐标。程序只读取文件名和时间，不上传截图。位置不会在两次截图间连续更新。

Windows 版左键拖动浮窗，按住右键拖动平移，滚轮缩放。在主窗口设置圆形或矩形、透明度和尺寸。建议在游戏无边框窗口模式下使用。撤离条件和实际地形以游戏内为准。

## 本地构建

在仓库根目录执行 node standalone.cjs 生成离线网页。在 Windows PowerShell 进入 native 文件夹，运行 .\rebuild.ps1 编译主程序。内置测试可运行 .\check.ps1 和 .\Test.exe --test。

## 数据来源

底图由 Shebuka 和 [Tarkov.dev SVG Maps](https://github.com/the-hideout/tarkov-dev-svg-maps) 贡献者绘制，已调整配色和图层。地图采用 CC BY-NC-SA 4.0，禁止用于作弊。点位及地名来自 Tarkov.dev。详见 [第三方声明](dist/NOTICE.txt) 和 [地图许可](dist/map-license.txt)。本项目与 Battlestate Games 无隶属关系。
