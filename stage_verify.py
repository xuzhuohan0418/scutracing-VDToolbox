# -*- coding: utf-8 -*-
"""双参考胎交叉验证：相似性缩放（由 A 胎纵向 + A/B 横向比 → 推 B 胎纵向）。

核心问题：当前「本胎纵向」由同配方参考胎 + 横向缩放比推导，假设
    s_mu = μy_B / μy_A   (横向峰值摩擦比)   ≈   μx_B / μx_A   (纵向摩擦比)
    s_K  = Ky_B / Ky_A   (横向侧偏刚度比)   ≈   Kx_B / Kx_A   (纵向滑移刚度比)

本脚本用两个**都有实测纵向数据**的同配方 R20 参考胎（43100 18x6-10、43164 20.5x7-13）
交叉验证：实测纵向比 vs 横向缩放比，量化上述两个假设的误差。

固定 12 psi（6 参数简化 MF），与 web /api/derive 的核心逻辑一致。
"""
import os
import numpy as np
import pandas as pd

from parse_ttc import load_run
from magic_formula import (mf_pure, fit_mf, similarity_fx, mu, stiffness,
                           C_LAT, C_LONG)

BASE = r"D:/引用/暑期/暑期延伸"
CORNER = os.path.join(BASE, "RunData_Cornering_ASCII_SI_Round9")
DRIVE = os.path.join(BASE, "RunData_DriveBrake_ASCII_SI_Round9")

# 轮胎 → run 号
TIRES = {
    "43100_18x6":   {"corner": [27, 28, 29, 30, 31, 32], "drive": [68, 69, 70, 71, 72, 73]},
    "43164_20.5x7": {"corner": [16, 17, 18, 19, 20, 21], "drive": [50, 51, 52, 53, 54, 55]},
}

NOM_FZ = np.array([222.4, 444.8, 667.2, 889.6, 1112.0, 1334.5, 1556.9])

# 外径（英寸）：43100=18.0, 43164=20.5（用于修正后 similarity_fx 的 Kx 外径比缩放）
R_A = 18.0   # 43100
R_B = 20.5   # 43164


def load_runs(folder, runs):
    frames = []
    for r in runs:
        df, _ = load_run(os.path.join(folder, f"B2356run{r}.dat"))
        frames.append(df)
    return pd.concat(frames, ignore_index=True)


def _near(fz, nom, tol=60.0):
    return np.abs(fz[:, None] - nom[None, :]).min(axis=1) < tol


def extract_corner(df):
    ia = np.abs(df["IA"].values); sa = df["SA"].values
    fy = df["FY"].values; fz = np.abs(df["FZ"].values)
    v = df["V"].values; p = df["P"].values
    m = (ia < 0.5) & (np.abs(sa) <= 13) & (fz > 100) & (v > 15) & (np.abs(p - 82.7) < 3)
    m &= _near(fz, NOM_FZ)
    return np.radians(sa[m]), -fy[m], fz[m]


def extract_long(df):
    sa = np.abs(df["SA"].values); sl = df["SL"].values
    fx = df["FX"].values; fz = np.abs(df["FZ"].values); p = df["P"].values
    m = (sa < 0.5) & (np.abs(sl) <= 0.2) & (fz > 100) & (np.abs(p - 82.7) < 3)
    m &= _near(fz, NOM_FZ)
    return sl[m], fx[m], fz[m]


def r2(y, pred):
    return 1 - np.sum((y - pred) ** 2) / np.sum((y - np.mean(y)) ** 2)


def fit_tire(key):
    c = load_runs(CORNER, TIRES[key]["corner"])
    d = load_runs(DRIVE, TIRES[key]["drive"])
    sa, fy, fz = extract_corner(c)
    sl, fx, fz_d = extract_long(d)
    p_lat = fit_mf(sa, fz, fy, C=C_LAT).x
    p_long = fit_mf(sl, fz_d, fx, C=C_LONG).x
    return {
        "p_lat": p_lat, "p_long": p_long,
        "sa": sa, "fy": fy, "fz": fz,
        "sl": sl, "fx": fx, "fz_d": fz_d,
    }


def main():
    A = fit_tire("43100_18x6")      # 参考胎 A
    B = fit_tire("43164_20.5x7")    # 参考胎 B

    print("=" * 70)
    print("各胎拟合（12 psi，6 参数简化 MF）")
    for key, t in [("43100_18x6", A), ("43164_20.5x7", B)]:
        print(f"  {key}: 横向 μy峰值(a2)={t['p_lat'][1]:.3f}  Ky刚度(a3)={t['p_lat'][2]:.0f}"
              f" | 纵向 μx峰值(a2)={t['p_long'][1]:.3f}  Kx刚度(a3)={t['p_long'][2]:.0f}")

    # 共同载荷点（两胎都有数据的标称载荷）
    loads = [f for f in NOM_FZ
             if np.sum(_near(A["fz"], np.array([f]))) > 20 and
             np.sum(_near(B["fz"], np.array([f]))) > 20 and
             np.sum(_near(A["fz_d"], np.array([f]))) > 20 and
             np.sum(_near(B["fz_d"], np.array([f]))) > 20]

    print("\n" + "=" * 70)
    print("核心验证：实测纵向比  vs  横向缩放比（在共同载荷点）")
    print(f"  {'Fz(N)':>7} | {'μx比实测':>10} {'μy比(缩放)':>11} {'μ误差%':>8} | "
          f"{'Kx比实测':>10} {'Ky比(缩放)':>11} {'K误差%':>8}")
    for f in loads:
        r_mu_actual = mu(B["p_long"], f) / mu(A["p_long"], f)     # 实测纵向摩擦比
        s_mu = mu(B["p_lat"], f) / mu(A["p_lat"], f)               # 横向摩擦比（预测用）
        r_K_actual = stiffness(B["p_long"], f) / stiffness(A["p_long"], f)
        s_K = stiffness(B["p_lat"], f) / stiffness(A["p_lat"], f)
        e_mu = (s_mu / r_mu_actual - 1) * 100
        e_K = (s_K / r_K_actual - 1) * 100
        print(f"  {f:7.0f} | {r_mu_actual:10.3f} {s_mu:11.3f} {e_mu:8.1f} | "
              f"{r_K_actual:10.3f} {s_K:11.3f} {e_K:8.1f}")

    # 端到端：用 A 推 B 的纵向，对比 B 实测（修正后 similarity_fx：μx继承 + Kx外径比）
    print("\n" + "=" * 70)
    print("端到端（修正后）：用 43100 推 43164 纵向，对比 43164 实测")
    for f in loads:
        mm = _near(B["fz_d"], np.array([f]))
        kappa = B["sl"][mm]; fx_meas = B["fx"][mm]
        fx_pred = similarity_fx(kappa, f, B["p_lat"], A["p_lat"], A["p_long"], C_LAT, C_LONG,
                                R_user=R_B, R_ref=R_A)
        r = r2(fx_meas, fx_pred)
        rmse = np.sqrt(np.mean((fx_pred - fx_meas) ** 2))
        print(f"  Fz={f:7.0f}N  R²={r:.4f}  RMSE={rmse:6.1f}N  (μx实测={mu(B['p_long'],f):.3f} 预测(继承)={mu(A['p_long'],f):.3f})")

    # 反向：用 B 推 A
    print("\n" + "=" * 70)
    print("反向（修正后）：用 43164 推 43100 纵向，对比 43100 实测")
    for f in loads:
        mm = _near(A["fz_d"], np.array([f]))
        kappa = A["sl"][mm]; fx_meas = A["fx"][mm]
        fx_pred = similarity_fx(kappa, f, A["p_lat"], B["p_lat"], B["p_long"], C_LAT, C_LONG,
                                R_user=R_A, R_ref=R_B)
        r = r2(fx_meas, fx_pred)
        rmse = np.sqrt(np.mean((fx_pred - fx_meas) ** 2))
        print(f"  Fz={f:7.0f}N  R²={r:.4f}  RMSE={rmse:6.1f}N")


if __name__ == "__main__":
    main()
