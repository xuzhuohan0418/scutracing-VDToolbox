# -*- coding: utf-8 -*-
"""补充 coefficients.json：参考胎 43100 的 8 参数（含压力 kmu/kK）+ 联合滑移 G 参数。

供 app.py::derive 导出完整 .tir 用（对齐 stage3.py 的 final.tir）。
复用 stage3.py 的提取/拟合逻辑。
"""
import json
import os
import numpy as np

import stage3 as s3
from magic_formula import fit_mf_p, fit_g, mf_pure_p, C_LAT, C_LONG

OUT = r"D:/Workbuddy/2026-08-16-16-26-49/tyre-toolbox/output"


def main():
    # 参考胎 43100 横向（corner 31/32）
    df, _ = s3.load_runs(s3.CORNER, [31, 32])
    sa, fy, fz, p = s3.extract_cornering_p(df)
    p_lat_ref = fit_mf_p(sa, fz, p, fy, C=C_LAT).x
    print(f"参考胎横向 8 参数: kmu={p_lat_ref[6]:.4f} kK={p_lat_ref[7]:.4f}")

    # 参考胎 43100 纵向（drive 72/73）
    df, _ = s3.load_runs(s3.DRIVE, [72, 73])
    sl, fx, fz, p = s3.extract_longitudinal_p(df)
    p_long_ref = fit_mf_p(sl, fz, p, fx, C=C_LONG).x
    print(f"参考胎纵向 8 参数: kmu={p_long_ref[6]:.4f} kK={p_long_ref[7]:.4f}")

    # 联合滑移 G（参考胎 drive/brake，SA=0/-3/-6°）
    df, _ = s3.load_runs(s3.DRIVE, [72, 73])
    sl_c, sa_c, fx_c, fy_c, fz_c, p_c = s3.extract_combined(df)

    fx0 = mf_pure_p(sl_c, fz_c, p_c, p_long_ref, C_LONG)
    sel = (np.abs(sl_c) > 0.03) & (np.abs(sa_c) > 0.0087) & (np.abs(fx0) > 100)
    gx_meas = np.clip(np.abs(fx_c[sel]) / (np.abs(fx0[sel]) + 1e-9), 0, 1.2)
    p_gx = fit_g(np.abs(sa_c[sel]), gx_meas)
    print(f"Gxα: Cxα={p_gx[0]:.3f} Bxα={p_gx[1]:.2f} Exα={p_gx[2]:.3f}")

    fy0 = mf_pure_p(sa_c, fz_c, p_c, p_lat_ref, C_LAT)
    sel = (np.abs(sa_c) > 0.035) & (np.abs(sl_c) > 0.03) & (np.abs(fy0) > 200)
    gy_meas = np.clip(np.abs(fy_c[sel]) / (np.abs(fy0[sel]) + 1e-9), 0, 1.2)
    p_gy = fit_g(np.abs(sl_c[sel]), gy_meas)
    print(f"Gyκ: Cyκ={p_gy[0]:.3f} Byκ={p_gy[1]:.2f} Eyκ={p_gy[2]:.3f}")

    # 写入 coefficients.json
    with open(os.path.join(OUT, "coefficients.json"), encoding="utf-8") as f:
        cf = json.load(f)

    cf["ref_lateral_p"] = {
        "params": dict(zip(("a1", "a2", "a3", "a4", "a7", "a8", "kmu", "kK"),
                           p_lat_ref.tolist())),
        "note": "8 参数含压力依赖（fit_mf_p），供 derive 继承纵向压力系数",
    }
    cf["ref_longitudinal_p"] = {
        "params": dict(zip(("a1", "a2", "a3", "a4", "a7", "a8", "kmu", "kK"),
                           p_long_ref.tolist())),
        "note": "8 参数含压力依赖（fit_mf_p），供 derive 继承纵向压力系数",
    }
    cf["combined"] = {
        "p_gx": [float(x) for x in p_gx],
        "p_gy": [float(x) for x in p_gy],
        "note": "联合滑移 G 衰减函数参数（参考胎 43100 drive/brake 拟合）",
    }

    with open(os.path.join(OUT, "coefficients.json"), "w", encoding="utf-8") as f:
        json.dump(cf, f, ensure_ascii=False, indent=2)

    print(f"\n已更新 {os.path.join(OUT, 'coefficients.json')}")


if __name__ == "__main__":
    main()
