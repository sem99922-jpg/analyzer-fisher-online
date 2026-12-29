#!/usr/bin/env python3
"""Build tiny per-waterbody relief-class rasters from the game's verified depth grids.

Output: 512x512 uint8 maps, gzip-compressed, plus a small registry.
No map images, no external Python packages, and no runtime scanning.
"""
from __future__ import annotations

import argparse
import array
import gzip
import hashlib
import json
import math
import os
import shutil
import sys
from pathlib import Path

SOURCE_SIZE = 1024
TARGET_SIZE = 512
NODATA = 65535
RELIEF_NAMES = {
    0: "нет данных",
    1: "стол",
    2: "склон",
    3: "бровка",
    4: "яма",
    5: "отмель",
    6: "банка",
    7: "пологий склон",
}


def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def read_depth_grid(path: Path) -> array.array:
    with gzip.open(path, "rb") as f:
        raw = f.read()
    expected = SOURCE_SIZE * SOURCE_SIZE * 2
    if len(raw) != expected:
        raise ValueError(f"{path.name}: expected {expected} bytes, got {len(raw)}")
    values = array.array("H")
    values.frombytes(raw)
    if sys.byteorder != "little":
        values.byteswap()
    return values


def downsample_2x(src: array.array) -> array.array:
    """Average each 2x2 source block; keep 65535 only when all four are nodata."""
    dst = array.array("H", [NODATA]) * (TARGET_SIZE * TARGET_SIZE)
    for y in range(TARGET_SIZE):
        s0 = (y * 2) * SOURCE_SIZE
        s1 = s0 + SOURCE_SIZE
        d0 = y * TARGET_SIZE
        for x in range(TARGET_SIZE):
            p = x * 2
            vals = (src[s0 + p], src[s0 + p + 1], src[s1 + p], src[s1 + p + 1])
            valid = [v for v in vals if v != NODATA]
            if valid:
                dst[d0 + x] = int(round(sum(valid) / len(valid)))
    return dst


def classify_grid(depth: array.array, dx: float, dz: float) -> bytes:
    """Classify shape only; this deliberately does not guess sediment/material."""
    n = TARGET_SIZE
    cell = min(dx, dz)
    step = max(1, min(8, int(round(8.0 / max(0.01, cell)))))
    out = bytearray(n * n)

    def at(x: int, y: int) -> int:
        return depth[y * n + x]

    offsets = (
        (-step, -step), (0, -step), (step, -step),
        (-step, 0),                 (step, 0),
        (-step, step),  (0, step),  (step, step),
    )

    for y in range(step, n - step):
        row = y * n
        for x in range(step, n - step):
            centre_raw = at(x, y)
            if centre_raw == NODATA:
                continue
            centre = centre_raw / 100.0
            ring = []
            for ox, oy in offsets:
                v = at(x + ox, y + oy)
                if v != NODATA:
                    ring.append(v / 100.0)
            if len(ring) < 6:
                continue

            mean = sum(ring) / len(ring)
            delta = centre - mean
            deeper = sum(1 for v in ring if centre - v >= 0.35)
            shallower = sum(1 for v in ring if v - centre >= 0.35)

            # A closed depression is a pit; a closed raised patch is shoal/bank.
            if delta >= 0.65 and deeper >= 6:
                out[row + x] = 4
                continue
            if delta <= -0.65 and shallower >= 6:
                out[row + x] = 5 if centre <= 1.5 else 6
                continue

            left, right = at(x - step, y), at(x + step, y)
            north, south = at(x, y - step), at(x, y + step)
            if NODATA not in (left, right, north, south):
                gx = ((right - left) / 100.0) / (2.0 * step * dx)
                gz = ((south - north) / 100.0) / (2.0 * step * dz)
                slope = math.hypot(gx, gz)
            else:
                slope = 0.0

            if slope >= 0.12:
                code = 3       # бровка / крутой перепад
            elif slope >= 0.045:
                code = 2       # склон
            elif slope >= 0.018:
                code = 7       # пологий склон
            else:
                code = 1       # стол / относительно ровная площадка

            out[row + x] = code

    return bytes(out)


def synthetic_tests() -> None:
    """Quick sanity tests for the seven relief classes and no-data behaviour."""
    n = TARGET_SIZE
    flat = array.array("H", [500] * (n * n))
    result = classify_grid(flat, 1.0, 1.0)
    assert result[256 * n + 256] == 1

    gentle = array.array("H", (int(500 + x * 3) for y in range(n) for x in range(n)))
    result = classify_grid(gentle, 1.0, 1.0)
    assert result[256 * n + 256] == 7

    slope = array.array("H", (int(500 + x * 10) for y in range(n) for x in range(n)))
    result = classify_grid(slope, 1.0, 1.0)
    assert result[256 * n + 256] == 2

    step = array.array("H", ((200 if x < n // 2 else 600) for y in range(n) for x in range(n)))
    result = classify_grid(step, 1.0, 1.0)
    assert result[256 * n + 256] == 3

    pit = array.array("H", [300] * (n * n))
    for y in range(252, 261):
        for x in range(252, 261):
            pit[y * n + x] = 600
    result = classify_grid(pit, 1.0, 1.0)
    assert result[256 * n + 256] == 4

    shoal = array.array("H", [500] * (n * n))
    for y in range(252, 261):
        for x in range(252, 261):
            shoal[y * n + x] = 50
    result = classify_grid(shoal, 1.0, 1.0)
    assert result[256 * n + 256] == 5

    bank = array.array("H", [500] * (n * n))
    for y in range(252, 261):
        for x in range(252, 261):
            bank[y * n + x] = 250
    result = classify_grid(bank, 1.0, 1.0)
    assert result[256 * n + 256] == 6


def build(registry_path: Path, bathy_dir: Path, out_dir: Path) -> None:
    registry = json.loads(registry_path.read_text(encoding="utf-8-sig"))
    waterbodies = []
    out_dir.mkdir(parents=True, exist_ok=True)
    for old in out_dir.glob("relief_*.u8.gz"):
        old.unlink()

    for w in registry.get("waterbodies", []):
        if w.get("status") != "IMPLEMENTED" or not w.get("grid", {}).get("file"):
            continue
        frame = w.get("frame") or {}
        min_x, max_x = float(frame["min_x"]), float(frame["max_x"])
        min_z, max_z = float(frame["min_z"]), float(frame["max_z"])
        src_path = bathy_dir / Path(w["grid"]["file"]).name
        if not src_path.is_file():
            raise FileNotFoundError(f"missing source depth grid: {src_path}")

        source = read_depth_grid(src_path)
        small = downsample_2x(source)
        dx = (max_x - min_x) / TARGET_SIZE
        dz = (max_z - min_z) / TARGET_SIZE
        classes = classify_grid(small, dx, dz)

        name = f"relief_{int(w['location_id']):03d}_{TARGET_SIZE}.u8.gz"
        out_path = out_dir / name
        with out_path.open("wb") as raw:
            with gzip.GzipFile(fileobj=raw, mode="wb", compresslevel=9, mtime=0) as gz:
                gz.write(classes)
        compressed = out_path.read_bytes()

        waterbodies.append({
            "location_id": int(w["location_id"]),
            "name": w.get("name", ""),
            "min_x": min_x, "max_x": max_x,
            "min_z": min_z, "max_z": max_z,
            "width": TARGET_SIZE, "height": TARGET_SIZE,
            "file": name,
            "sha256": sha256(compressed),
            "confidence": "TerrainData height-derived; depth scale confirmed; " +
                          ("terrain frame matches source" if w.get("frame_matches_terrain") else "frame alignment unconfirmed"),
            "source_alignment_confidence": w.get("alignment_confidence", "unknown")
        })
        print(f"{w['location_id']:>3} {w.get('name','')}: {name} {len(compressed)} bytes")

    if not waterbodies:
        raise RuntimeError("no implemented waterbody relief grids were generated")

    result = {
        "format": 1,
        "generated_by": "build_bottom_relief.py",
        "source": "Fisher Online TerrainData-derived depth grids",
        "grid_size": TARGET_SIZE,
        "coordinate_system": "Unity world X/Z; row 0 = north (max_z)",
        "method": "2x2 depth downsample; local 8-neighbour relief and depth-gradient classification; 8 m target neighbourhood",
        "material_note": "Relief only. Sediment/material (silt, sand, clay, gravel, rock, shell, vegetation, snag, reef, wreck) is not inferred from height alone.",
        "classes": {str(k): v for k, v in RELIEF_NAMES.items()},
        "waterbodies": waterbodies
    }
    registry_out = out_dir / "relief_registry.json"
    registry_out.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Generated {len(waterbodies)} relief maps; registry: {registry_out}")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--registry", default="Data/assets/bathymetry/bathymetry_registry.json")
    parser.add_argument("--bathy-dir", default="Data/assets/bathymetry")
    parser.add_argument("--out", default="Data/assets/bathymetry/relief")
    args = parser.parse_args()
    synthetic_tests()
    build(Path(args.registry), Path(args.bathy_dir), Path(args.out))


if __name__ == "__main__":
    main()
