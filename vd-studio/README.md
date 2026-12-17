# VD Studio · Formax 0.9.3

Windows x64 便携工程软件。发布目录为 release/VD-Studio-0.9.3，双击 VD Studio.exe。运行无需开发环境。使用手册、算法边界与验证结果位于 docs。

## 重建

Windows x64 安装 .NET 10 SDK、Python 3.11+（带 pip）、NumPy、SciPy、openpyxl。项目读取本地 .sdk 或 PATH 的 dotnet。
使用 PowerShell 7 在项目根目录执行 ./build.ps1。首轮需要 NuGet 网络访问，后续可带 -SkipRestore 使用原缓存。Studio/studio.ico 已提交，重绘图标才需要 Pillow。
templates.py 读取 Windows Python 发行版 pip 附带的 Apache 2.0 许可。如系统未提供该文件，需要补一份标准许可文本以生成通知。
发布后运行隐藏验证命令 `Start-Process -FilePath '.\release\VD-Studio-0.9.3\VD Studio.exe' -ArgumentList '--verify','build\quality093' -WindowStyle Hidden -Wait -PassThru`。
成功退出码为 0，输出窗口渲染、往返工程、报告和 ok.txt。build/quality093 为独立合成测试目录，含 18 页双主题的四组离屏测试。使用空目录可检验空工程。验证会覆盖目录内的同名测试文件。启动异常写入 %TEMP%/VD-Studio-error.log。
独立检查渲染与导出还需 PyMuPDF。运行 python Tests/check_desktop.py build/quality093，可追加旧格式验证目录与空项目目录。
执行 python package.py 打包，测试数据和 SDK 不编入用户包。

## 模块

Formax 和 Scoring 提供学生指引及赛项评价界面。Events 计算四项性能，RaceScore 独立处理修正时间及分数。对应测试为 EventsTests 和 ScoreTests。

Core 管理版本化工程、单位换算、质量闭合与基础选型。Design.V 存储原始控件文本。输入角前缀 FL/FR/RL/RR，轴前缀 f/r。
Kinematics 和 Beam 实现刚体约束与空间梁。Dynamics 为独立车辆模型，Analysis 提供信号处理和参数搜索。
Desktop、Pages、Geometry、Plot、OutputPages 为 WPF 工作区。图表及三维投影使用 WPF DrawingContext。DataFiles 处理 Excel、PDF 和 CSV。
Engineering 管理轴荷分配、安装雅可比和阻尼匹配。Tire 和 Handling 分别处理轮胎、稳态、单轨与整车瞬态。Glass、DesignPages、DrivePages 和 Visuals 为桌面组件与交互页面。
Tests/Checks.cs 和 Tests/Upgrade.cs 为 xUnit 回归集。Tests/independent.py 独立检查垂向模型，Tests/verify091.py 独立检查合成轮胎力、侧倾梯度与横摆响应。数据保存于本机 .vdproj。
