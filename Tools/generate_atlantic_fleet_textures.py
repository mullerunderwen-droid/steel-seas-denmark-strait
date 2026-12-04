#!/usr/bin/env python3
"""
Pure-Python (numpy + zlib + struct, zero PIL dependency) procedural PBR hull texture generator
for the 15 new warships in Atlantic Fleet v1.0.0.
Runs directly inside Blender 4.2's bundled Python 3.11.
Generates 1024x1024 Albedo, Normal, and MetallicSmoothness PNGs under Assets/Textures/Ships/{shipId}/.
"""
import os
import struct
import zlib
import numpy as np

OUT_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Textures", "Ships"))


def _png_chunk(chunk_type, data):
    chunk = chunk_type + data
    crc = zlib.crc32(chunk) & 0xFFFFFFFF
    return struct.pack(">I", len(data)) + chunk + struct.pack(">I", crc)


def write_png(path, arr):
    """Write uint8 (H, W, 3) RGB or (H, W, 4) RGBA numpy array to PNG."""
    h, w, c = arr.shape
    color_type = 2 if c == 3 else 6
    # Prepend filter byte 0 to each scanline
    raw = np.concatenate([np.zeros((h, 1), dtype=np.uint8), arr.reshape(h, w * c)], axis=1).tobytes()
    ihdr = struct.pack(">IIBBBBB", w, h, 8, color_type, 0, 0, 0)
    compressed = zlib.compress(raw, level=6)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n")
        f.write(_png_chunk(b"IHDR", ihdr))
        f.write(_png_chunk(b"IDAT", compressed))
        f.write(_png_chunk(b"IEND", b""))


def upsample_bilinear(grid, out_h, out_w):
    gh, gw = grid.shape
    y = np.linspace(0, gh - 1, out_h, dtype=np.float32)
    x = np.linspace(0, gw - 1, out_w, dtype=np.float32)
    y0 = np.floor(y).astype(np.int32)
    x0 = np.floor(x).astype(np.int32)
    y1 = np.minimum(y0 + 1, gh - 1)
    x1 = np.minimum(x0 + 1, gw - 1)
    wy = (y - y0)[:, None]
    wx = (x - x0)[None, :]
    top = grid[y0[:, None], x0[None, :]] * (1.0 - wx) + grid[y0[:, None], x1[None, :]] * wx
    bot = grid[y1[:, None], x0[None, :]] * (1.0 - wx) + grid[y1[:, None], x1[None, :]] * wx
    return top * (1.0 - wy) + bot * wy


def fbm_noise(h, w, octaves=5, base_freq=8, seed=42):
    rng = np.random.default_rng(seed)
    acc = np.zeros((h, w), dtype=np.float32)
    amp = 1.0
    norm = 0.0
    for i in range(octaves):
        f = max(2, int(base_freq * (2 ** i)))
        grid = rng.random((f, f), dtype=np.float32)
        acc += upsample_bilinear(grid, h, w) * amp
        norm += amp
        amp *= 0.5
    return acc / norm


def height_to_normal_arr(height_map, strength=3.8):
    gx = np.roll(height_map, -1, axis=1) - np.roll(height_map, 1, axis=1)
    gy = np.roll(height_map, -1, axis=0) - np.roll(height_map, 1, axis=0)
    nx = -gx * strength
    ny = -gy * strength
    nz = np.ones_like(height_map)
    length = np.sqrt(nx * nx + ny * ny + nz * nz) + 1e-6
    rgb = np.stack([(nx / length) * 0.5 + 0.5, (ny / length) * 0.5 + 0.5, (nz / length) * 0.5 + 0.5], axis=-1)
    return np.clip(rgb * 255.0, 0, 255).astype(np.uint8)


def generate_ship_hull_textures(ship_id, base_grey, dark_camo, light_camo, camo_style, seed):
    ship_dir = os.path.join(OUT_ROOT, ship_id)
    os.makedirs(ship_dir, exist_ok=True)
    W, H = 1024, 1024

    noise_fine = fbm_noise(H, W, octaves=4, base_freq=14, seed=seed)
    noise_streak_small = fbm_noise(H // 2, W // 8, octaves=3, base_freq=8, seed=seed + 7)
    noise_streak = upsample_bilinear(noise_streak_small, H, W)

    albedo = np.zeros((H, W, 3), dtype=np.float32)
    albedo[:, :, 0] = base_grey[0]
    albedo[:, :, 1] = base_grey[1]
    albedo[:, :, 2] = base_grey[2]

    u = np.broadcast_to(np.linspace(0.0, 1.0, W, dtype=np.float32)[None, :], (H, W))
    v = np.broadcast_to(np.linspace(1.0, 0.0, H, dtype=np.float32)[:, None], (H, W))
    above_wl = v > 0.36

    if camo_style == "german_raider":
        # Graf Spee South Atlantic stepped panels + false bow wave
        block = above_wl & (((u > 0.22) & (u < 0.42)) | ((u > 0.58) & (u < 0.78))) & (v < 0.72)
        albedo[block] = np.array(dark_camo, dtype=np.float32)
        bow_dark = ((u > 0.87) | (u < 0.10)) & above_wl
        albedo[bow_dark] = np.array(dark_camo, dtype=np.float32) * 0.88
        false_wave = (u > 0.88) & (u < 0.96) & (v > 0.36) & (v < 0.36 + 0.18 * (u - 0.88) / 0.08)
        albedo[false_wave] = np.array([222, 226, 230], dtype=np.float32)
    elif camo_style == "rn_light_grey":
        # Royal Navy South Atlantic light cruiser grey AP 507C with subtle panel tone
        albedo[above_wl] = np.array(base_grey, dtype=np.float32) + (noise_fine[above_wl, None] - 0.5) * 12.0
    elif camo_style == "med_disruptive":
        # Royal Navy Mediterranean multi-tone blue-grey disruptive patches
        patch = fbm_noise(H, W, octaves=3, base_freq=5, seed=seed + 19)
        albedo[above_wl & (patch < 0.44)] = np.array(dark_camo, dtype=np.float32)
        albedo[above_wl & (patch > 0.62)] = np.array(light_camo, dtype=np.float32)
    elif camo_style == "italian_stripes":
        # Regia Marina light/medium grey + iconic diagonal RED-AND-WHITE bow air-recognition stripes!
        albedo[above_wl] = np.array(base_grey, dtype=np.float32) + (noise_fine[above_wl, None] - 0.5) * 10.0
        # Subtle midship darker band
        mid = above_wl & (u > 0.28) & (u < 0.70) & (v < 0.64)
        albedo[mid] = albedo[mid] * 0.65 + np.array(dark_camo, dtype=np.float32) * 0.35
        # Iconic Regia Marina bow red-and-white diagonal stripes (u > 0.78, upper freeboard)
        bow_zone = above_wl & (u > 0.78) & (v > 0.44)
        stripe = ((u * 26.0 - v * 5.0) % 1.0)
        red_mask = bow_zone & (stripe < 0.50)
        wht_mask = bow_zone & (stripe >= 0.50)
        albedo[red_mask] = np.array([188, 38, 36], dtype=np.float32)
        albedo[wht_mask] = np.array([234, 234, 230], dtype=np.float32)
    elif camo_style == "usn_measure22":
        # US Navy Measure 22: deep Navy Blue 5-N lower hull up to main deck line, Haze Grey 5-H above!
        lower_navy = above_wl & (v <= 0.62)
        upper_haze = above_wl & (v > 0.62)
        albedo[lower_navy] = np.array(dark_camo, dtype=np.float32)
        albedo[upper_haze] = np.array(light_camo, dtype=np.float32)
    elif camo_style == "french_grey":
        # Marine Nationale slate blue-grey with subtle bow/stern shading
        albedo[above_wl] = np.array(base_grey, dtype=np.float32) + (noise_fine[above_wl, None] - 0.5) * 11.0
        albedo[above_wl & (v < 0.54)] = albedo[above_wl & (v < 0.54)] * 0.85 + np.array(dark_camo, dtype=np.float32) * 0.15
    elif camo_style == "arctic_splinter":
        # 1943 Kriegsmarine Arctic sharp dark-grey / ice-white diagonal splinter wedges
        diag = ((u * 9.5 - v * 3.0) % 1.0)
        albedo[above_wl & (diag < 0.38)] = np.array(dark_camo, dtype=np.float32)
        albedo[above_wl & (diag >= 0.62) & (diag < 0.88)] = np.array(light_camo, dtype=np.float32)
        bow_wave = (u > 0.88) & (u < 0.97) & (v > 0.36) & (v < 0.36 + 0.16 * (u - 0.88) / 0.09)
        albedo[bow_wave] = np.array([230, 236, 242], dtype=np.float32)
    elif camo_style == "arctic_dazzle":
        # 1943 Royal Navy Admiralty Arctic multi-tone dazzle (slate, icy blue-white, charcoal panels)
        d1 = ((u * 8.0 + v * 2.2) % 1.0)
        patch = fbm_noise(H, W, octaves=2, base_freq=4, seed=seed + 41)
        albedo[above_wl & (d1 < 0.32)] = np.array(dark_camo, dtype=np.float32)
        albedo[above_wl & (d1 >= 0.52) & (d1 < 0.76)] = np.array(light_camo, dtype=np.float32)
        albedo[above_wl & (patch > 0.66) & (v > 0.50)] = np.array([214, 224, 232], dtype=np.float32)

    # Anti-fouling dark red below waterline & black boot-topping
    boot_top = (v >= 0.31) & (v <= 0.37)
    below_wl = v < 0.31
    albedo[boot_top] = np.array([32, 35, 38], dtype=np.float32)
    albedo[below_wl] = np.array([106, 40, 34], dtype=np.float32)

    # Hull steel plates & weld seams
    plate_h = np.zeros((H, W), dtype=np.float32)
    plate_rows, plate_cols = 20, 40
    row_idx = (v * plate_rows).astype(np.int32)
    col_idx = ((u * plate_cols) + (row_idx % 2) * 0.5).astype(np.int32)
    rng_p = np.random.default_rng(seed + 101)
    plate_vals = rng_p.uniform(-0.5, 0.5, size=(plate_rows + 2, plate_cols + 3)).astype(np.float32)
    pv = plate_vals[np.clip(row_idx, 0, plate_rows + 1), np.clip(col_idx, 0, plate_cols + 2)]
    albedo += pv[:, :, None] * 8.0
    plate_h += pv * 0.14

    row_frac = (v * plate_rows) % 1.0
    col_frac = ((u * plate_cols) + (row_idx % 2) * 0.5) % 1.0
    seams = (row_frac < 0.045) | (col_frac < 0.03)
    plate_h[seams] -= 0.42
    albedo[seams] *= 0.87

    # Salt grime & rust streaks
    salt_mask = np.exp(-((v - 0.38) ** 2) / 0.0025) * noise_fine
    albedo += salt_mask[:, :, None] * np.array([38, 42, 44], dtype=np.float32) * 0.5
    rust_mask = np.clip((noise_streak - 0.58) * 3.0, 0.0, 1.0) * np.clip((0.74 - v) * 2.4, 0.0, 1.0) * (v > 0.33)
    albedo = albedo * (1.0 - rust_mask[:, :, None] * 0.38) + np.array([110, 60, 36], dtype=np.float32) * (rust_mask[:, :, None] * 0.38)

    # Portholes
    for pv_y in (0.62, 0.72):
        py = int((1.0 - pv_y) * H)
        for px in range(int(W * 0.16), int(W * 0.84), 24):
            yy, xx = np.ogrid[-3:4, -3:4]
            mask = (xx * xx + yy * yy) <= 9
            y0, y1 = max(0, py - 3), min(H, py + 4)
            x0, x1 = max(0, px - 3), min(W, px + 4)
            sub = mask[: y1 - y0, : x1 - x0]
            albedo[y0:y1, x0:x1][sub] = np.array([22, 26, 30], dtype=np.float32)
            plate_h[y0:y1, x0:x1][sub] = -0.75

    albedo += (noise_fine[:, :, None] - 0.5) * 9.0
    plate_h += (noise_fine - 0.5) * 0.22

    write_png(os.path.join(ship_dir, f"{ship_id}_Hull_Albedo.png"), np.clip(albedo, 0, 255).astype(np.uint8))
    write_png(os.path.join(ship_dir, f"{ship_id}_Hull_Normal.png"), height_to_normal_arr(plate_h, strength=4.0))

    metal = np.full((H, W), 0.32, dtype=np.float32)
    metal[below_wl] = 0.15
    metal[rust_mask > 0.2] = 0.08
    smooth = np.full((H, W), 0.36, dtype=np.float32)
    smooth[v < 0.42] = 0.60
    smooth[rust_mask > 0.2] = 0.18
    smooth += (noise_fine - 0.5) * 0.10
    ms = np.zeros((H, W, 4), dtype=np.uint8)
    ms[:, :, 0] = np.clip(metal * 255, 0, 255).astype(np.uint8)
    ms[:, :, 3] = np.clip(smooth * 255, 0, 255).astype(np.uint8)
    write_png(os.path.join(ship_dir, f"{ship_id}_Hull_MetallicSmoothness.png"), ms)
    print(f"Generated textures: {ship_id}")


NEW_SHIP_TEXTURES = [
    ("GrafSpee",      (152, 158, 164), (72, 78, 86),   (194, 198, 202), "german_raider",   201),
    ("Exeter",        (166, 174, 180), (112, 120, 128),(194, 200, 204), "rn_light_grey",   202),
    ("Ajax",          (174, 182, 188), (120, 128, 136),(202, 208, 212), "rn_light_grey",   203),
    ("Warspite",      (112, 126, 138), (62, 74, 88),   (166, 176, 184), "med_disruptive",  204),
    ("Gloucester",    (124, 136, 146), (68, 80, 94),   (174, 182, 190), "med_disruptive",  205),
    ("GiulioCesare",  (156, 162, 166), (110, 118, 126),(196, 200, 204), "italian_stripes", 206),
    ("Zara",          (148, 154, 160), (102, 110, 118),(190, 194, 198), "italian_stripes", 207),
    ("Massachusetts", (96, 108, 124),  (40, 56, 84),   (136, 146, 156), "usn_measure22",   208),
    ("Tuscaloosa",    (92, 106, 122),  (44, 62, 92),   (132, 142, 154), "usn_measure22",   209),
    ("JeanBart",      (108, 120, 134), (74, 86, 100),  (148, 158, 168), "french_grey",     210),
    ("Primauguet",    (134, 144, 154), (92, 104, 116), (170, 178, 186), "french_grey",     211),
    ("Scharnhorst",   (96, 104, 112),  (50, 56, 64),   (196, 204, 212), "arctic_splinter", 212),
    ("Z29",           (104, 112, 120), (54, 60, 68),   (204, 212, 220), "arctic_splinter", 213),
    ("DukeOfYork",    (102, 112, 124), (52, 62, 74),   (178, 190, 200), "arctic_dazzle",   214),
    ("Belfast",       (110, 122, 134), (48, 58, 72),   (186, 198, 210), "arctic_dazzle",   215),
    # v1.1.0 Large Fleet & Light Ship Expansion (8 new ship classes)
    ("Malaya",        (118, 130, 140), (66, 78, 92),   (168, 178, 186), "med_disruptive",  216),
    ("Nubian",        (126, 138, 148), (72, 84, 96),   (176, 186, 194), "med_disruptive",  217),
    ("Maestrale",     (154, 160, 164), (106, 114, 122),(194, 198, 202), "italian_stripes", 218),
    ("Norfolk",       (108, 118, 128), (56, 66, 78),   (174, 184, 194), "arctic_dazzle",   219),
    ("Wichita",       (94, 108, 124),  (42, 60, 88),   (136, 146, 156), "usn_measure22",   220),
    ("Wilkes",        (90, 104, 120),  (40, 58, 86),   (134, 144, 154), "usn_measure22",   221),
    ("Milan",         (130, 140, 150), (88, 98, 110),  (168, 176, 184), "french_grey",     222),
    ("Saumarez",      (106, 118, 130), (50, 60, 74),   (184, 196, 208), "arctic_dazzle",   223),
]


def main():
    for ship_id, base_g, dark_c, light_c, style, seed in NEW_SHIP_TEXTURES:
        generate_ship_hull_textures(ship_id, base_g, dark_c, light_c, style, seed)
    print(f"All {len(NEW_SHIP_TEXTURES)} new Atlantic Fleet warship texture sets generated!")


if __name__ == "__main__":
    main()
