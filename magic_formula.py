# -*- coding: utf-8 -*-
"""Magic Formula（简化 Pacejka 纯工况）+ 相似性缩放。

简化 Pacejka 纯工况（纯侧偏 Fy 或纯纵滑 Fx）：
    y = D * sin[ C * arctan{ B*x - E * (B*x - arctan(B*x)) } ]

载荷相关（Fz 取正值，单位 N）：
    D   = a1*Fz^2 + a2*Fz          峰值因子（μ = D/Fz）
    BCD = a3 * sin(2*arctan(Fz/a4))  刚度（侧偏刚度或纵滑刚度）
    B   = BCD / (C*D)
    E   = a7*Fz + a8                 曲率因子（线性）

C 作为固定常数传入（横向 ~1.3，纵向 ~1.65），避免 C/E 耦合退化。
参数向量 p = [a1, a2, a3, a4, a7, a8]
"""
import numpy as np

C_LAT = 1.3     # 纯侧偏形状因子
C_LONG = 1.65   # 纯纵滑形状因子


def mf_pure(x, Fz, p, C=C_LAT):
    """纯工况 MF。x = 侧偏角 α(rad) 或 滑移率 κ(-)；Fz 垂向载荷(N，正值)。"""
    a1, a2, a3, a4, a7, a8 = p
    Fz = np.abs(np.asarray(Fz, dtype=float))
    D = a1 * Fz ** 2 + a2 * Fz
    BCD = a3 * np.sin(2.0 * np.arctan(Fz / a4))
    B = BCD / (C * D + 1e-12)
    E = a7 * Fz + a8
    Bx = B * x
    return D * np.sin(C * np.arctan(Bx - E * (Bx - np.arctan(Bx))))


def mu(p, Fz):
    """峰值摩擦系数 μ = D/Fz。"""
    a1, a2, _, _, _, _ = p
    Fz = np.abs(np.asarray(Fz, dtype=float))
    return a1 * Fz + a2


def stiffness(p, Fz):
    """刚度 K = BCD。"""
    _, _, a3, a4, _, _ = p
    Fz = np.abs(np.asarray(Fz, dtype=float))
    return a3 * np.sin(2.0 * np.arctan(Fz / a4))


# 初始猜测：μ≈2.2（Calspan 砂纸带峰值摩擦高），刚度 ~3e4 N/rad，E≈-0.1
P0 = [-1e-5, 2.2, 3e4, 1000.0, 0.0, -0.1]

# 参数边界（6 个参数）
BOUNDS = ([-1e-3, 0.5, 1e3, 100.0, -1e-3, -2.0],
          [1e-3, 3.0, 5e5, 5000.0, 1e-3, 2.0])


def fit_mf(x, Fz, y, C=C_LAT, p0=None, bounds=None, verbose=0):
    """用 scipy least_squares 联合拟合 MF 参数（跨多个载荷）。"""
    from scipy.optimize import least_squares
    p0 = P0 if p0 is None else p0
    bounds = BOUNDS if bounds is None else bounds

    def residual(p):
        return mf_pure(x, Fz, p, C) - y

    res = least_squares(residual, p0, bounds=bounds, method="trf",
                        loss="linear", x_scale="jac", verbose=verbose)
    return res


def similarity_fx(kappa, Fz, p_lat_user, p_lat_ref, p_long_ref, C_lat=C_LAT,
                  C_long=C_LONG, R_user=None, R_ref=None):
    """相似性缩放：由参考胎纵向模型推导目标胎纵向 Fx。

    修正版（经双参考胎 43100↔43164 交叉验证，见 stage_verify.py / 纵向推导验证报告.md）：
      - μx 直接继承参考胎（同配方纵向摩擦跨尺寸几乎不变，误差 ~1%）
      - Kx 用外径比缩放（Kx ∝ 接地印迹长度 ∝ 外径 R）
      - 形状 C_long、曲率 E 沿用参考胎

    旧逻辑（用横向摩擦比 s_mu、横向刚度比 s_K 缩放纵向）已弃用：经验证 μx 低估 5~7%、
    Kx 误差 −11%~+32%（侧偏刚度受宽度主导、纵滑刚度受半径主导，两者缩放比不相关）。

    参数：
      R_user / R_ref : 目标胎 / 参考胎外径（同单位即可，仅用比值）。未提供则退化为直接继承。
      p_lat_user / p_lat_ref : 保留参数以兼容旧调用，修正后不再参与纵向缩放。
    """
    Fz = np.abs(np.asarray(Fz, dtype=float))

    mu_ref_x = mu(p_long_ref, Fz)                      # μx 直接继承参考胎
    Kx_ref = stiffness(p_long_ref, Fz)
    _, _, _, _, a7x, a8x = p_long_ref
    Ex = a7x * Fz + a8x

    r_ratio = (R_user / R_ref) if (R_user and R_ref) else 1.0   # 外径比

    D_user = mu_ref_x * Fz                              # D = μx · Fz
    Kx_user = Kx_ref * r_ratio                          # Kx = Kx_ref · (R_user/R_ref)
    B_user = Kx_user / (C_long * D_user + 1e-12)

    Bk = B_user * kappa
    return D_user * np.sin(C_long * np.arctan(Bk - Ex * (Bk - np.arctan(Bk))))


# ---------------------------------------------------------------- 压力依赖
P0_KPA = 82.7  # 参考压力 12 psi


def mf_pure_p(x, Fz, P, p, C=C_LAT):
    """带压力依赖的纯工况 MF。p = [a1,a2,a3,a4,a7,a8,kmu,kK]。

    dpi = (P - P0)/P0
    μ  = (a1·Fz + a2)·(1 + kmu·dpi)     峰值摩擦压力敏感
    BCD = a3·sin(2·arctan(Fz/a4))·(1 + kK·dpi)  刚度压力敏感
    """
    a1, a2, a3, a4, a7, a8, kmu, kK = p
    Fz = np.abs(np.asarray(Fz, dtype=float))
    P = np.abs(np.asarray(P, dtype=float))
    dpi = (P - P0_KPA) / P0_KPA
    D = (a1 * Fz ** 2 + a2 * Fz) * (1 + kmu * dpi)
    BCD = a3 * np.sin(2.0 * np.arctan(Fz / a4)) * (1 + kK * dpi)
    B = BCD / (C * D + 1e-12)
    E = a7 * Fz + a8
    Bx = B * x
    return D * np.sin(C * np.arctan(Bx - E * (Bx - np.arctan(Bx))))


P0_P = [-1e-5, 2.2, 3e4, 1000.0, 0.0, -0.1, 0.0, 0.0]
BOUNDS_P = ([-1e-3, 0.5, 1e3, 100.0, -1e-3, -2.0, -0.6, -0.6],
            [1e-3, 3.0, 5e5, 5000.0, 1e-3, 2.0, 0.6, 0.6])


def fit_mf_p(x, Fz, P, y, C=C_LAT, p0=None, bounds=None, verbose=0):
    from scipy.optimize import least_squares
    p0 = P0_P if p0 is None else p0
    bounds = BOUNDS_P if bounds is None else bounds

    def residual(p):
        return mf_pure_p(x, Fz, P, p, C) - y

    return least_squares(residual, p0, bounds=bounds, method="trf",
                         loss="linear", x_scale="jac", verbose=verbose)


# ---------------------------------------------------------------- 回正力矩 Mz
def trail(alpha, pt):
    """气胎拖距 t(α) = t0·cos[Ct·arctan(Bt·α − Et·(Bt·α − arctan(Bt·α)))]"""
    t0, Ct, Bt, Et = pt
    a = np.asarray(alpha, dtype=float)
    Ba = Bt * a
    return t0 * np.cos(Ct * np.arctan(Ba - Et * (Ba - np.arctan(Ba))))


def aligning_moment(alpha, Fz, p_fy, pt, C=C_LAT):
    """Mz = Fy'·t(α)，其中 Fy' 为侧偏力（正 α → 正力）。"""
    fy = mf_pure(alpha, Fz, p_fy, C)
    return fy * trail(alpha, pt)


def fit_trail(alpha, Fz, mz, p_fy, C=C_LAT):
    """由 Mz 数据拟合气胎拖距参数 pt=[t0,Ct,Bt,Et]。"""
    from scipy.optimize import least_squares
    fy = mf_pure(alpha, Fz, p_fy, C)

    def residual(pt):
        return fy * trail(alpha, pt) - mz

    pt0 = [0.02, 1.2, 6.0, 0.0]
    return least_squares(residual, pt0,
                         bounds=([0.001, 0.1, 0.5, -2.0], [0.15, 2.0, 60.0, 2.0]),
                         method="trf", x_scale="jac").x


def fit_mx_coeff(alpha, Fz, mx, p_fy, C=C_LAT):
    """Mx ≈ c·Fy'，线性最小二乘求 c。"""
    fy = mf_pure(alpha, Fz, p_fy, C)
    return float(np.sum(fy * mx) / (np.sum(fy * fy) + 1e-12))


# ---------------------------------------------------------------- 联合滑移
def g_cos(x, pg):
    """联合滑移衰减函数 G = cos[C·arctan(B·x − E·(B·x − arctan(B·x)))]。

    x = 侧偏角（用于 Gxα）或 滑移率（用于 Gyκ）。
    """
    C, B, E = pg
    x = np.asarray(x, dtype=float)
    Bx = B * x
    return np.cos(C * np.arctan(Bx - E * (Bx - np.arctan(Bx))))


def fit_g(x, g_meas, p0=None):
    """拟合 G 衰减函数参数 pg=[C,B,E]。"""
    from scipy.optimize import least_squares

    def residual(pg):
        return g_cos(x, pg) - g_meas

    p0 = [1.0, 12.0, 0.0] if p0 is None else p0
    return least_squares(residual, p0,
                         bounds=([0.1, 0.5, -2.0], [2.0, 100.0, 2.0]),
                         method="trf", x_scale="jac").x
