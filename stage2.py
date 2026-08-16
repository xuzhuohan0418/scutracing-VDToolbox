# -*- coding: utf-8 -*-
"""Stage 2：补全 Mz/Mx/滚动阻力 + 压力依赖，导出完整 .tir。

在 Stage 0/1 基础上：
  1. 跨 8/10/12/14 psi 拟合带压力依赖的 Fy(α)、Fx(κ)
  2. 拟合回正力矩 Mz（气胎拖距模型）、翻倾力矩 Mx（线性）、滚动阻力 QSY1
  3. 相似性缩放推导本胎纵向（含压力系数）
  4. 导出含力矩/压力系数的完整 .tir
"""
import os
import numpy as np
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
plt.rcParams["font.sans-serif"] = ["Microsoft YaHei", "SimHei"]
plt.rcParams["axes.unicode_minus"] = False

from parse_ttc import load_run
from magic_formula import (mf_pure, mf_pure_p, fit_mf, fit_mf_p, similarity_fx,
                           trail, aligning_moment, fit_trail, fit_mx_coeff,
                           C_LAT, C_LONG, mu, stiffness, P0_KPA)
from export_tir import (map_lateral_p, map_longitudinal_p, map_aligning,
                        map_overturning, derive_longitudinal_params, write_tir)

BASE = r"D:/引用/暑期/暑期延伸"
CORNER = os.path.join(BASE, "RunData_Cornering_ASCII_SI_Round9")
DRIVE = os.path.join(BASE, "RunData_DriveBrake_ASCII_SI_Round9")
OUT = r"D:/Workbuddy/2026-08-16-16-26-49/tyre-toolbox/output"

NOM_FZ_C = np.array([222.4, 444.8, 667.2, 889.6, 1112.0])
NOM_FZ_D = np.array([222.4, 667.2, 1112.0, 1556.9])


def load_runs(folder, runs):
    import pandas as pd
    frames, meta = [], None
    for r in runs:
        df, m = load_run(os.path.join(folder, f"B2356run{r}.dat"))
        frames.append(df)
        meta = m
    return pd.concat(frames, ignore_index=True), meta


def _near(fz, nom, tol=60.0):
    return np.abs(fz[:, None] - nom[None, :]).min(axis=1) < tol


def extract_cornering_p(df):
    ia = np.abs(df["IA"].values); sa = df["SA"].values
    fy = df["FY"].values; fz = np.abs(df["FZ"].values)
    v = df["V"].values; p = df["P"].values
    m = (ia < 0.5) & (np.abs(sa) <= 13) & (fz > 100) & (v > 15) & (p > 50) & (p < 100)
    m &= _near(fz, NOM_FZ_C)
    return np.radians(sa[m]), -fy[m], fz[m], p[m]


def extract_moments(df):
    ia = np.abs(df["IA"].values); sa = df["SA"].values
    fy = df["FY"].values; fz = np.abs(df["FZ"].values)
    v = df["V"].values; p = df["P"].values
    mz = df["MZ"].values; mx = df["MX"].values; fx = df["FX"].values
    m = (ia < 0.5) & (np.abs(sa) <= 13) & (fz > 100) & (v > 15)
    m &= np.abs(p - P0_KPA) < 3.0   # 力矩在 12 psi 拟合
    m &= _near(fz, NOM_FZ_C)
    return np.radians(sa[m]), -fy[m], fz[m], mz[m], mx[m]


def extract_longitudinal_p(df):
    sa = np.abs(df["SA"].values); sl = df["SL"].values
    fx = df["FX"].values; fz = np.abs(df["FZ"].values); p = df["P"].values
    m = (sa < 0.5) & (np.abs(sl) <= 0.2) & (fz > 100) & (p > 50) & (p < 100)
    m &= _near(fz, NOM_FZ_D)
    return sl[m], fx[m], fz[m], p[m]


def r2(y, pred):
    return 1 - np.sum((y - pred) ** 2) / np.sum((y - np.mean(y)) ** 2)


def main():
    print("=" * 62)
    print("1. 本胎 Fy(α) 压力依赖拟合（跨 8/10/12/14 psi）")
    df, m = load_runs(CORNER, [4, 5, 6])
    sa, fy, fz, p = extract_cornering_p(df)
    print(f"  点: {len(sa)}  压力范围 {p.min():.0f}~{p.max():.0f} kPa")
    res = fit_mf_p(sa, fz, p, fy, C=C_LAT)
    p_lat_user = res.x
    pred = mf_pure_p(sa, fz, p, p_lat_user, C_LAT)
    print(f"  R²={r2(fy, pred):.4f}  a2={p_lat_user[1]:.3f}(μ)  kmu={p_lat_user[6]:.3f}  kK={p_lat_user[7]:.3f}")

    print("\n" + "=" * 62)
    print("2. 回正力矩 Mz / 翻倾力矩 Mx / 滚动阻力（12 psi）")
    sa_m, fy_m, fz_m, mz, mx = extract_moments(df)
    pt = fit_trail(sa_m, fz_m, mz, p_lat_user[:6], C_LAT)
    mz_pred = aligning_moment(sa_m, fz_m, p_lat_user[:6], pt, C_LAT)
    print(f"  Mz: t0={pt[0]:.4f} m  Ct={pt[1]:.3f}  Bt={pt[2]:.2f}  Et={pt[3]:.3f}  R²={r2(mz, mz_pred):.4f}")
    c = fit_mx_coeff(sa_m, fz_m, mx, p_lat_user[:6], C_LAT)
    mx_pred = c * fy_m
    print(f"  Mx: c={c:.4f} (Mx=c·Fy')  R²={r2(mx, mx_pred):.4f}")

    # 图：Mz、Mx
    _plot_moment(sa_m, mz, fz_m, lambda a, f0: aligning_moment(a, f0, p_lat_user[:6], pt, C_LAT),
                 "Mz vs SA（回正力矩）", "侧偏角 α (rad)", "回正力矩 Mz (Nm)", "mz_fit.png")
    _plot_moment(sa_m, mx, fz_m, lambda a, f0: c * mf_pure(a, f0, p_lat_user[:6], C_LAT),
                 "Mx vs SA（翻倾力矩）", "侧偏角 α (rad)", "翻倾力矩 Mx (Nm)", "mx_fit.png")

    print("\n" + "=" * 62)
    print("3. 参考胎 43100 压力依赖拟合")
    df, m = load_runs(CORNER, [31, 32])
    sa_r, fy_r, fz_r, p_r = extract_cornering_p(df)
    res = fit_mf_p(sa_r, fz_r, p_r, fy_r, C=C_LAT)
    p_lat_ref = res.x
    df, m = load_runs(DRIVE, [72, 73])
    sl_r, fx_r, fz_r, p_r = extract_longitudinal_p(df)
    res = fit_mf_p(sl_r, fz_r, p_r, fx_r, C=C_LONG)
    p_long_ref = res.x
    print(f"  参考胎横向 kmu={p_lat_ref[6]:.3f} kK={p_lat_ref[7]:.3f} | 纵向 kmu={p_long_ref[6]:.3f} kK={p_long_ref[7]:.3f}")

    # 滚动阻力：从 drive/brake 数据 SL≈0 处估计（free rolling）
    sl0 = np.abs(sl_r) < 0.005
    qsy1_belt = -float(np.mean(fx_r[sl0]) / (np.mean(fz_r[sl0]) + 1e-9))
    qsy1 = 0.015  # 实车典型值；砂纸带测得极低，见下
    print(f"  滚动阻力：砂纸带测得 {qsy1_belt:.4f}（异常低），实车建议 ~0.015，.tir 采用 {qsy1}")

    print("\n" + "=" * 62)
    print("4. 相似性缩放 → 本胎纵向（12 psi 基准 + 参考胎压力系数）")
    p_long_user6 = derive_longitudinal_params(p_lat_user[:6], p_lat_ref[:6], p_long_ref[:6])
    p_long_user = list(p_long_user6) + [p_long_ref[6], p_long_ref[7]]

    print("\n" + "=" * 62)
    print("5. 导出完整 .tir")
    lat = map_lateral_p(p_lat_user, C_LAT)
    lon = map_longitudinal_p(p_long_user, C_LONG)
    align = map_aligning(pt)
    over = map_overturning(c)
    path = os.path.join(OUT, "43075_R20_full.tir")
    write_tir(path, lat, lon, header_comment="full: Fy/Fx + Mz/Mx + rolling + pressure",
              align=align, over=over, qsy1=qsy1)
    print(f"  已导出: {path}")
    print(f"  横向 PPY1(kK)={lat['PPY1']:.3f} PPY3(kmu)={lat['PPY3']:.3f}")
    print(f"  纵向 PDX1={lon['PDX1']:.3f} PPX1={lon['PPX1']:.3f} PPX3={lon['PPX3']:.3f}")
    print(f"  回正 QCZ1={align['QCZ1']:.3f} QDZ1={align['QDZ1']:.4f} QBZ1={align['QBZ1']:.2f}")
    print(f"  翻倾 QSX3={over['QSX3']:.4f}  滚动 QSY1={qsy1:.4f}")


def _plot_moment(x, y, fz, fmodel, title, xl, yl, name):
    plt.figure(figsize=(8, 6))
    for fz0 in NOM_FZ_C:
        mm = np.abs(fz - fz0) < 60
        if mm.sum() > 10:
            plt.scatter(x[mm], y[mm], s=5, alpha=0.3, label=f"数据 {fz0:.0f}N")
        xx = np.linspace(x.min(), x.max(), 200)
        plt.plot(xx, fmodel(xx, fz0), lw=2.0, label=f"拟合 {fz0:.0f}N")
    plt.xlabel(xl); plt.ylabel(yl); plt.title(title)
    plt.legend(fontsize=7, ncol=2); plt.grid(alpha=0.3); plt.tight_layout()
    p = os.path.join(OUT, name)
    plt.savefig(p, dpi=110); plt.close()
    print(f"  图已保存: {p}")


if __name__ == "__main__":
    main()
