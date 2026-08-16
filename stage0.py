# -*- coding: utf-8 -*-
"""Stage 0 原型：TTC Round 9 轮胎模型拟合 + 纵向相似性缩放。

流程：
  1. 拟合本胎（Hoosier 43075 16x7.5-10 R20）纯侧偏 Fy(α)
  2. 拟合参考胎（Hoosier 43100 18x6-10 R20）纯侧偏 Fy(α)
  3. 拟合参考胎纯纵滑 Fx(κ)（用 drive/brake 数据，SA≈0）
  4. 相似性缩放 → 推导本胎纵向 Fx(κ)
  5. 输出系数 + 拟合图（PNG）
"""
import os
import numpy as np

# 让 matplotlib 用可写目录做字体缓存，避免沙箱问题
os.environ.setdefault("MPLCONFIGDIR", r"D:/Workbuddy/2026-08-16-16-26-49/tyre-toolbox/.mplcache")
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
plt.rcParams["font.sans-serif"] = ["Microsoft YaHei", "SimHei", "Arial Unicode MS"]
plt.rcParams["axes.unicode_minus"] = False

from parse_ttc import load_run
from magic_formula import mf_pure, fit_mf, similarity_fx, mu, stiffness, C_LAT, C_LONG

BASE = r"D:/引用/暑期/暑期延伸"
CORNER = os.path.join(BASE, "RunData_Cornering_ASCII_SI_Round9")
DRIVE = os.path.join(BASE, "RunData_DriveBrake_ASCII_SI_Round9")
OUT = r"D:/Workbuddy/2026-08-16-16-26-49/tyre-toolbox/output"
os.makedirs(OUT, exist_ok=True)


def load_runs(folder, runs):
    import pandas as pd
    frames, meta = [], None
    for r in runs:
        path = os.path.join(folder, f"B2356run{r}.dat")
        if not os.path.exists(path):
            print(f"  [跳过] 缺少 {path}")
            continue
        df, m = load_run(path)
        frames.append(df)
        meta = m
    return pd.concat(frames, ignore_index=True), meta


# 标称载荷（N）：cornering 50-250 lb，drive/brake 50-350 lb
NOMINAL_FZ_C = np.array([222.4, 444.8, 667.2, 889.6, 1112.0])
NOMINAL_FZ_D = np.array([222.4, 667.2, 1112.0, 1556.9])
P12_KPA = 82.7   # 12 psi ≈ 82.7 kPa


def _near_nominal(fz, nominal, tol=60.0):
    d = np.abs(fz[:, None] - nominal[None, :])
    return d.min(axis=1) < tol


def extract_cornering(df, p12=True):
    """提取纯侧偏（camber≈0, 12psi, 标称载荷）的 SA sweep 点。"""
    ia = np.abs(df["IA"].values)
    sa = df["SA"].values
    fy = df["FY"].values
    fz = np.abs(df["FZ"].values)
    v = df["V"].values
    p = df["P"].values
    m = (ia < 0.5) & (np.abs(sa) <= 13.0) & (fz > 100.0) & (v > 15.0)
    if p12:
        m &= np.abs(p - P12_KPA) < 3.0
    m &= _near_nominal(fz, NOMINAL_FZ_C)
    # SAE 约定：正侧偏角 → 负侧向力，故拟合「侧偏力 = -FY」（正 α → 正力）
    return np.radians(sa[m]), -fy[m], fz[m]


def extract_longitudinal(df, p12=True):
    """提取纯纵滑（SA≈0, 12psi, 标称载荷）的 SL sweep 点。"""
    sa = np.abs(df["SA"].values)
    sl = df["SL"].values
    fx = df["FX"].values
    fz = np.abs(df["FZ"].values)
    p = df["P"].values
    m = (sa < 0.5) & (np.abs(sl) <= 0.2) & (fz > 100.0)
    if p12:
        m &= np.abs(p - P12_KPA) < 3.0
    m &= _near_nominal(fz, NOMINAL_FZ_D)
    return sl[m], fx[m], fz[m]


def r2(y_true, y_pred):
    ss_res = np.sum((y_true - y_pred) ** 2)
    ss_tot = np.sum((y_true - np.mean(y_true)) ** 2)
    return 1 - ss_res / ss_tot


def report(name, p, C, x, fz, y):
    pred = mf_pure(x, fz, p, C)
    R2 = r2(y, pred)
    rmse = np.sqrt(np.mean((y - pred) ** 2))
    peak_mu_data = np.max(np.abs(y) / np.clip(fz, 1, None))
    print(f"\n[{name}]   C(固定)={C}")
    print(f"  R² = {R2:.4f}   RMSE = {rmse:.1f} N   样本数 = {len(y)}   数据峰值 μ≈{peak_mu_data:.3f}")
    print(f"  a1={p[0]:.3e}  a2={p[1]:.3f}  a3={p[2]:.0f}  a4={p[3]:.0f}  a7={p[4]:.3e}  a8={p[5]:.3f}")
    for fz0 in (222, 445, 667, 890, 1112):
        print(f"    Fz={fz0:4.0f}N  μ={mu(p, fz0):.3f}  K={stiffness(p, fz0):.0f} N/rad")
    return R2


def plot_curves(x, fz, y, p, C, title, xlabel, ylabel, outname, loads=None, ylim=None):
    loads = loads or [222, 445, 667, 890, 1112]
    plt.figure(figsize=(8, 6))
    for fz0 in loads:
        m = np.abs(fz - fz0) < 60.0
        if m.sum() > 10:
            plt.scatter(x[m], y[m], s=5, alpha=0.30, label=f"数据 Fz={fz0:.0f}N")
        xx = np.linspace(float(x.min()), float(x.max()), 200)
        plt.plot(xx, mf_pure(xx, fz0, p, C), lw=2.0, label=f"拟合 Fz={fz0:.0f}N")
    if ylim:
        plt.ylim(*ylim)
    plt.xlabel(xlabel)
    plt.ylabel(ylabel)
    plt.title(title)
    plt.legend(fontsize=7, ncol=2, loc="lower right")
    plt.grid(alpha=0.3)
    plt.tight_layout()
    path = os.path.join(OUT, outname)
    plt.savefig(path, dpi=110)
    plt.close()
    print(f"  图已保存: {path}")


def main():
    print("=" * 60)
    print("1. 本胎（43075 16x7.5-10 R20）纯侧偏拟合")
    df, m = load_runs(CORNER, [4, 5, 6])   # tire4, 10x7 主 sweep
    sa, fy, fz = extract_cornering(df)
    print(f"  tire={m['tire_name']}  cornering 点: {len(sa)}")
    res_u = fit_mf(sa, fz, fy, C=C_LAT)
    p_lat_user = res_u.x
    report("43075 横向 Fy(α)", p_lat_user, C_LAT, sa, fz, fy)
    plot_curves(sa, fz, fy, p_lat_user, C_LAT, "43075 16x7.5-10 R20  Fy vs SA",
                "侧偏角 α (rad)", "侧向力 Fy (N)", "fy_user.png")

    print("\n" + "=" * 60)
    print("2. 参考胎（43100 18x6-10 R20）纯侧偏拟合")
    df, m = load_runs(CORNER, [31, 32])    # tire8, 10x7 主 sweep
    sa, fy, fz = extract_cornering(df)
    print(f"  tire={m['tire_name']}  cornering 点: {len(sa)}")
    res_r = fit_mf(sa, fz, fy, C=C_LAT)
    p_lat_ref = res_r.x
    report("43100 横向 Fy(α)", p_lat_ref, C_LAT, sa, fz, fy)

    print("\n" + "=" * 60)
    print("3. 参考胎（43100）纯纵滑拟合（drive/brake, SA≈0）")
    df, m = load_runs(DRIVE, [72, 73])     # tire10, 10x7 slip-ratio sweep
    sl, fx, fz = extract_longitudinal(df)
    print(f"  tire={m['tire_name']}  longitudinal 点: {len(sl)}")
    res_x = fit_mf(sl, fz, fx, C=C_LONG)
    p_long_ref = res_x.x
    report("43100 纵向 Fx(κ)", p_long_ref, C_LONG, sl, fz, fx)
    plot_curves(sl, fz, fx, p_long_ref, C_LONG, "43100 18x6-10 R20  Fx vs SL",
                "滑移率 SL (-)", "纵向力 Fx (N)", "fx_ref.png", loads=[222, 667, 1112, 1557])

    print("\n" + "=" * 60)
    print("4. 相似性缩放 → 本胎纵向 Fx(κ)")
    loads_u = [222, 445, 667, 890, 1112]
    sl_range = np.linspace(-0.16, 0.16, 200)
    plt.figure(figsize=(8, 6))
    for fz0 in loads_u:
        fx_scaled = similarity_fx(sl_range, fz0, p_lat_user, p_lat_ref, p_long_ref)
        plt.plot(sl_range, fx_scaled, lw=2.0, label=f"Fz={fz0:.0f}N")
    plt.xlabel("滑移率 SL (-)")
    plt.ylabel("纵向力 Fx (N)")
    plt.title("43075 16x7.5-10 R20  Fx vs SL（相似性缩放推导）")
    plt.legend(fontsize=8)
    plt.grid(alpha=0.3)
    plt.tight_layout()
    path = os.path.join(OUT, "fx_user_scaled.png")
    plt.savefig(path, dpi=110)
    plt.close()
    print(f"  图已保存: {path}")

    print("\n  本胎纵向峰值摩擦系数（推导）:")
    for fz0 in loads_u:
        mu_x = mu(p_long_ref, fz0) * (mu(p_lat_user, fz0) / mu(p_lat_ref, fz0))
        print(f"    Fz={fz0:4.0f}N  μx≈{mu_x:.3f}")

    import json
    coeff = {
        "user_lateral": {
            "tire": "Hoosier 43075 16.0x7.5-10 R20",
            "model": "Simplified Pacejka (C=1.3, 6 params)",
            "params": {"a1": p_lat_user[0], "a2": float(p_lat_user[1]),
                       "a3": float(p_lat_user[2]), "a4": float(p_lat_user[3]),
                       "a7": p_lat_user[4], "a8": float(p_lat_user[5])},
            "mu_at_Fz": {str(fz0): float(mu(p_lat_user, fz0)) for fz0 in loads_u},
            "K_at_Fz": {str(fz0): float(stiffness(p_lat_user, fz0)) for fz0 in loads_u},
        },
        "ref_lateral": {
            "tire": "Hoosier 43100 18.0x6.0-10 R20",
            "model": "Simplified Pacejka (C=1.3, 6 params)",
            "params": {"a1": p_lat_ref[0], "a2": float(p_lat_ref[1]),
                       "a3": float(p_lat_ref[2]), "a4": float(p_lat_ref[3]),
                       "a7": p_lat_ref[4], "a8": float(p_lat_ref[5])},
        },
        "ref_longitudinal": {
            "tire": "Hoosier 43100 18.0x6.0-10 R20",
            "model": "Simplified Pacejka (C=1.65, 6 params)",
            "params": {"a1": p_long_ref[0], "a2": float(p_long_ref[1]),
                       "a3": float(p_long_ref[2]), "a4": float(p_long_ref[3]),
                       "a7": p_long_ref[4], "a8": float(p_long_ref[5])},
        },
        "user_longitudinal_derived": {
            "tire": "Hoosier 43075 16.0x5-10 R20 (DERIVED via similarity)",
            "method": "Pacejka similarity scaling from reference tire",
            "mu_x_at_Fz": {str(fz0): float(mu(p_long_ref, fz0) * mu(p_lat_user, fz0) / mu(p_lat_ref, fz0))
                           for fz0 in loads_u},
            "note": "Reference tire 43100 same compound R20. Assumes anisotropic ratio similar.",
        },
    }
    json_path = os.path.join(OUT, "coefficients.json")
    with open(json_path, "w", encoding="utf-8") as f:
        json.dump(coeff, f, ensure_ascii=False, indent=2)
    print(f"  系数已保存: {json_path}")

    print("\n完成。输出目录:", OUT)


if __name__ == "__main__":
    main()
