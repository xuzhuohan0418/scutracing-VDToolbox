<div align="center">

# Formax Racing Toolbox

**华南理工大学方程式赛车队 · 车辆动力学工具箱**

[VD Studio](vd-studio/README.md)　·　[轮胎模型拟合器](#tyre)　·　[工程计算说明](vd-studio/docs/02-模型与公式.md)

</div>

| 工具 | 适合解决的问题 | 使用环境 |
| --- | --- | --- |
| **[VD Studio · v0.9.3](vd-studio/README.md)** | 主簧和防倾杆如何匹配？改变车辆参数后，四项赛道表现和耐久电量如何变化？ | Windows x64 · 离线桌面应用 |
| **[轮胎模型拟合器 · v0.1.0](#tyre)** | 如何从 TTC 台架数据拟合轮胎力和力矩，导出 MF 6.1 格式的 `.tir` 文件？ | Python · 本地 Web 应用 |

## VD Studio

从整车配重、悬架硬点到稳态和瞬态试验，在同一个工程中比较设计方案。赛项评价覆盖八字绕环、直线加速、高速避障和耐久测试。

| 悬架设计 · 主簧选型 | 动力学试验 · 稳态转角扫描 |
| :---: | :---: |
| [![主簧选型](vd-studio/docs/suspension.png)](vd-studio/docs/suspension.png) | [![稳态转角扫描](vd-studio/docs/handling.png)](vd-studio/docs/handling.png) |

*截图使用合成验证数据。点击图片可查看完整界面。*

[构建 Windows 版](vd-studio/README.md#build) · [使用手册](vd-studio/docs/01-使用手册.md) · [赛项评价与计分](vd-studio/docs/04-赛项与计分.md) · [验证记录](vd-studio/docs/05-重构验收.md)

<a id="tyre"></a>

## 轮胎模型拟合器

导入 FSAE TTC 的轮胎试验数据，拟合 Pacejka Magic Formula 参数，查看不同胎压下的力与力矩曲线，并导出 MF 6.1 轮胎模型。

> [!IMPORTANT]
> TTC 原始测试数据受会员许可约束。请使用获授权的数据，并将原始文件保存在本地，避免上传至公开仓库。

### 核心能力

- **横向拟合** Fy(α)：多胎压联合拟合（包含压力参数项）
- **纵向推导** Fx(κ)：本胎无纵向数据时，由同配方参考胎相似性缩放推导
- **回正力矩 Mz / 翻倾力矩 Mx / 滚动阻力**：气胎拖距模型 + 线性 Mx
- **联合滑移**：G 衰减函数，弯中制动/驱动工况
- **压力依赖**：PPY1/PPY3/PPX1/PPX3，不同胎压下 μ/刚度自动修正
- **导出 .tir**：MF 6.1（FITTYP=61），完整系数，可直接喂仿真
- **Web 工具**：浏览器前端上传数据 → 拟合 → 可视化 → 下载 .tir

### 启动本地 Web 应用

在仓库根目录（包含 `app.py` 和 `requirements.txt`）创建虚拟环境。

```bash
python -m venv .venv
# Windows PowerShell
.\.venv\Scripts\Activate.ps1
# Linux / macOS 可改用 source .venv/bin/activate

pip install -r requirements.txt
# 国内用户加速：
pip install -r requirements.txt -i https://pypi.tuna.tsinghua.edu.cn/simple
```

启动服务。

```bash
python -m uvicorn app:app --port 8000
```

浏览器打开 http://127.0.0.1:8000/ ，上传 cornering `.dat` 文件（如 `B2356run4.dat`）→ 拟合 → 下载 `.tir`。

### 数据准备

本工具处理 **FSAE TTC（Tire Test Consortium）** 的 ASCII SI 格式数据。

1. **数据获取**：需 FSAE TTC 会员资格，从官方轮胎下载测试数据。


<details>
<summary><strong>轮胎拟合器源码结构</strong></summary>


```
./
├── app.py                 # FastAPI 后端（fit_lateral/fit_longitudinal/derive，含多胎压+Mz/Mx）
├── index.html             # 前端（ECharts，多胎压对比 + Mz/Mx 图表）
├── magic_formula.py       # 核心算法：MF + 相似性缩放 + 压力 + 力矩 + 联合滑移
├── export_tir.py          # .tir 导出 + 简化参数→MF6.1 映射
├── parse_ttc.py           # TTC ASCII SI (.dat) 解析器
├── stage0.py              # Stage 0：基础拟合（横向/纵向/相似性）
├── stage2.py              # Stage 2：压力 + Mz/Mx/滚动
├── stage3.py              # Stage 3：联合滑移 + 验证（最终成品来源）
├── stage_verify.py        # 双参考胎交叉验证（相似性缩放假设检验）
├── update_coeffs.py       # 补充参考胎 8 参数 + 联合滑移 G 参数到 coefficients.json
├── static/echarts.min.js  # ECharts 本地托管（避免外网 CDN）
├── output/
│   ├── coefficients.json  # 参考胎拟合参数（代码依赖，必保留）
│   ├── 43075_R20_final.tir  # 最终轮胎模型（交付物示例）
│   └── verification.json    # 验证 R²
├── requirements.txt
└── LICENSE
```

</details>

### 验证结果（以43075数据测试）

| 通道 | R² |
|---|---|
| Fy(α) 纯侧偏 | 0.9983 |
| Fx(κ) 纯纵滑 | 0.9939 |
| Fx 联合滑移 | 0.9873 |
| Fy 联合滑移 | 0.9281 |
| Mz 回正力矩 | 0.8794 |
| Mx 翻倾力矩 | 0.8700 |

相似性缩放交叉验证（双参考胎 43100↔43164）：μx 误差 ~1%，重载 1112N 端到端 R²=0.994。

### 适用范围

Hoosier 43075 16.0x7.5-10 R20（TTC Round 9, 2022）。该胎因 16" 外径 + offset adapter 无法传驱动力矩，**无纵向数据**，纵向特性由同配方 R20 参考胎（43100 18x6-10）相似性缩放推导。

## 版本记录

- **VD Studio v0.9.3**　六个工作区、独立试验参数、联合分析与旧工程迁移。

- **轮胎拟合器 v0.1.0**（2026-08-16）：baseline 完成。横向+纵向拟合、压力依赖、Mz/Mx、联合滑移、相似性缩放（修正版）、Web 工具、完整 .tir 导出。

## License

代码采用 [MIT License](LICENSE)。

TTC 轮胎测试数据受 FSAE TTC license 限制，本仓库不含数据。
