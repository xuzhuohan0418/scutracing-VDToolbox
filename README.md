# Tyre Magic Formula Fitter · 轮胎 Magic Formula 拟合器

> SCUT Racing（华南理工方程式车队 · Formax Racing Team）车辆动力学工具箱首个工具
> 版本 v0.1.0

导入 FSAE TTC 轮胎测试数据，一键完成 Pacejka Magic Formula 拟合、压力/力矩/联合滑移建模，导出可喂 OptimumT / ADAMS / CarSim 的 MF 6.1 格式 `.tir` 轮胎模型。

## 核心能力

- **横向拟合** Fy(α)：多胎压联合拟合（8 参数含压力依赖），R²≈0.998
- **纵向推导** Fx(κ)：本胎无纵向数据时，由同配方参考胎相似性缩放推导（μx 直接继承 + Kx 外径比缩放，经双参考胎交叉验证）
- **回正力矩 Mz / 翻倾力矩 Mx / 滚动阻力**：气胎拖距模型 + 线性 Mx
- **联合滑移**：G 衰减函数，弯中制动/驱动工况
- **压力依赖**：PPY1/PPY3/PPX1/PPX3，不同胎压下 μ/刚度自动修正
- **导出 .tir**：MF 6.1（FITTYP=61），完整系数，可直接喂仿真
- **Web 工具**：浏览器上传数据 → 拟合 → 可视化 → 下载 .tir

## 快速开始

### 1. 安装依赖

```bash
cd tyre-toolbox
python -m venv .venv
# Windows
.venv\Scripts\activate
# Linux/Mac
source .venv/bin/activate

pip install -r requirements.txt
# 国内用户加速：
pip install -r requirements.txt -i https://pypi.tuna.tsinghua.edu.cn/simple
```

### 2. 运行 Web 工具

```bash
python -m uvicorn app:app --port 8000
```

浏览器打开 http://127.0.0.1:8000/ ，上传 cornering `.dat` 文件（如 `B2356run4.dat`）→ 拟合 → 下载 `.tir`。

### 3. 命令行（生成最终 .tir + 验证）

```bash
python stage3.py          # 完整流程：拟合 + Mz/Mx + 联合滑移 + 导出 .tir + 验证
python stage_verify.py    # 双参考胎交叉验证（检验相似性缩放假设）
```

## 数据准备

本工具处理 **FSAE TTC（Tire Test Consortium）** 的 ASCII SI 格式数据。

1. **数据获取**：需 FSAE TTC 会员资格，从官网下载（`RunData_Cornering_ASCII_SI_Round9.zip` / `RunData_DriveBrake_ASCII_SI_Round9.zip`）。
2. **数据路径**：解压后，修改 `stage0.py` / `stage2.py` / `stage3.py` / `update_coeffs.py` / `stage_verify.py` 顶部的 `BASE` 变量指向你的数据目录。
3. **数据格式**：`B2356run{N}.dat`，3 行 header（TIRF 元信息 / channel / 单位）+ 制表符分隔数据。channel 含 `SA IA SL SR FZ FX FY MZ MX P V N RE RL` + 温度。

> ⚠️ **数据 license**：TTC 数据仅限学校内部使用，**不得外发或商用**，不得上传到公开仓库。本仓库不含任何 TTC 数据。

## 项目结构

```
tyre-toolbox/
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
├── PRD.md                 # 产品需求文档
└── LICENSE
```

## 验证结果（端到端）

| 通道 | R² |
|---|---|
| Fy(α) 纯侧偏 | 0.9983 |
| Fx(κ) 纯纵滑 | 0.9939 |
| Fx 联合滑移 | 0.9873 |
| Fy 联合滑移 | 0.9281 |
| Mz 回正力矩 | 0.8794 |
| Mx 翻倾力矩 | 0.8700 |

相似性缩放交叉验证（双参考胎 43100↔43164）：μx 误差 ~1%，重载 1112N 端到端 R²=0.994。

## 技术文档

- [PRD.md](PRD.md) — 产品需求（v1.0）

## 目标轮胎

Hoosier 43075 16.0x7.5-10 R20（TTC Round 9, 2022）。该胎因 16" 外径 + offset adapter 无法传驱动力矩，**无纵向数据**，纵向特性由同配方 R20 参考胎（43100 18x6-10）相似性缩放推导。

## 版本

- **v0.1.0**（2026-08-16）：baseline 完成。横向+纵向拟合、压力依赖、Mz/Mx、联合滑移、相似性缩放（修正版）、Web 工具、完整 .tir 导出。

## License

代码采用 [MIT License](LICENSE)。

TTC 轮胎测试数据受 FSAE TTC license 限制，仅限学校内部使用，本仓库不含数据。
