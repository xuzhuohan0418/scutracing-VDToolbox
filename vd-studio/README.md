<div align="center">

# VD Studio

**华南理工大学 Formax 方程式赛车队 · 整车动力学辅助设计工具**

![Version](https://img.shields.io/badge/preview-v0.9.3-007AFF) ![Windows](https://img.shields.io/badge/Windows-x64-334155) ![.NET](https://img.shields.io/badge/.NET_10-WPF-6245C7)

[使用手册](docs/01-使用手册.md) · [公式与模型](docs/02-模型与公式.md) · [赛项计分](docs/04-赛项与计分.md) · [版本验收](docs/05-重构验收.md)

</div>

用同一个赛车工程比较悬架方案、运行车辆动力学试验，再用台架和赛道数据检查预测。工程保存在本地 `.vdproj` 文件中，队员可以离线交换方案。

![VD Studio 深色模式下的定速转角扫描和不足转向梯度曲线](docs/handling.png)

*界面截图来自 v0.9.3 合成验证工程。新建工程从空白参数开始。*

## 第一次使用

**已有免安装包**　完整解压 `VD-Studio-0.9.3-win-x64.zip`，双击 `VD Studio.exe`。运行时随包提供，使用端无需安装 Python、Excel 或 .NET。

**从 GitHub 获取源码**　按下方的[构建步骤](#build)生成 Windows 便携版。

### 示例 · 换主簧后，防倾杆还需要多硬？

1. 在 **整车模型** 填写含车手质量、前后配重、簧下质量、轮距和轮胎参数。
2. 在 **悬架设计 → 弹簧设计** 输入安装比和目标偏频，或切换到反算，填入已有主簧刚度。
3. 在 **防倾杆** 设置目标侧倾梯度、力臂和前轴刚度占比，回到弹簧页查看前后轴各自需要的杆件贡献。
4. 复制当前方案，只更改主簧。保持车速与转向工况一致，比较两套方案的侧倾角和四轮载荷。

![浅色模式下的弹簧设计、安装比示意图及计算过程](docs/suspension.png)

## 六个工作区

| 工作区 | 可以完成的任务 |
| --- | --- |
| 项目总览 | 复制方案、对比结果，导出 PDF、Excel 和 CSV |
| 整车模型 | 建立配重与惯量，检查轮胎特性，导入气动和轮端能力表 |
| 悬架设计 | 扫描硬点运动学，联合校核主簧与防倾杆，比较减振器挡位 |
| 动力学试验 | 运行频响、2/4/7 自由度垂向仿真、单轨及 14 自由度操稳分析，从稳态点复算阶跃响应 |
| 赛项评价 | 比较八字绕环、直线加速、高速避障、耐久测试的用时与参考得分，检查耐久电量 |
| 实测验证 | 映射 CSV / Excel 通道，分析速度分布和频谱，叠加实测与仿真信号 |

> [!IMPORTANT]
> 赛项预测采用距离域点质量模型及独立标定的性能限值。2026 电车组计分供方案试算，正式成绩以当季规则、补充通知和裁判判定为准。[查看计算边界](docs/04-赛项与计分.md)

### 旧工程迁移

打开 v1 或 v2 工程后，建议先另存为 v3 副本。各工况从旧值初始化，随后可独立修改车速、转角、随机种子和扫频范围。运行 14 自由度模型前，请单独核对并填写**有效滚动半径**。原静载半径和历史分析记录会保留。

<a id="build"></a>

## 从源码构建

在 Windows x64 安装 .NET 10 SDK、PowerShell 7 和带 pip 的 Python 3.11 或更高版本。进入含有 `build.ps1` 的 `vd-studio` 目录，执行以下命令。

```powershell
python -m pip install numpy scipy openpyxl pymupdf
.\build.ps1
python package.py
```

首次构建需要联网还原 NuGet 包。有完整缓存时可运行 `.\build.ps1 -SkipRestore`。便携包、源码包和 SHA-256 校验文件位于 `release/`。脚本优先使用本地 `.sdk`，也可使用 PATH 中的 dotnet。

<details>
<summary><strong>发布版验证与故障排查</strong></summary>

v0.9.3 发布时通过 47 项自动化测试，另有 Python 独立复算和 144 个离屏视图检查。[本版验收](docs/05-重构验收.md) · [历史验证记录](docs/03-验证报告.md)

在构建完成后运行以下命令，检查界面布局、工程往返和报告导出。

```powershell
$exe = '.\release\VD-Studio-0.9.3\VD Studio.exe'
$run = Start-Process -FilePath $exe -ArgumentList '--verify','build\quality093' -WindowStyle Hidden -Wait -PassThru
if ($run.ExitCode -ne 0) { throw '桌面验证失败，请检查临时目录中的 VD-Studio-error.log' }
python Tests/check_desktop.py build/quality093
```

- 验证会覆盖目标目录内同名测试文件。使用独立空目录可检查空白工程。
- 启动日志位于 `%TEMP%\VD-Studio-error.log`。
- `templates.py` 读取 pip 附带的 Apache 2.0 许可文本。缺失时请补齐许可文件。
- 仓库已提供应用图标。运行 `icon.py` 重绘时需额外安装 Pillow。

</details>

<details>
<summary><strong>源码导航</strong></summary>

| 领域 | 入口 |
| --- | --- |
| 工程文件、迁移与单位 | [Core.cs](Studio/Core.cs) · [DataFiles.cs](Studio/DataFiles.cs) |
| 机构与选型 | [Kinematics.cs](Studio/Kinematics.cs) · [Beam.cs](Studio/Beam.cs) · [Engineering.cs](Studio/Engineering.cs) |
| 车辆模型与优化 | [Dynamics.cs](Studio/Dynamics.cs) · [Tire.cs](Studio/Tire.cs) · [Handling.cs](Studio/Handling.cs) · [Analysis.cs](Studio/Analysis.cs) |
| 联合分析与赛项 | [JointAnalysis.cs](Studio/JointAnalysis.cs) · [Events.cs](Studio/Events.cs) · [EventCapacity.cs](Studio/EventCapacity.cs) · [Scoring.cs](Studio/Scoring.cs) |
| 桌面与图表 | [Desktop.cs](Studio/Desktop.cs) · [Glass.cs](Studio/Glass.cs) · [Plot.cs](Studio/Plot.cs) |
| 测试 | [xUnit 回归集](Tests/) · [垂向复算](Tests/independent.py) · [操稳复算](Tests/verify091.py) |

</details>
