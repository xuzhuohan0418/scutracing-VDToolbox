# -*- coding: utf-8 -*-
"""导出 MF 6.1（Pacejka 2002, FITTYP=61）格式 .tir 文件。

将简化 Pacejka 参数（C + [a1,a2,a3,a4,a7,a8]）映射到 MF 6.1 系数（γ=0，无联合滑移）：

简化模型：
    y = D·sin[C·arctan(B·x − E·(B·x − arctan(B·x)))]
    D = a1·Fz² + a2·Fz           μ = D/Fz = a1·Fz + a2
    BCD = a3·sin(2·arctan(Fz/a4))
    E = a7·Fz + a8

MF 6.1 横向（γ=0, dfz=(Fz−Fz0)/Fz0）：
    Cy = PCY1                     → PCY1 = C
    μy = PDY1 + PDY2·dfz          → PDY2 = a1·Fz0, PDY1 = a2 + a1·Fz0
    Kyα = PKY1·Fz0·sin(2·arctan(Fz/(PKY2·Fz0)))  → PKY1 = a3/Fz0, PKY2 = a4/Fz0
    Ey = PEY1 + PEY2·dfz          → PEY2 = a7·Fz0, PEY1 = a8 + a7·Fz0
"""
import json
import os
import numpy as np

from magic_formula import (mf_pure, fit_mf, similarity_fx, C_LAT, C_LONG)

FZ0 = 1000.0          # 标称载荷 N
NOMPRES = 82737.0     # 12 psi -> Pa
OUT = r"D:/Workbuddy/2026-08-16-16-26-49/tyre-toolbox/output"


def map_lateral(p, C):
    a1, a2, a3, a4, a7, a8 = p
    return {
        "PCY1": C, "PDY1": a2 + a1 * FZ0, "PDY2": a1 * FZ0, "PDY3": 0.0,
        "PEY1": a8 + a7 * FZ0, "PEY2": a7 * FZ0, "PEY3": 0.0, "PEY4": 0.0, "PEY5": 0.0,
        "PKY1": a3 / FZ0, "PKY2": a4 / FZ0, "PKY3": 0.0, "PKY4": 0.0, "PKY5": 0.0,
        "PKY6": 0.0, "PKY7": 0.0,
        "PHY1": 0.0, "PHY2": 0.0, "PHY3": 0.0,
        "PVY1": 0.0, "PVY2": 0.0, "PVY3": 0.0, "PVY4": 0.0,
        "RBY1": 5.0, "RBY2": 2.0, "RBY3": 0.02, "RBY4": 0.0,
        "RCY1": 1.0, "REY1": -0.1, "REY2": 0.1, "RHY1": 0.0, "RHY2": 0.0,
        "RVY1": 0.0, "RVY2": 0.0, "RVY3": 0.0, "RVY4": 0.0, "RVY5": 0.0, "RVY6": 0.0,
        "PPY1": 0.0, "PPY2": 0.0, "PPY3": 0.0, "PPY4": 0.0, "PPY5": 0.0,
    }


def map_longitudinal(p, C):
    a1, a2, a3, a4, a7, a8 = p
    return {
        "PCX1": C, "PDX1": a2 + a1 * FZ0, "PDX2": a1 * FZ0, "PDX3": 0.0,
        "PEX1": a8 + a7 * FZ0, "PEX2": a7 * FZ0, "PEX3": 0.0, "PEX4": 0.0,
        "PKX1": a3 / FZ0, "PKX2": a4 / FZ0, "PKX3": 0.0,
        "PHX1": 0.0, "PHX2": 0.0, "PVX1": 0.0, "PVX2": 0.0,
        "PPX1": 0.0, "PPX2": 0.0, "PPX3": 0.0, "PPX4": 0.0,
        "RBX1": 5.0, "RBX2": 5.0, "RBX3": 0.0, "RCX1": 1.0,
        "REX1": -1.0, "REX2": -0.1, "RHX1": 0.0,
    }


def derive_longitudinal_params(p_lat_user, p_lat_ref, p_long_ref, R_user=None, R_ref=None):
    """对相似性缩放结果采样并重拟合为简化 MF，得到本胎纵向参数。

    R_user/R_ref 传入目标胎/参考胎外径（同单位），用于 Kx 的外径比缩放（见 similarity_fx）。
    """
    fz_list = [222.4, 444.8, 667.2, 889.6, 1112.0]
    kappa = np.linspace(-0.16, 0.16, 200)
    K, F, X = [], [], []
    for fz0 in fz_list:
        fx = similarity_fx(kappa, fz0, p_lat_user, p_lat_ref, p_long_ref,
                           R_user=R_user, R_ref=R_ref)
        K.append(kappa); F.append(np.full_like(kappa, fz0)); X.append(fx)
    ka = np.concatenate(K); fz = np.concatenate(F); fx = np.concatenate(X)
    res = fit_mf(ka, fz, fx, C=C_LONG)
    return res.x


def mf61_fy(alpha, Fz, c, fz0=FZ0):
    """MF 6.1 纯侧偏求值（γ=0），用于验证映射。"""
    Fz = np.abs(np.asarray(Fz, dtype=float))
    dfz = (Fz - fz0) / fz0
    Cy = c["PCY1"]
    Dy = (c["PDY1"] + c["PDY2"] * dfz) * Fz
    Kya = c["PKY1"] * fz0 * np.sin(2 * np.arctan(Fz / (c["PKY2"] * fz0)))
    By = Kya / (Cy * Dy + 1e-12)
    Ey = c["PEY1"] + c["PEY2"] * dfz
    a = alpha
    return Dy * np.sin(Cy * np.arctan(By * a - Ey * (By * a - np.arctan(By * a))))


def mf61_fx(kappa, Fz, c, fz0=FZ0):
    Fz = np.abs(np.asarray(Fz, dtype=float))
    dfz = (Fz - fz0) / fz0
    Cx = c["PCX1"]
    Dx = (c["PDX1"] + c["PDX2"] * dfz) * Fz
    Kx = c["PKX1"] * fz0 * np.sin(2 * np.arctan(Fz / (c["PKX2"] * fz0)))
    Bx = Kx / (Cx * Dx + 1e-12)
    Ex = c["PEX1"] + c["PEX2"] * dfz
    k = kappa
    return Dx * np.sin(Cx * np.arctan(Bx * k - Ex * (Bx * k - np.arctan(Bx * k))))


def _fmt(v):
    s = f"{v:.6g}"
    return s


def write_tir(path, lat, lon, header_comment="", align=None, over=None, qsy1=0.0):
    L = []
    A = L.append
    A("[MDI_HEADER]")
    A(f"FILE_TYPE                    = 'tir'")
    A(f"FILE_VERSION                 = 3")
    A(f"FILE_FORMAT                  = 'ASCII'")
    if header_comment:
        A(f"$ {header_comment}")
    A("[UNITS]")
    A("LENGTH                       = 'meter'")
    A("FORCE                        = 'newton'")
    A("ANGLE                        = 'radians'")
    A("MASS                         = 'kg'")
    A("TIME                         = 'second'")
    A("[MODEL]")
    A("FITTYP                       = 61")
    A("TYRESIDE                     = 'LEFT'")
    A("LONGVL                       = 10")
    A("VXLOW                        = 1")
    A("[DIMENSION]")
    A(f"UNLOADED_RADIUS              = {_fmt(0.2032)}")
    A(f"WIDTH                        = {_fmt(0.1905)}")
    A(f"RIM_RADIUS                   = {_fmt(0.1270)}")
    A(f"RIM_WIDTH                    = {_fmt(0.1778)}")
    A("[OPERATING_CONDITIONS]")
    A(f"NOMPRES                      = {_fmt(NOMPRES)}")
    A("[INERTIA]")
    A("[VERTICAL]")
    A(f"FNOMIN                       = {_fmt(FZ0)}")
    A("[STRUCTURAL]")
    A("[CONTACT_PATCH]")
    A("[INFLATION_PRESSURE_RANGE]")
    A("[VERTICAL_FORCE_RANGE]")
    A("[LONG_SLIP_RANGE]")
    A("[SLIP_ANGLE_RANGE]")
    A("[INCLINATION_ANGLE_RANGE]")
    A("[SCALING_COEFFICIENTS]")
    for name in ["LFZO", "LCX", "LMUX", "LEX", "LKX", "LHX", "LVX",
                 "LCY", "LMUY", "LEY", "LKY", "LHY", "LVY", "LTR", "LRES",
                 "LXAL", "LYKA", "LVYKA", "LS", "LKYC", "LKZC", "LVMX",
                 "LMX", "LMY", "LMP"]:
        A(f"{name:<28} = 1")
    A("[LONGITUDINAL_COEFFICIENTS]")
    for k, v in lon.items():
        A(f"{k:<28} = {_fmt(v)}")
    A("[OVERTURNING_COEFFICIENTS]")
    _over = over or {}
    for name in ["QSX1", "QSX2", "QSX3", "QSX4", "QSX5", "QSX6", "QSX7",
                 "QSX8", "QSX9", "QSX10", "QSX11", "QSX12", "QSX13",
                 "QSX14", "PPMX1"]:
        A(f"{name:<28} = {_fmt(_over.get(name, 0.0))}")
    A("[LATERAL_COEFFICIENTS]")
    for k, v in lat.items():
        A(f"{k:<28} = {_fmt(v)}")
    A("[ROLLING_COEFFICIENTS]")
    for name in ["QSY1", "QSY2", "QSY3", "QSY4", "QSY5", "QSY6", "QSY7", "QSY8"]:
        A(f"{name:<28} = {_fmt(qsy1 if name == 'QSY1' else 0.0)}")
    A("[ALIGNING_COEFFICIENTS]")
    _align = align or {}
    for name in ["QBZ1", "QBZ2", "QBZ3", "QBZ4", "QBZ5", "QBZ9", "QBZ10",
                 "QCZ1", "QDZ1", "QDZ2", "QDZ3", "QDZ4", "QDZ6", "QDZ7",
                 "QDZ8", "QDZ9", "QDZ10", "QDZ11", "QEZ1", "QEZ2", "QEZ3",
                 "QEZ4", "QEZ5", "QHZ1", "QHZ2", "QHZ3", "QHZ4", "PPZ1",
                 "PPZ2", "SSZ1", "SSZ2", "SSZ3", "SSZ4"]:
        A(f"{name:<28} = {_fmt(_align.get(name, 0.0))}")
    A("[TURNSLIP_COEFFICIENTS]")
    for name in ["PDXP1", "PDXP2", "PDXP3", "PKYP1", "PDYP1", "PDYP2",
                 "PDYP3", "PDYP4", "PHYP1", "PHYP2", "PHYP3", "PHYP4",
                 "PECP1", "PECP2", "QDTP1", "QCRP1", "QCRP2", "QBRP1", "QDRP1"]:
        A(f"{name:<28} = 0")
    with open(path, "w", encoding="ascii") as f:
        f.write("\n".join(L) + "\n")
    return path


def main():
    with open(os.path.join(OUT, "coefficients.json"), encoding="utf-8") as f:
        cf = json.load(f)

    p_lat_user = [cf["user_lateral"]["params"][k] for k in ("a1", "a2", "a3", "a4", "a7", "a8")]
    p_lat_ref = [cf["ref_lateral"]["params"][k] for k in ("a1", "a2", "a3", "a4", "a7", "a8")]
    p_long_ref = [cf["ref_longitudinal"]["params"][k] for k in ("a1", "a2", "a3", "a4", "a7", "a8")]

    print("重拟合本胎纵向（相似性缩放结果）...")
    p_long_user = derive_longitudinal_params(p_lat_user, p_lat_ref, p_long_ref)
    print(f"  本胎纵向简化参数: a1={p_long_user[0]:.3e} a2={p_long_user[1]:.3f} "
          f"a3={p_long_user[2]:.0f} a4={p_long_user[3]:.0f} E8={p_long_user[5]:.3f}")

    lat = map_lateral(p_lat_user, C_LAT)
    lon = map_longitudinal(p_long_user, C_LONG)

    path = os.path.join(OUT, "43075_R20_fit.tir")
    write_tir(path, lat, lon, header_comment="Hoosier 43075 16.0x7.5-10 R20, fit at 12psi, FNOMIN=1000N")
    print(f"已导出: {path}")

    # ---- 自检：MF 6.1 反算 vs 简化模型 ----
    alpha = np.linspace(-0.21, 0.21, 50)
    kappa = np.linspace(-0.16, 0.16, 50)
    max_err_fy = 0.0
    max_err_fx = 0.0
    for fz0 in (222.4, 667.2, 1112.0):
        fy1 = mf61_fy(alpha, fz0, lat)
        fy0 = mf_pure(alpha, fz0, p_lat_user, C_LAT)
        max_err_fy = max(max_err_fy, float(np.max(np.abs(fy1 - fy0))))
        fx1 = mf61_fx(kappa, fz0, lon)
        fx0 = mf_pure(kappa, fz0, p_long_user, C_LONG)
        max_err_fx = max(max_err_fx, float(np.max(np.abs(fx1 - fx0))))
    print(f"\n[自检] MF6.1 与简化模型最大偏差: Fy={max_err_fy:.2e} N, Fx={max_err_fx:.2e} N")
    print(f"[自检] 横向 PDY1={lat['PDY1']:.3f} PKY1={lat['PKY1']:.3f} | "
          f"纵向 PDX1={lon['PDX1']:.3f} PKX1={lon['PKX1']:.3f}")
    if max_err_fy < 1.0 and max_err_fx < 1.0:
        print("[自检] ✅ 映射正确")
    else:
        print("[自检] ❌ 映射存在偏差，请检查")


RO = 0.2032  # 未加载半径 m（16 寸外径）


def map_lateral_p(p, C):
    """8 参数（含压力 kmu,kK）→ MF6.1 横向系数。"""
    a1, a2, a3, a4, a7, a8, kmu, kK = p
    d = map_lateral([a1, a2, a3, a4, a7, a8], C)
    d["PPY1"] = kK    # 刚度压力敏感
    d["PPY3"] = kmu   # 峰值摩擦压力敏感
    return d


def map_longitudinal_p(p, C):
    a1, a2, a3, a4, a7, a8, kmu, kK = p
    d = map_longitudinal([a1, a2, a3, a4, a7, a8], C)
    d["PPX1"] = kK
    d["PPX3"] = kmu
    return d


def map_aligning(pt, Ro=RO):
    """气胎拖距 pt=[t0,Ct,Bt,Et] → MF6.1 回正力矩系数。"""
    t0, Ct, Bt, Et = pt
    return {
        "QBZ1": Bt, "QBZ2": 0.0, "QBZ3": 0.0, "QBZ4": 0.0, "QBZ5": 0.0,
        "QBZ9": 0.0, "QBZ10": 0.0,
        "QCZ1": Ct,
        "QDZ1": t0 / Ro, "QDZ2": 0.0, "QDZ3": 0.0, "QDZ4": 0.0, "QDZ6": 0.0,
        "QDZ7": 0.0, "QDZ8": 0.0, "QDZ9": 0.0, "QDZ10": 0.0, "QDZ11": 0.0,
        "QEZ1": Et, "QEZ2": 0.0, "QEZ3": 0.0, "QEZ4": 0.0, "QEZ5": 0.0,
        "QHZ1": 0.0, "QHZ2": 0.0, "QHZ3": 0.0, "QHZ4": 0.0,
        "PPZ1": 0.0, "PPZ2": 0.0, "SSZ1": 0.0, "SSZ2": 0.0, "SSZ3": 0.0, "SSZ4": 0.0,
    }


def map_overturning(c, Ro=RO):
    """Mx = c·Fy'（Fy'=-FY）→ MF6.1 翻倾力矩系数。QSX3 = -c/Ro。"""
    return {
        "QSX1": 0.0, "QSX2": 0.0, "QSX3": -c / Ro, "QSX4": 0.0, "QSX5": 0.0,
        "QSX6": 0.0, "QSX7": 0.0, "QSX8": 0.0, "QSX9": 0.0, "QSX10": 0.0,
        "QSX11": 0.0, "QSX12": 0.0, "QSX13": 0.0, "QSX14": 0.0, "PPMX1": 0.0,
    }


if __name__ == "__main__":
    main()
