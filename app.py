# -*- coding: utf-8 -*-
"""轮胎工具箱后端（FastAPI）。

接口：
  POST /api/fit_lateral      上传 cornering .dat → 拟合纯侧偏 Fy(α)（含压力依赖）
  POST /api/fit_longitudinal 上传 drive/brake .dat → 拟合纯纵滑 Fx(κ)（含压力依赖）
  POST /api/derive           给定本胎横向参数 → 相似性缩放推导纵向 + 导出 .tir
  GET  /                     返回前端页面

压力依赖：数据中 P 通道（kPa）覆盖 8/10/12/14 psi 时，用 mf_pure_p（8 参数，
含 kmu/kK）联合拟合，返回压力系数 + 按「压力 × 载荷」分组的曲线。
"""
import os
import io
import json
import re
import numpy as np
import pandas as pd
from fastapi import FastAPI, UploadFile, File, Body
from fastapi.responses import JSONResponse, HTMLResponse
from fastapi.staticfiles import StaticFiles

from magic_formula import (mf_pure, mf_pure_p, fit_mf, fit_mf_p, similarity_fx,
                           fit_trail, fit_mx_coeff, aligning_moment,
                           C_LAT, C_LONG, mu, stiffness, P0_KPA)
from export_tir import (map_lateral, map_lateral_p, map_longitudinal, map_longitudinal_p,
                        map_aligning, map_overturning, derive_longitudinal_params, write_tir)

app = FastAPI(title="轮胎工具箱")

HERE = os.path.dirname(os.path.abspath(__file__))
# 本地静态资源（ECharts），避免外网 CDN 被墙
app.mount("/static", StaticFiles(directory=os.path.join(HERE, "static")), name="static")

NOMINAL_FZ_C = np.array([222.4, 444.8, 667.2, 889.6, 1112.0])
NOMINAL_FZ_D = np.array([222.4, 667.2, 1112.0, 1556.9])
KPA_PER_PSI = 6.89476

# 外径（英寸）— 用于纵向相似性缩放的 Kx 外径比缩放（见 similarity_fx）
# 本胎 43075 16.0x7.5-10 → 外径 16.0；参考胎 43100 18.0x6.0-10 → 外径 18.0
R_USER = 16.0
R_REF = 18.0

# 内置参考胎（43100 18x6-10 R20，同配方 R20）拟合参数
with open(os.path.join(HERE, "output", "coefficients.json"), encoding="utf-8") as f:
    _CF = json.load(f)


def _get(key):
    return [_CF[key]["params"][k] for k in ("a1", "a2", "a3", "a4", "a7", "a8")]


def _get_p(key):
    """读 8 参数（含 kmu/kK）。"""
    return [_CF[key]["params"][k] for k in ("a1", "a2", "a3", "a4", "a7", "a8", "kmu", "kK")]


REF_LAT = _get("ref_lateral")
REF_LONG = _get("ref_longitudinal")
REF_LONG_P = _get_p("ref_longitudinal_p")          # 8 参数（含纵向压力系数）
COMBINED = _CF.get("combined", {"p_gx": [1, 12, 0], "p_gy": [1, 12, 0]})  # 联合滑移 G


def _parse_dat_bytes(data: bytes):
    text = data.decode("utf-8", errors="replace")
    lines = text.splitlines()
    header = lines[0].strip() if lines else ""
    channels = lines[1].strip().split("\t") if len(lines) > 1 else []
    body = "\n".join(lines[3:]) if len(lines) > 3 else ""
    meta = {}
    m = re.search(r"Tire_Name=([^;]+)", header)
    meta["tire_name"] = m.group(1).strip() if m else "unknown"
    if body.strip():
        df = pd.read_csv(io.StringIO(body), sep="\t", header=None, names=channels)
        df = df.dropna(how="all")
    else:
        df = pd.DataFrame(columns=channels)
    return df, meta


def _near_nominal(fz, nominal, tol=60.0):
    d = np.abs(fz[:, None] - nominal[None, :])
    return d.min(axis=1) < tol


def _pressure_groups(p, tol_kpa=4.0):
    """把压力值（kPa）聚类成离散平台，返回 (每个点的平台索引, 各平台代表压力kPa)。

    TTC 数据中胎压是离散平台（8/10/12/14 psi），按 round 到整数 kPa 后合并相邻平台。
    """
    p = np.asarray(p, dtype=float)
    vals = np.sort(np.unique(np.round(p)))
    centers = []
    for v in vals:
        if not centers or v - centers[-1] > tol_kpa:
            centers.append(float(v))
        else:
            centers[-1] = (centers[-1] + float(v)) / 2.0
    centers = np.array(sorted(centers))
    idx = np.abs(p[:, None] - centers[None, :]).argmin(axis=1)
    rep = np.array([np.median(p[idx == i]) for i in range(len(centers))])
    return idx, rep


def _extract_cornering(df):
    """提取纯侧偏（camber≈0）SA sweep 点，含压力通道。返回 (SA, FY', FZ, P)。"""
    ia = np.abs(df["IA"].values)
    sa = df["SA"].values
    fy = df["FY"].values
    fz = np.abs(df["FZ"].values)
    v = df["V"].values
    p = df["P"].values
    m = (ia < 0.5) & (np.abs(sa) <= 13.0) & (fz > 100.0) & (v > 15.0)
    m &= (p > 50.0) & (p < 105.0)   # 覆盖 8/10/12/14 psi
    m &= _near_nominal(fz, NOMINAL_FZ_C)
    return np.radians(sa[m]), -fy[m], fz[m], p[m]  # 翻转 FY（SAE 约定）


def _extract_longitudinal(df):
    """提取纯纵滑（SA≈0）SL sweep 点，含压力通道。返回 (SL, FX, FZ, P)。"""
    sa = np.abs(df["SA"].values)
    sl = df["SL"].values
    fx = df["FX"].values
    fz = np.abs(df["FZ"].values)
    p = df["P"].values
    m = (sa < 0.5) & (np.abs(sl) <= 0.2) & (fz > 100.0)
    m &= (p > 50.0) & (p < 105.0)
    m &= _near_nominal(fz, NOMINAL_FZ_D)
    return sl[m], fx[m], fz[m], p[m]


def _extract_moments(df):
    """提取 Mz/Mx 拟合数据（12 psi，camber≈0）。返回 (SA, FY', FZ, MZ, MX)。"""
    ia = np.abs(df["IA"].values)
    sa = df["SA"].values
    fy = df["FY"].values
    fz = np.abs(df["FZ"].values)
    v = df["V"].values
    p = df["P"].values
    mz = df["MZ"].values
    mx = df["MX"].values
    m = (ia < 0.5) & (np.abs(sa) <= 13.0) & (fz > 100.0) & (v > 15.0)
    m &= np.abs(p - P0_KPA) < 3.0      # Mz/Mx 在 12 psi 拟合
    m &= _near_nominal(fz, NOMINAL_FZ_C)
    return np.radians(sa[m]), -fy[m], fz[m], mz[m], mx[m]


def _moment_curves(sa, fz, mz, mx, p_lat6, pt, c_mx, loads):
    """按载荷分组生成 Mz/Mx 散点 + 拟合曲线（12 psi，多载荷视图）。"""
    mz_curves, mx_curves = [], []
    for fz0 in loads:
        mm = np.abs(fz - fz0) < 60.0
        if mm.sum() < 12:
            continue
        xd = sa[mm]; yd_mz = mz[mm]; yd_mx = mx[mm]
        if len(xd) > 300:
            ix = np.linspace(0, len(xd) - 1, 300).astype(int)
            xd, yd_mz, yd_mx = xd[ix], yd_mz[ix], yd_mx[ix]
        xf = np.linspace(float(sa.min()), float(sa.max()), 100)
        yf_mz = aligning_moment(xf, fz0, p_lat6, pt, C_LAT)
        yf_mx = c_mx * mf_pure(xf, fz0, p_lat6, C_LAT)
        mz_curves.append({"Fz": round(float(fz0), 1), "x": xd.tolist(), "y": yd_mz.tolist(),
                          "xf": xf.tolist(), "yf": yf_mz.tolist()})
        mx_curves.append({"Fz": round(float(fz0), 1), "x": xd.tolist(), "y": yd_mx.tolist(),
                          "xf": xf.tolist(), "yf": yf_mx.tolist()})
    return mz_curves, mx_curves


def _pressure_curves(x, fz, p, y, model, C, loads, pressure_fit):
    """按「压力 × 载荷」分组生成散点 + 拟合曲线。"""
    gidx, plevels = _pressure_groups(p)
    curves = []
    for pi, pkpa in enumerate(plevels):
        for fz0 in loads:
            mm = (gidx == pi) & (np.abs(fz - fz0) < 60.0)
            if mm.sum() < 12:
                continue
            xd, yd = x[mm], y[mm]
            if len(xd) > 300:
                ix = np.linspace(0, len(xd) - 1, 300).astype(int)
                xd, yd = xd[ix], yd[ix]
            xf = np.linspace(float(x.min()), float(x.max()), 100)
            yf = mf_pure_p(xf, fz0, pkpa, model, C) if pressure_fit else mf_pure(xf, fz0, model, C)
            curves.append({
                "pressure_kpa": round(float(pkpa), 1),
                "pressure_psi": round(float(pkpa) / KPA_PER_PSI, 1),
                "Fz": round(float(fz0), 1),
                "x": xd.tolist(), "y": yd.tolist(),
                "xf": xf.tolist(), "yf": yf.tolist(),
            })
    return curves


def _r2(y, pred):
    return 1 - np.sum((y - pred) ** 2) / np.sum((y - np.mean(y)) ** 2)


@app.post("/api/fit_lateral")
async def fit_lateral(files: list[UploadFile] = File(...)):
    frames, meta = [], None
    for f in files:
        df, m = _parse_dat_bytes(await f.read())
        frames.append(df)
        meta = m
    df = pd.concat(frames, ignore_index=True)
    sa, fy, fz, p = _extract_cornering(df)
    if len(sa) < 200:
        return JSONResponse({"error": "有效数据点不足，请确认上传的是 cornering 数据（含 SA sweep）"}, status_code=400)

    gidx, plevels = _pressure_groups(p)
    pressure_fit = len(plevels) >= 2
    if pressure_fit:
        res = fit_mf_p(sa, fz, p, fy, C=C_LAT)
        pred = mf_pure_p(sa, fz, p, res.x, C_LAT)
    else:
        res = fit_mf(sa, fz, fy, C=C_LAT)
        pred = mf_pure(sa, fz, res.x, C_LAT)

    pvec = res.x
    params = dict(zip(("a1", "a2", "a3", "a4", "a7", "a8"), pvec[:6].tolist()))
    params["kmu"] = float(pvec[6]) if pressure_fit else 0.0
    params["kK"] = float(pvec[7]) if pressure_fit else 0.0

    pressures = [{"kpa": round(float(pk), 1), "psi": round(float(pk) / KPA_PER_PSI, 1)}
                 for pk in plevels]

    # Mz/Mx 拟合（12 psi，用横向 6 参数）
    p_lat6 = pvec[:6].tolist()
    sa_m, fy_m, fz_m, mz, mx = _extract_moments(df)
    moments = None
    if len(sa_m) > 100 and "MZ" in df.columns and "MX" in df.columns:
        pt = fit_trail(sa_m, fz_m, mz, p_lat6, C_LAT)
        c_mx = fit_mx_coeff(sa_m, fz_m, mx, p_lat6, C_LAT)
        mz_pred = aligning_moment(sa_m, fz_m, p_lat6, pt, C_LAT)
        mx_pred = c_mx * mf_pure(sa_m, fz_m, p_lat6, C_LAT)
        mz_curves, mx_curves = _moment_curves(sa_m, fz_m, mz, mx, p_lat6, pt, c_mx, NOMINAL_FZ_C)
        moments = {
            "trail": [round(float(x), 5) for x in pt],
            "mx_coeff": round(float(c_mx), 6),
            "r2_mz": round(float(_r2(mz, mz_pred)), 4),
            "r2_mx": round(float(_r2(mx, mx_pred)), 4),
            "mz_curves": mz_curves,
            "mx_curves": mx_curves,
        }

    return {
        "tire": meta["tire_name"] if meta else "unknown",
        "r2": round(float(_r2(fy, pred)), 4),
        "rmse": round(float(np.sqrt(np.mean((fy - pred) ** 2))), 1),
        "C": C_LAT,
        "pressure_fit": pressure_fit,
        "pressures": pressures,
        "params": params,
        "curves": _pressure_curves(sa, fz, p, fy, res.x, C_LAT, NOMINAL_FZ_C, pressure_fit),
        "moments": moments,
        "warning": None if pressure_fit else "数据仅含单一胎压，无法拟合压力依赖，已按标称压力拟合（压力系数置 0）。",
    }


@app.post("/api/fit_longitudinal")
async def fit_longitudinal(files: list[UploadFile] = File(...)):
    frames, meta = [], None
    for f in files:
        df, m = _parse_dat_bytes(await f.read())
        frames.append(df)
        meta = m
    df = pd.concat(frames, ignore_index=True)
    sl, fx, fz, p = _extract_longitudinal(df)
    if len(sl) < 200:
        return JSONResponse({"error": "有效数据点不足，请确认上传的是 drive/brake 数据（含 SL sweep）"}, status_code=400)

    gidx, plevels = _pressure_groups(p)
    pressure_fit = len(plevels) >= 2
    if pressure_fit:
        res = fit_mf_p(sl, fz, p, fx, C=C_LONG)
        pred = mf_pure_p(sl, fz, p, res.x, C_LONG)
    else:
        res = fit_mf(sl, fz, fx, C=C_LONG)
        pred = mf_pure(sl, fz, res.x, C_LONG)

    pvec = res.x
    params = dict(zip(("a1", "a2", "a3", "a4", "a7", "a8"), pvec[:6].tolist()))
    params["kmu"] = float(pvec[6]) if pressure_fit else 0.0
    params["kK"] = float(pvec[7]) if pressure_fit else 0.0

    pressures = [{"kpa": round(float(pk), 1), "psi": round(float(pk) / KPA_PER_PSI, 1)}
                 for pk in plevels]

    return {
        "tire": meta["tire_name"] if meta else "unknown",
        "r2": round(float(_r2(fx, pred)), 4),
        "rmse": round(float(np.sqrt(np.mean((fx - pred) ** 2))), 1),
        "C": C_LONG,
        "pressure_fit": pressure_fit,
        "pressures": pressures,
        "params": params,
        "curves": _pressure_curves(sl, fz, p, fx, res.x, C_LONG, NOMINAL_FZ_D, pressure_fit),
        "warning": None if pressure_fit else "数据仅含单一胎压，无法拟合压力依赖，已按标称压力拟合（压力系数置 0）。",
    }


@app.post("/api/derive")
async def derive(body: dict = Body(...)):
    full = body["params"]
    # 横向 6 参数做相似性缩放；kmu/kK 为实测横向压力系数（若提供）
    p_lat_user6 = [full[k] for k in ("a1", "a2", "a3", "a4", "a7", "a8")]
    kmu = float(full.get("kmu", 0.0))
    kK = float(full.get("kK", 0.0))
    trail = body.get("trail")            # [t0, Ct, Bt, Et]（Mz 气胎拖距）
    mx_coeff = body.get("mx_coeff")      # Mx 线性系数 c

    p_long_user = derive_longitudinal_params(p_lat_user6, REF_LAT, REF_LONG,
                                             R_user=R_USER, R_ref=R_REF)
    # 横向含实测压力系数；纵向压力系数继承参考胎（REF_LONG_P 的 kmu/kK）
    lat = map_lateral_p([*p_lat_user6, kmu, kK], C_LAT)
    lon = map_longitudinal_p([*p_long_user.tolist(), REF_LONG_P[6], REF_LONG_P[7]], C_LONG)

    # 联合滑移 R 系数（从参考胎 G 参数映射）
    cxa, bxa, exa = COMBINED["p_gx"]
    cyk, byk, eyk = COMBINED["p_gy"]
    lat.update({"RBY1": byk, "RBY2": 0.0, "RBY3": 0.0, "RBY4": 0.0, "RCY1": cyk,
                "REY1": eyk, "REY2": 0.0, "RHY1": 0.0, "RHY2": 0.0})
    lon.update({"RBX1": bxa, "RBX2": 0.0, "RBX3": 0.0, "RCX1": cxa,
                "REX1": exa, "REX2": 0.0, "RHX1": 0.0})

    # Mz/Mx（若前端提供了拟合结果）
    align = map_aligning(trail) if trail else None
    over = map_overturning(mx_coeff) if mx_coeff is not None else None

    kappa = np.linspace(-0.16, 0.16, 120)
    curves = []
    for fz0 in NOMINAL_FZ_C:
        fx = similarity_fx(kappa, fz0, p_lat_user6, REF_LAT, REF_LONG,
                           R_user=R_USER, R_ref=R_REF)
        curves.append({"Fz": round(float(fz0), 1), "xf": kappa.tolist(), "yf": fx.tolist()})

    tir_path = os.path.join(HERE, "output", "derived_fit.tir")
    write_tir(tir_path, lat, lon,
              header_comment="derived via web tool (full: pressure+Mz/Mx+combined)",
              align=align, over=over, qsy1=0.015)
    with open(tir_path, encoding="ascii") as f:
        tir_content = f.read()

    return {
        "params": dict(zip(("a1", "a2", "a3", "a4", "a7", "a8"), p_long_user.tolist())),
        "mu_x": {str(round(fz0, 1)): round(float(mu(p_long_user, fz0)), 3)
                 for fz0 in NOMINAL_FZ_C},
        "curves": curves,
        "tir": tir_content,
        "has_moments": align is not None,
    }


@app.get("/", response_class=HTMLResponse)
async def index():
    with open(os.path.join(HERE, "index.html"), encoding="utf-8") as f:
        return f.read()
