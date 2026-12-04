#!/usr/bin/env python3
"""
Procedural PBR texture, ocean normal/foam, VFX particle, and UI reticle generator
for Steel Seas: Denmark Strait.
All textures are 100% original procedural creations (CC0 / Project Original).
"""
import os
import math
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Textures"))


def ensure_dir(path):
    os.makedirs(path, exist_ok=True)


def fbm_noise(h, w, octaves=5, base_freq=8, seed=42):
    rng = np.random.default_rng(seed)
    acc = np.zeros((h, w), dtype=np.float32)
    amp = 1.0
    norm = 0.0
    for i in range(octaves):
        fh = max(2, int(base_freq * (2 ** i)))
        fw = max(2, int(base_freq * (2 ** i)))
        grid = rng.random((fh, fw), dtype=np.float32)
        img = Image.fromarray((grid * 255).astype(np.uint8), mode="L").resize((w, h), Image.Resampling.BICUBIC)
        acc += (np.asarray(img, dtype=np.float32) / 255.0) * amp
        norm += amp
        amp *= 0.5
    return acc / norm


def height_to_normal(height_map, strength=3.5):
    # Sobel-like gradient for seamless/periodic normal map
    gx = np.roll(height_map, -1, axis=1) - np.roll(height_map, 1, axis=1)
    gy = np.roll(height_map, -1, axis=0) - np.roll(height_map, 1, axis=0)
    nx = -gx * strength
    ny = -gy * strength
    nz = np.ones_like(height_map)
    length = np.sqrt(nx * nx + ny * ny + nz * nz) + 1e-6
    nx /= length
    ny /= length
    nz /= length
    rgb = np.stack([(nx * 0.5 + 0.5), (ny * 0.5 + 0.5), (nz * 0.5 + 0.5)], axis=-1)
    return Image.fromarray(np.clip(rgb * 255.0, 0, 255).astype(np.uint8), mode="RGB")


def generate_ship_hull_textures(ship_id, base_grey, dark_camo, light_camo, camo_style, seed):
    """
    Generates 2048x2048 Hull Albedo, Normal, and MetallicSmoothness maps.
    UV convention for our lofted hulls:
      U (0..1): Stern (0.0) to Bow (1.0)
      V (0..1): Keel (0.0) -> Waterline (~0.34) -> Freeboard/Hull Side (0.34..0.78) -> Upper bulwark (0.78..1.0)
    """
    ship_dir = os.path.join(OUT_ROOT, "Ships", ship_id)
    ensure_dir(ship_dir)
    W, H = 2048, 2048

    noise_fine = fbm_noise(H, W, octaves=5, base_freq=16, seed=seed)
    noise_streak = fbm_noise(H, W // 4, octaves=4, base_freq=8, seed=seed + 7)
    noise_streak = np.asarray(Image.fromarray((noise_streak * 255).astype(np.uint8)).resize((W, H), Image.Resampling.BILINEAR), dtype=np.float32) / 255.0

    # Base color canvas
    albedo = np.zeros((H, W, 3), dtype=np.float32)
    albedo[:, :, 0] = base_grey[0]
    albedo[:, :, 1] = base_grey[1]
    albedo[:, :, 2] = base_grey[2]

    # Coordinate grids (y=0 is top in PIL, which maps to V=1 in Unity; y=H-1 is V=0 keel)
    u = np.broadcast_to(np.linspace(0.0, 1.0, W, dtype=np.float32)[None, :], (H, W))
    v = np.broadcast_to(np.linspace(1.0, 0.0, H, dtype=np.float32)[:, None], (H, W))

    # Camouflage patterns on hull side (v > 0.36)
    above_wl = v > 0.36
    if camo_style == "bismarck_baltic":
        # May 1941 Bismarck: remnants of Baltic diagonal dark/light bands midships + dark false bow/stern wave
        diag = ((u * 14.0 - v * 2.2) % 1.0)
        mid_zone = (u > 0.24) & (u < 0.78) & above_wl
        dark_band = mid_zone & (diag < 0.36)
        light_band = mid_zone & (diag >= 0.36) & (diag < 0.56)
        # Subtle painted-over Baltic stripes (toned down per May 1941 Rheinuebung)
        albedo[dark_band] = albedo[dark_band] * 0.48 + np.array(dark_camo) * 0.52
        albedo[light_band] = albedo[light_band] * 0.55 + np.array(light_camo) * 0.45
        # Dark grey false bow & stern shadows + white false bow wave
        bow_dark = ((u > 0.86) | (u < 0.11)) & above_wl
        albedo[bow_dark] = np.array(dark_camo) * 0.92
        false_wave = (u > 0.88) & (u < 0.96) & (v > 0.36) & (v < 0.36 + 0.18 * (u - 0.88) / 0.08)
        albedo[false_wave] = np.array([215, 220, 224], dtype=np.float32)
    elif camo_style == "prinz_eugen_disruptive":
        # Prinz Eugen: sharp geometric dark grey disruptive wedges + false bow wave
        diag = ((u * 11.0 + v * 2.5) % 1.0)
        wedge = above_wl & (u > 0.14) & (u < 0.86) & (diag < 0.42)
        albedo[wedge] = np.array(dark_camo)
        light_w = above_wl & (u > 0.20) & (u < 0.80) & (diag >= 0.42) & (diag < 0.58)
        albedo[light_w] = np.array(light_camo)
        bow_wave = (u > 0.89) & (u < 0.97) & (v > 0.36) & (v < 0.36 + 0.16 * (u - 0.89) / 0.08)
        albedo[bow_wave] = np.array([218, 224, 228], dtype=np.float32)
    elif camo_style == "hood_homefleet":
        # HMS Hood: uniform 507B Admiralty medium-dark grey with subtle tonal weathering
        albedo[above_wl] = np.array(base_grey) + (noise_fine[above_wl, None] - 0.5) * 14.0
    elif camo_style == "pow_disruptive":
        # HMS Prince of Wales: May 1941 Home Fleet irregular dark/medium/light patches
        patch_n = fbm_noise(H, W, octaves=3, base_freq=5, seed=seed + 31)
        p_dark = above_wl & (patch_n < 0.42)
        p_light = above_wl & (patch_n > 0.62)
        albedo[p_dark] = np.array(dark_camo)
        albedo[p_light] = np.array(light_camo)

    # Anti-fouling dark oxide red below waterline (v < 0.32) & black boot-topping belt (0.32..0.37)
    boot_top = (v >= 0.31) & (v <= 0.37)
    below_wl = v < 0.31
    albedo[boot_top] = np.array([34, 37, 40], dtype=np.float32)
    albedo[below_wl] = np.array([108, 42, 36], dtype=np.float32)

    # Steel hull plating grid & weld seams (for height/normal and subtle albedo variation)
    plate_h = np.zeros((H, W), dtype=np.float32)
    plate_rows = 24
    plate_cols = 48
    row_idx = (v * plate_rows).astype(np.int32)
    col_idx = ((u * plate_cols) + (row_idx % 2) * 0.5).astype(np.int32)
    # Per-plate slight shade variation
    rng_p = np.random.default_rng(seed + 101)
    plate_vals = rng_p.uniform(-0.5, 0.5, size=(plate_rows + 2, plate_cols + 3)).astype(np.float32)
    pv = plate_vals[np.clip(row_idx, 0, plate_rows + 1), np.clip(col_idx, 0, plate_cols + 2)]
    albedo += pv[:, :, None] * 9.0
    plate_h += pv * 0.15

    # Seam lines
    row_frac = (v * plate_rows) % 1.0
    col_frac = ((u * plate_cols) + (row_idx % 2) * 0.5) % 1.0
    seams = (row_frac < 0.045) | (col_frac < 0.03)
    plate_h[seams] -= 0.45
    albedo[seams] *= 0.86

    # Weathering: salt grime near waterline + vertical rust streaks
    salt_mask = np.exp(-((v - 0.38) ** 2) / 0.0025) * noise_fine
    albedo += salt_mask[:, :, None] * np.array([40, 44, 46], dtype=np.float32) * 0.55

    rust_mask = np.clip((noise_streak - 0.58) * 3.0, 0.0, 1.0) * np.clip((0.75 - v) * 2.5, 0.0, 1.0) * (v > 0.33)
    rust_col = np.array([112, 62, 38], dtype=np.float32)
    albedo = albedo * (1.0 - rust_mask[:, :, None] * 0.42) + rust_col * (rust_mask[:, :, None] * 0.42)

    # Portholes (scuttles) along upper freeboard
    porthole_v = [0.62, 0.72]
    for pv_y in porthole_v:
        py = int((1.0 - pv_y) * H)
        for px in range(int(W * 0.16), int(W * 0.84), 44):
            yy, xx = np.ogrid[-6:7, -6:7]
            mask = (xx * xx + yy * yy) <= 25
            y0, y1 = max(0, py - 6), min(H, py + 7)
            x0, x1 = max(0, px - 6), min(W, px + 7)
            sub = mask[: y1 - y0, : x1 - x0]
            albedo[y0:y1, x0:x1][sub] = np.array([22, 26, 30], dtype=np.float32)
            plate_h[y0:y1, x0:x1][sub] = -0.8

    # General fine micro-noise
    albedo += (noise_fine[:, :, None] - 0.5) * 11.0
    plate_h += (noise_fine - 0.5) * 0.25

    albedo_img = Image.fromarray(np.clip(albedo, 0, 255).astype(np.uint8), mode="RGB")
    albedo_img.save(os.path.join(ship_dir, f"{ship_id}_Hull_Albedo.png"))

    normal_img = height_to_normal(plate_h, strength=4.2)
    normal_img.save(os.path.join(ship_dir, f"{ship_id}_Hull_Normal.png"))

    # Metallic (R) + Smoothness (A) for Unity URP Lit MetallicGlossMap
    metal = np.full((H, W), 0.32, dtype=np.float32)
    metal[below_wl] = 0.15
    metal[rust_mask > 0.2] = 0.08
    smooth = np.full((H, W), 0.36, dtype=np.float32)
    smooth[v < 0.42] = 0.62  # wet sheen near waterline
    smooth[rust_mask > 0.2] = 0.18
    smooth += (noise_fine - 0.5) * 0.12
    ms = np.zeros((H, W, 4), dtype=np.uint8)
    ms[:, :, 0] = np.clip(metal * 255, 0, 255).astype(np.uint8)
    ms[:, :, 3] = np.clip(smooth * 255, 0, 255).astype(np.uint8)
    Image.fromarray(ms, mode="RGBA").save(os.path.join(ship_dir, f"{ship_id}_Hull_MetallicSmoothness.png"))


def generate_deck_textures():
    """Shared weathered teak wood deck + anti-slip steel deck textures."""
    deck_dir = os.path.join(OUT_ROOT, "Ships", "Shared")
    ensure_dir(deck_dir)
    W, H = 1024, 1024
    noise = fbm_noise(H, W, octaves=5, base_freq=12, seed=202)
    wood_grain = fbm_noise(H // 4, W, octaves=4, base_freq=16, seed=209)
    wood_grain = np.asarray(Image.fromarray((wood_grain * 255).astype(np.uint8)).resize((W, H), Image.Resampling.BILINEAR), dtype=np.float32) / 255.0

    # Teak planks running along X (ship length)
    planks = 64
    y_idx = np.linspace(0, planks, H, endpoint=False)
    plank_id = y_idx.astype(np.int32)
    plank_frac = y_idx % 1.0

    rng = np.random.default_rng(303)
    plank_tone = rng.uniform(-16, 16, size=planks + 1).astype(np.float32)
    base = np.array([154, 134, 104], dtype=np.float32)  # weathered North Atlantic teak
    albedo = np.zeros((H, W, 3), dtype=np.float32)
    albedo[:, :, :] = base + plank_tone[plank_id][:, None, None]
    albedo += (wood_grain[:, :, None] - 0.5) * 26.0 + (noise[:, :, None] - 0.5) * 14.0

    # Caulking seams between planks & butt joints
    height = (wood_grain - 0.5) * 0.25
    seam_y = plank_frac < 0.09
    x_grid = np.linspace(0, 8, W, endpoint=False)[None, :] + (plank_id[:, None] * 0.37)
    seam_x = (x_grid % 1.0) < 0.012
    seams = seam_y[:, None] | seam_x
    albedo[seams] *= 0.45
    height[seams] = -0.7

    Image.fromarray(np.clip(albedo, 0, 255).astype(np.uint8), mode="RGB").save(os.path.join(deck_dir, "TeakDeck_Albedo.png"))
    height_to_normal(height, strength=3.5).save(os.path.join(deck_dir, "TeakDeck_Normal.png"))

    # Steel superstructure & turret armor texture
    s_noise = fbm_noise(H, W, octaves=5, base_freq=14, seed=404)
    steel_h = (s_noise - 0.5) * 0.3
    gx = (np.linspace(0, 16, W, endpoint=False)[None, :] % 1.0) < 0.03
    gy = (np.linspace(0, 16, H, endpoint=False)[:, None] % 1.0) < 0.03
    steel_h[gx | gy] -= 0.45
    steel_alb = np.full((H, W, 3), 148.0, dtype=np.float32) + (s_noise[:, :, None] - 0.5) * 22.0
    steel_alb[gx | gy] *= 0.85
    Image.fromarray(np.clip(steel_alb, 0, 255).astype(np.uint8), mode="RGB").save(os.path.join(deck_dir, "ArmorSteel_Albedo.png"))
    height_to_normal(steel_h, strength=3.8).save(os.path.join(deck_dir, "ArmorSteel_Normal.png"))


def generate_ocean_textures():
    ocean_dir = os.path.join(OUT_ROOT, "Ocean")
    ensure_dir(ocean_dir)
    N = 1024
    # Tileable wave height field via periodic trig + fbm
    y, x = np.mgrid[0:N, 0:N].astype(np.float32) / N * (2.0 * math.pi)
    rng = np.random.default_rng(777)

    for idx, seed_off in [(1, 0), (2, 50)]:
        h = np.zeros((N, N), dtype=np.float32)
        for _ in range(28):
            kx = int(rng.integers(-12, 13))
            ky = int(rng.integers(-12, 13))
            if kx == 0 and ky == 0:
                continue
            freq = math.hypot(kx, ky)
            amp = 1.0 / (freq ** 1.35)
            phase = rng.uniform(0, 2 * math.pi)
            h += amp * np.sin(kx * x + ky * y + phase)
        h = (h - h.min()) / (h.max() - h.min() + 1e-6)
        height_to_normal(h, strength=7.5).save(os.path.join(ocean_dir, f"OceanWave_Normal_{idx}.png"))

    # Sea foam / whitecap alpha texture
    foam = np.zeros((N, N), dtype=np.float32)
    for k in range(1, 5):
        f = fbm_noise(N, N, octaves=4, base_freq=8 * k, seed=880 + k)
        foam += f / k
    foam = (foam - foam.min()) / (foam.max() - foam.min() + 1e-6)
    foam = np.clip((foam - 0.42) * 2.2, 0.0, 1.0)
    rgba = np.zeros((N, N, 4), dtype=np.uint8)
    rgba[:, :, :3] = 238
    rgba[:, :, 3] = (foam * 255).astype(np.uint8)
    Image.fromarray(rgba, mode="RGBA").save(os.path.join(ocean_dir, "OceanFoam.png"))


def generate_vfx_and_ui_textures():
    vfx_dir = os.path.join(OUT_ROOT, "VFX")
    ui_dir = os.path.join(OUT_ROOT, "UI")
    ensure_dir(vfx_dir)
    ensure_dir(ui_dir)

    # 1. Soft puffy smoke / splash sprite (256x256)
    S = 256
    yy, xx = np.mgrid[-1:1:complex(0, S), -1:1:complex(0, S)].astype(np.float32)
    rr = np.sqrt(xx * xx + yy * yy)
    n = fbm_noise(S, S, octaves=4, base_freq=5, seed=901)
    alpha = np.clip((1.0 - rr) * 1.35 - (n - 0.5) * 0.55, 0.0, 1.0) ** 1.4
    shade = np.clip(0.75 + 0.25 * (-yy) + (n - 0.5) * 0.2, 0.4, 1.0)
    smoke = np.zeros((S, S, 4), dtype=np.uint8)
    smoke[:, :, 0] = (shade * 255).astype(np.uint8)
    smoke[:, :, 1] = (shade * 255).astype(np.uint8)
    smoke[:, :, 2] = (shade * 255).astype(np.uint8)
    smoke[:, :, 3] = (alpha * 255).astype(np.uint8)
    Image.fromarray(smoke, mode="RGBA").save(os.path.join(vfx_dir, "SoftSmoke.png"))

    # 2. Radial glow / muzzle flash / fire core (256x256)
    glow = np.clip(1.0 - rr, 0.0, 1.0) ** 2.2
    fl = np.zeros((S, S, 4), dtype=np.uint8)
    fl[:, :, 0] = 255
    fl[:, :, 1] = np.clip(glow * 240 + 40, 0, 255).astype(np.uint8)
    fl[:, :, 2] = np.clip(glow * 180, 0, 255).astype(np.uint8)
    fl[:, :, 3] = (glow * 255).astype(np.uint8)
    Image.fromarray(fl, mode="RGBA").save(os.path.join(vfx_dir, "FlashGlow.png"))

    # 3. Binocular optical rangefinder reticle overlay (1920x1080)
    RW, RH = 1920, 1080
    ret = Image.new("RGBA", (RW, RH), (0, 0, 0, 0))
    draw = ImageDraw.Draw(ret)

    # Dark binocular vignette mask (dual overlapping optical circles)
    mask = Image.new("L", (RW, RH), 235)
    mdraw = ImageDraw.Draw(mask)
    r = 490
    mdraw.ellipse((RW // 2 - 260 - r, RH // 2 - r, RW // 2 - 260 + r, RH // 2 + r), fill=0)
    mdraw.ellipse((RW // 2 + 260 - r, RH // 2 - r, RW // 2 + 260 + r, RH // 2 + r), fill=0)
    mask = mask.filter(ImageFilter.GaussianBlur(radius=18))
    vignette = Image.new("RGBA", (RW, RH), (6, 10, 14, 255))
    vignette.putalpha(mask)
    ret = Image.alpha_composite(ret, vignette)
    draw = ImageDraw.Draw(ret)

    # Horizon & lead graduation stadia ticks
    cx, cy = RW // 2, RH // 2
    col_line = (225, 238, 220, 200)
    col_accent = (255, 195, 95, 225)
    # Main horizontal line with small center gap
    draw.line([(cx - 560, cy), (cx - 16, cy)], fill=col_line, width=2)
    draw.line([(cx + 16, cy), (cx + 560, cy)], fill=col_line, width=2)
    # Vertical center line
    draw.line([(cx, cy - 260), (cx, cy - 16)], fill=col_line, width=2)
    draw.line([(cx, cy + 16), (cx, cy + 260)], fill=col_line, width=2)
    # Center aiming chevron
    draw.line([(cx - 10, cy + 10), (cx, cy), (cx + 10, cy + 10)], fill=col_accent, width=2)

    # Horizontal lead ticks (every 40px = 5 mil / 1 lead unit)
    for i in range(-12, 13):
        if i == 0:
            continue
        x = cx + i * 40
        th = 22 if i % 4 == 0 else (14 if i % 2 == 0 else 8)
        draw.line([(x, cy - th), (x, cy + th)], fill=col_line, width=2)

    # Vertical range correction ticks
    for j in range(-5, 6):
        if j == 0:
            continue
        y = cy + j * 36
        tw = 18 if j % 2 == 0 else 10
        draw.line([(cx - tw, y), (cx + tw, y)], fill=col_line, width=2)

    ret.save(os.path.join(ui_dir, "BinocularReticle.png"))


def main():
    print("Generating PBR ship hull textures...")
    generate_ship_hull_textures(
        "Bismarck",
        base_grey=(142, 148, 154),
        dark_camo=(66, 72, 78),
        light_camo=(188, 194, 198),
        camo_style="bismarck_baltic",
        seed=101,
    )
    generate_ship_hull_textures(
        "PrinzEugen",
        base_grey=(148, 154, 160),
        dark_camo=(62, 68, 75),
        light_camo=(192, 198, 202),
        camo_style="prinz_eugen_disruptive",
        seed=102,
    )
    generate_ship_hull_textures(
        "Hood",
        base_grey=(98, 106, 114),
        dark_camo=(78, 86, 94),
        light_camo=(120, 128, 136),
        camo_style="hood_homefleet",
        seed=103,
    )
    generate_ship_hull_textures(
        "PrinceOfWales",
        base_grey=(114, 122, 130),
        dark_camo=(64, 72, 82),
        light_camo=(156, 164, 172),
        camo_style="pow_disruptive",
        seed=104,
    )
    print("Generating shared deck & steel textures...")
    generate_deck_textures()
    print("Generating North Atlantic ocean textures...")
    generate_ocean_textures()
    print("Generating VFX & binocular reticle textures...")
    generate_vfx_and_ui_textures()
    print("All textures generated successfully in:", OUT_ROOT)


if __name__ == "__main__":
    main()
