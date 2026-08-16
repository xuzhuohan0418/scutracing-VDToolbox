# -*- coding: utf-8 -*-
"""Stage 3：联合滑移（combined slip）+ 轮胎模型端到端验证。

1. 用参考胎 drive/brake 数据（SA=0/-3/-6°）拟合联合滑移衰减 Gxα(α)、Gyκ(κ)
2. 映射为 MF 6.1 R 系数，写入最终 .tir
3. 验证：Fy/Fx/Mz/Mx/联合 各通道 R² + 残差报告
"""
import os
import json
import numpy as np
import pandas as pd
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
plt.rcParams["font.sans-serif"] = ["Microsoft YaHei", "SimHei"]
plt.rcParams["axes.unicode_minus"] = False

from parse_ttc import load_run
from magic_formula import (mf_pure, mf_pure_p, fit_mf_p, fit_trail, fit_mx_coeff,
                           g_cos, fit_g, C_LAT, C_LONG)
from export_tir import (map_lateral_p, map_longitudinal_p, map_aligning,
                        map_overturning, derive_longitudinal_params, write_tir)

BASE = r"D:/引用/暑期/暑期延伸"
CORNER = os.path.join(BASE, "RunData_Cornering_ASCII_SI_Round9")
DRIVE = os.path.join(BASE, "RunData_DriveBrake_ASCII_SI_Round9")
OUT = r"D:/Workbuddy/2026-08-16-16-26-49/tyre-toolbox/output"

NOM_FZ_C = np.array([222.4, 444.8, 667.2, 889.6, 1112.0])
NOM_FZ_D = np.array([222.4, 667.2, 1112.0, 1556.9])

# 外径（英寸）— 纵向相似性缩放 Kx 用（本胎 43075=16.0，参考胎 43100=18.0）
R_USER = 16.0
R_REF = 18.0


def load_runs(folder, runs):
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
    v = df["V"].values; p = df["P"].values; mz = df["MZ"].values; mx = df["MX"].values
    m = (ia < 0.5) & (np.abs(sa) <= 13) & (fz > 100) & (v > 15)
    m &= np.abs(p - 82.7) < 3.0
    m &= _near(fz, NOM_FZ_C)
    return np.radians(sa[m]), -fy[m], fz[m], mz[m], mx[m]


def extract_longitudinal_p(df):
    sa = np.abs(df["SA"].values); sl = df["SL"].values
    fx = df["FX"].values; fz = np.abs(df["FZ"].values); p = df["P"].values
    m = (sa < 0.5) & (np.abs(sl) <= 0.2) & (fz > 100) & (p > 50) & (p < 100)
    m &= _near(fz, NOM_FZ_D)
    return sl[m], fx[m], fz[m], p[m]


def extract_combined(df):
    """联合滑移数据（所有 SA，含 -3/-6°）。返回 SL, SA(rad), FX, FY, FZ, P。"""
    sa = df["SA"].values; sl = df["SL"].values
    fx = df["FX"].values; fy = df["FY"].values
    fz = np.abs(df["FZ"].values); p = df["P"].values
    m = (fz > 100) & (np.abs(sl) <= 0.2) & (p > 50) & (p < 100)
    m &= _near(fz, NOM_FZ_D)
    return sl[m], np.radians(sa[m]), fx[m], fy[m], fz[m], p[m]


def r2(y, pred):
    return 1 - np.sum((y - pred) ** 2) / np.sum((y - np.mean(y)) ** 2)


def main():
    print("=" * 62)
    print("拟合（复用 Stage 2 流程）")
    df, _ = load_runs(CORNER, [4, 5, 6])
    sa, fy, fz, p = extract_cornering_p(df)
    p_lat_user = fit_mf_p(sa, fz, p, fy, C=C_LAT).x
    sa_m, fy_m, fz_m, mz, mx = extract_moments(df)
    pt = fit_trail(sa_m, fz_m, mz, p_lat_user[:6], C_LAT)
    c = fit_mx_coeff(sa_m, fz_m, mx, p_lat_user[:6], C_LAT)

    df, _ = load_runs(CORNER, [31, 32])
    sa_r, fy_r, fz_r, p_r = extract_cornering_p(df)
    p_lat_ref = fit_mf_p(sa_r, fz_r, p_r, fy_r, C=C_LAT).x
    df, _ = load_runs(DRIVE, [72, 73])
    sl_r, fx_r, fz_r, p_r = extract_longitudinal_p(df)
    p_long_ref = fit_mf_p(sl_r, fz_r, p_r, fx_r, C=C_LONG).x

    print("\n" + "=" * 62)
    print("联合滑移拟合（参考胎 drive/brake 数据，SA=0/-3/-6°）")
    df, _ = load_runs(DRIVE, [72, 73])
    sl_c, sa_c, fx_c, fy_c, fz_c, p_c = extract_combined(df)

    # Gxα：纵向力随侧偏角衰减。用 |κ|>0.03 且 |α|>0.5° 的点
    fx0 = mf_pure_p(sl_c, fz_c, p_c, p_long_ref, C_LONG)
    sel = (np.abs(sl_c) > 0.03) & (np.abs(sa_c) > 0.0087) & (np.abs(fx0) > 100)
    gx_meas = np.clip(np.abs(fx_c[sel]) / (np.abs(fx0[sel]) + 1e-9), 0, 1.2)
    p_gx = fit_g(np.abs(sa_c[sel]), gx_meas)
    gx_pred = g_cos(np.abs(sa_c[sel]), p_gx)
    print(f"  Gxα: Cxα={p_gx[0]:.3f} Bxα={p_gx[1]:.2f} Exα={p_gx[2]:.3f}  R²={r2(gx_meas, gx_pred):.4f} (n={len(gx_meas)})")

    # Gyκ：侧向力随滑移率衰减。用 |α|>2° 且 |κ|>0.03 的点
    fy0 = mf_pure_p(sa_c, fz_c, p_c, p_lat_ref, C_LAT)
    sel = (np.abs(sa_c) > 0.035) & (np.abs(sl_c) > 0.03) & (np.abs(fy0) > 200)
    gy_meas = np.clip(np.abs(fy_c[sel]) / (np.abs(fy0[sel]) + 1e-9), 0, 1.2)
    p_gy = fit_g(np.abs(sl_c[sel]), gy_meas)
    gy_pred = g_cos(np.abs(sl_c[sel]), p_gy)
    print(f"  Gyκ: Cyκ={p_gy[0]:.3f} Byκ={p_gy[1]:.2f} Eyκ={p_gy[2]:.3f}  R²={r2(gy_meas, gy_pred):.4f} (n={len(gy_meas)})")

    print("\n" + "=" * 62)
    print("相似性缩放 + 写最终 .tir")
    p_long_user6 = derive_longitudinal_params(p_lat_user[:6], p_lat_ref[:6], p_long_ref[:6],
                                              R_user=R_USER, R_ref=R_REF)
    p_long_user = list(p_long_user6) + [p_long_ref[6], p_long_ref[7]]
    lat = map_lateral_p(p_lat_user, C_LAT)
    lon = map_longitudinal_p(p_long_user, C_LONG)
    # 覆盖 R 系数（联合滑移）
    Cxa, Bxa, Exa = p_gx
    Cyk, Byk, Eyk = p_gy
    lat.update({"RBY1": Byk, "RBY2": 0.0, "RBY3": 0.0, "RBY4": 0.0, "RCY1": Cyk,
                "REY1": Eyk, "REY2": 0.0, "RHY1": 0.0, "RHY2": 0.0})
    lon.update({"RBX1": Bxa, "RBX2": 0.0, "RBX3": 0.0, "RCX1": Cxa,
                "REX1": Exa, "REX2": 0.0, "RHX1": 0.0})
    path = os.path.join(OUT, "43075_R20_final.tir")
    write_tir(path, lat, lon, header_comment="final: Fy/Fx+Mz/Mx+pressure+combined slip",
              align=map_aligning(pt), over=map_overturning(c), qsy1=0.015)
    print(f"  已导出: {path}")

    print("\n" + "=" * 62)
    print("端到端验证报告")
    res = {}
    # Fy（本胎，全压力）
    res["Fy(α) 纯侧偏"] = r2(fy, mf_pure_p(sa, fz, p, p_lat_user, C_LAT))
    # Fx（参考胎，纯纵滑）
    res["Fx(κ) 纯纵滑"] = r2(fx_r, mf_pure_p(sl_r, fz_r, p_r, p_long_ref, C_LONG))
    # Mz / Mx（本胎，12psi）
    res["Mz 回正力矩"] = r2(mz, aligning(sa_m, fz_m, p_lat_user[:6], pt))
    res["Mx 翻倾力矩"] = r2(mx, c * fy_m)
    # 联合滑移（参考胎）
    fx_c_model = fx0 * g_cos(sa_c, p_gx)
    res["Fx 联合(SA=-3/-6° 全部点)"] = r2(fx_c, fx_c_model)
    fy_c_model = fy0 * g_cos(sl_c, p_gy)
    res["Fy 联合(κ sweep)"] = r2(-fy_c, fy_c_model)
    # 打印
    print(f"  {'通道':<26}{'R²':>10}")
    for k, v in res.items():
        print(f"  {k:<26}{v:>10.4f}")

    # 保存验证结果
    with open(os.path.join(OUT, "verification.json"), "w", encoding="utf-8") as f:
        json.dump({"R2": res, "combined": {"p_gx": list(p_gx), "p_gy": list(p_gy)}},
                  f, ensure_ascii=False, indent=2)
    print(f"\n  验证结果已保存: verification.json")


def aligning(alpha, Fz, p_fy, pt):
    fy = mf_pure(alpha, Fz, p_fy, C_LAT)
    t0, Ct, Bt, Et = pt
    a = np.asarray(alpha, dtype=float)
    Ba = Bt * a
    return fy * t0 * np.cos(Ct * np.arctan(Ba - Et * (Ba - np.arctan(Ba))))


if __name__ == "__main__":
    main()
