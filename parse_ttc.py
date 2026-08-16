# -*- coding: utf-8 -*-
"""TTC ASCII SI (.dat) 数据解析器。

文件格式（3 行 header + 制表符分隔数据）：
  行1: TIRF Data File: Project 2356; Run 006; ...; Tire_Name=...; Rim_Width=...
  行2: 通道名（tab 分隔）
  行3: 单位
  行4+: 数据
"""
import re
import pandas as pd


def load_run(path):
    """读取单个 .dat 文件，返回 (DataFrame, meta dict)。"""
    with open(path, "r", encoding="utf-8", errors="replace") as f:
        header = f.readline().strip()
        channels = f.readline().strip().split("\t")
        f.readline()  # units 行，跳过

    meta = {"header": header, "channels": channels}
    m = re.search(r"Tire_Name=([^;]+)", header)
    meta["tire_name"] = m.group(1).strip() if m else None
    m = re.search(r"Rim_Width=([\d.]+)", header)
    meta["rim_width"] = float(m.group(1)) if m else None
    m = re.search(r"Run\s+0*(\d+)", header)
    meta["run"] = int(m.group(1)) if m else None

    df = pd.read_csv(path, sep="\t", skiprows=3, header=None, names=channels)
    # 去掉可能的空行 / 全 NaN 行
    df = df.dropna(how="all")
    return df, meta
