#!/usr/bin/env python3
"""
Blender 4.2 Python parametric high-detail warship generator (v2 Overhaul) for Steel Seas: Denmark Strait.
Generates 4 historically distinct, close-up-ready WWII warships:
  1. KMS Bismarck        (251.0m x 36.0m, 4x2 38cm)
  2. KMS Prinz Eugen     (212.5m x 21.8m, 4x2 20.3cm)
  3. HMS Hood            (262.3m x 31.7m, 4x2 381mm)
  4. HMS Prince of Wales (227.1m x 31.4m, 2x4 + 1x2 356mm = 10 guns)

v2 Visual Upgrades:
  - 72-station smooth-shaded lofted hull with distinct waterline main armor belt step, rounded bilges,
    flared Atlantic clipper bow, Hall anchors, propeller blades, and bow/stern flagstaffs.
  - Multi-material semantic sub-meshes:
      * Hull           (2048x2048 historical camo + red anti-fouling lower hull + boot-topping)
      * Deck           (Teak planked deck with camber & stepped quarterdeck on Hood)
      * Superstructure (Stepped bridge, armored conning tower, hangars, catapults, Ar 196 / Walrus floatplane)
      * DarkAccents    (Iconic black funnel caps & grilles, dark bridge window strips, hollowed gun muzzles)
      * BoatsAndCanvas (Sculpted off-white waterproof turret blast bags, ship launches, Carley life-rafts)
      * Secondaries    (Twin secondary turrets, light AA gun tubs, FuMO 23 / Type 284 radar arrays, cranes, rigging)
      * Turret_0..N -> Barrels_0..N (+ BlastBags_i, Muzzles_i)
"""
import os
import sys
import math
import bpy
import bmesh
from mathutils import Vector, Matrix

OUT_DIR = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Models", "Ships"))


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_or_create_mat(name, color, metallic=0.25, roughness=0.55):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = (*color, 1.0)
            bsdf.inputs["Metallic"].default_value = metallic
            bsdf.inputs["Roughness"].default_value = roughness
    return mat


def make_mesh_obj(name, bm, mat, parent=None, location=(0, 0, 0), smooth_faces=False):
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if smooth_faces:
        for f in bm.faces:
            f.smooth = True
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = location
    if mat is not None:
        obj.data.materials.append(mat)
    if parent is not None:
        obj.parent = parent
    return obj


def add_box(bm, center, size, rot_x=0.0, rot_y=0.0, rot_z=0.0, bevel=0.0):
    m = (
        Matrix.Translation(Vector(center))
        @ Matrix.Rotation(rot_z, 4, 'Z')
        @ Matrix.Rotation(rot_y, 4, 'Y')
        @ Matrix.Rotation(rot_x, 4, 'X')
        @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    )
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=m)
    if bevel > 0.0:
        edges = list({e for v in res["verts"] for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=1, affect='EDGES', clamp_overlap=True)
    return res["verts"]


def add_cylinder(bm, center, radius_bottom, radius_top, height, segs=18, rot_x=0.0, rot_y=0.0, rot_z=0.0, smooth=True):
    m = (
        Matrix.Translation(Vector(center))
        @ Matrix.Rotation(rot_z, 4, 'Z')
        @ Matrix.Rotation(rot_y, 4, 'Y')
        @ Matrix.Rotation(rot_x, 4, 'X')
    )
    res = bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segs,
        radius1=radius_bottom,
        radius2=radius_top,
        depth=height,
        matrix=m,
    )
    if smooth:
        vert_set = set(res["verts"])
        for f in bm.faces:
            if all(v in vert_set for v in f.verts) and len(f.verts) == 4:
                f.smooth = True
    return res["verts"]


def add_strut_between(bm, p0, p1, r0=0.22, r1=0.18, segs=8):
    v0 = Vector(p0)
    v1 = Vector(p1)
    vec = v1 - v0
    length = vec.length
    if length < 0.01:
        return
    mid = (v0 + v1) * 0.5
    rot_q = Vector((0, 0, 1)).rotation_difference(vec.normalized()).to_matrix().to_4x4()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=r0, radius2=r1, depth=length, matrix=Matrix.Translation(mid) @ rot_q)


def add_prism_tapered(bm, center, size_bot, size_top, height, shift_y_top=0.0):
    cx, cy, cz = center
    bx, by = size_bot[0] * 0.5, size_bot[1] * 0.5
    tx, ty = size_top[0] * 0.5, size_top[1] * 0.5
    z0, z1 = cz - height * 0.5, cz + height * 0.5

    v0 = bm.verts.new((cx - bx, cy - by, z0))
    v1 = bm.verts.new((cx + bx, cy - by, z0))
    v2 = bm.verts.new((cx + bx, cy + by, z0))
    v3 = bm.verts.new((cx - bx, cy + by, z0))

    v4 = bm.verts.new((cx - tx, cy - ty + shift_y_top, z1))
    v5 = bm.verts.new((cx + tx, cy - ty + shift_y_top, z1))
    v6 = bm.verts.new((cx + tx, cy + ty + shift_y_top, z1))
    v7 = bm.verts.new((cx - tx, cy + ty + shift_y_top, z1))

    faces = [
        (v0, v3, v2, v1),
        (v4, v5, v6, v7),
        (v0, v1, v5, v4),
        (v1, v2, v6, v5),
        (v2, v3, v7, v6),
        (v3, v0, v4, v7),
    ]
    for f in faces:
        bm.faces.new(f)


def hull_half_beam(u, max_beam, fullness=0.65):
    """Smooth naval waterline half-beam curve from stern (u=0) to bow (u=1)."""
    if u <= 0.002:
        return max_beam * 0.04
    if u >= 0.998:
        return 0.06
    if u < 0.25:
        t = u / 0.25
        w = (math.sin(t * math.pi * 0.5)) ** (0.78 / fullness)
    elif u <= 0.68:
        t = (u - 0.25) / 0.43
        w = 0.97 + 0.03 * math.sin(t * math.pi)
    else:
        t = (1.0 - u) / 0.32
        # Fine hollow entrance near bow
        w = (t ** 0.84) * (1.0 + 0.14 * (1.0 - t))
        w = min(1.0, w)
    return max(0.08, w * max_beam * 0.5)


def build_lofted_hull_and_deck(spec, root_obj, mat_hull, mat_deck, mat_metal, bm_dark):
    """72-station smooth lofted warship hull with crisp main armor belt ledge, clipper bow, anchors, and planked deck."""
    L = spec["length"]
    B = spec["beam"]
    draft = spec["draft"]
    fb_mid = spec["freeboard_mid"]
    fb_bow = spec["freeboard_bow"]
    fb_stern = spec["freeboard_stern"]
    fullness = spec.get("fullness", 0.65)
    low_quarterdeck = spec.get("low_quarterdeck", False)

    bm_hull = bmesh.new()
    uv_hull = bm_hull.loops.layers.uv.new("UVMap")

    bm_deck = bmesh.new()
    uv_deck = bm_deck.loops.layers.uv.new("UVMap")

    stations = 72
    rings = []
    deck_rows = []

    for i in range(stations + 1):
        u = i / stations  # 0 = stern (+L/2), 1 = bow (-L/2)
        y = (0.5 - u) * L

        # Graceful sheer curve
        if u > 0.62:
            t_b = (u - 0.62) / 0.38
            fb = fb_mid + (fb_bow - fb_mid) * (t_b ** 1.55)
        elif u < 0.28:
            t_s = (0.28 - u) / 0.28
            fb = fb_mid + (fb_stern - fb_mid) * (t_s ** 1.3)
            if low_quarterdeck and u < 0.25:
                fb -= 1.45 * min(1.0, (0.25 - u) / 0.06)
        else:
            fb = fb_mid

        hb = hull_half_beam(u, B, fullness)
        # Atlantic clipper bow flare & overhanging stem rake
        flare = 1.0 + (0.30 * ((u - 0.68) / 0.32) ** 1.25 if u > 0.68 else 0.0)
        rake_bow = -3.4 * ((u - 0.82) / 0.18) ** 1.45 if u > 0.82 else 0.0
        keel_y = y + (3.6 * ((u - 0.84) / 0.16) if u > 0.84 else (-2.2 * ((0.14 - u) / 0.14) if u < 0.14 else 0.0))

        # Midship armored belt & torpedo bulge (0.20..0.76)
        in_citadel = 0.20 < u < 0.76
        belt_out = (0.38 if B > 26.0 else 0.20) * math.sin(max(0.0, min(1.0, (u - 0.18) / 0.58)) * math.pi) if in_citadel else 0.0

        z_keel = -draft * (0.52 if (u < 0.07 or u > 0.95) else 1.0)
        z_bilge_low = -draft * 0.88
        z_bilge_hi = -draft * 0.48
        z_belt_bot = -draft * 0.18
        z_wl = 0.0
        z_belt_top = fb * 0.44
        z_upper = fb * 0.76
        z_deck = fb

        end_slim = 0.42 if (u < 0.10 or u > 0.88) else 1.0
        w_deck = hb * flare
        w_upper = hb * (1.0 + (flare - 1.0) * 0.52)
        w_belt = hb + belt_out
        w_wl = hb * 0.98 + belt_out
        w_belt_bot = hb * 0.94 + belt_out * 0.75
        w_bilge_hi = hb * 0.88 * (0.65 if u > 0.86 else 1.0)
        w_bilge_low = hb * 0.68 * end_slim
        w_keel = max(0.06, hb * 0.18 * end_slim)

        # 17-point smooth cross-section from port deck (+X) -> keel -> starboard deck (-X)
        half_side = [
            (w_deck,      y + rake_bow,        z_deck,      0.98),
            (w_upper,     y + rake_bow * 0.68, z_upper,     0.80),
            (w_belt,      y + rake_bow * 0.35, z_belt_top,  0.58),
            (w_wl,        y + rake_bow * 0.16, z_wl,        0.35),
            (w_belt_bot,  y + rake_bow * 0.06, z_belt_bot,  0.26),
            (w_bilge_hi,  keel_y,              z_bilge_hi,  0.17),
            (w_bilge_low, keel_y,              z_bilge_low, 0.08),
            (w_keel,      keel_y,              z_keel,      0.02),
        ]
        pts = half_side + [(0.0, keel_y, z_keel, 0.0)] + [(-px, py, pz, vv) for (px, py, pz, vv) in reversed(half_side)]

        ring = [(bm_hull.verts.new((px, py, pz)), u, vv) for (px, py, pz, vv) in pts]
        rings.append(ring)

        # 5-point cambered deck strip + gunwale coaming lip
        dp = bm_deck.verts.new((w_deck * 0.99, y + rake_bow, z_deck + 0.05))
        dpm = bm_deck.verts.new((w_deck * 0.50, y + rake_bow, z_deck + 0.19))
        dc = bm_deck.verts.new((0.0, y + rake_bow, z_deck + 0.25))
        dsm = bm_deck.verts.new((-w_deck * 0.50, y + rake_bow, z_deck + 0.19))
        ds = bm_deck.verts.new((-w_deck * 0.99, y + rake_bow, z_deck + 0.05))
        deck_rows.append((dp, dpm, dc, dsm, ds, u))

    # Stitch hull quads (smooth curved sides, crisp deck corner)
    n_pts = len(rings[0])
    for i in range(stations):
        r0 = rings[i]
        r1 = rings[i + 1]
        for j in range(n_pts - 1):
            v00, u0, vv0 = r0[j]
            v01, _, vv1 = r0[j + 1]
            v11, u1, _ = r1[j + 1]
            v10, _, _ = r1[j]
            try:
                f = bm_hull.faces.new((v00, v10, v11, v01))
                f.smooth = True
                for loop, uv in zip(f.loops, [(u0, vv0), (u1, vv0), (u1, vv1), (u0, vv1)]):
                    loop[uv_hull].uv = uv
            except ValueError:
                pass

    # Cap stern & stem
    for end_ring, flip in [(rings[0], False), (rings[-1], True)]:
        verts = [p[0] for p in end_ring]
        if flip:
            verts = list(reversed(verts))
        try:
            f = bm_hull.faces.new(verts)
            for loop in f.loops:
                loop[uv_hull].uv = (0.02 if not flip else 0.98, 0.5)
        except ValueError:
            pass

    # Stitch cambered teak deck
    for i in range(stations):
        r0 = deck_rows[i]
        r1 = deck_rows[i + 1]
        u0, u1 = r0[5], r1[5]
        for k in range(4):
            q = (r0[k], r1[k], r1[k + 1], r0[k + 1])
            x0, x1 = k * 0.25, (k + 1) * 0.25
            try:
                f = bm_deck.faces.new(q)
                for loop, uv in zip(f.loops, [(u0 * 7.0, x0 * 2.0), (u1 * 7.0, x0 * 2.0), (u1 * 7.0, x1 * 2.0), (u0 * 7.0, x1 * 2.0)]):
                    loop[uv_deck].uv = uv
            except ValueError:
                pass

    # Rudders & multi-blade propellers
    bm_fittings = bmesh.new()
    rudder_y = L * 0.44
    for rx in (-3.2, 3.2) if spec.get("twin_rudder", True) else (0.0,):
        add_box(bm_hull, (rx, rudder_y, -draft * 0.60), (0.65, 5.4, draft * 0.64), bevel=0.08)

    prop_xs = (-6.4, 0.0, 6.4) if spec.get("props", 3) == 3 else (-7.4, -2.7, 2.7, 7.4)
    for px in prop_xs:
        add_cylinder(bm_fittings, (px, L * 0.39, -draft * 0.72), 0.36, 0.36, 13.0, segs=10, rot_x=math.pi * 0.5)
        add_cylinder(bm_fittings, (px, L * 0.425, -draft * 0.72), 0.65, 0.30, 1.5, segs=10, rot_x=math.pi * 0.5)
        for blade_ang in (0.0, math.pi * 0.5, math.pi, math.pi * 1.5):
            bx = px + math.cos(blade_ang) * 1.15
            bz = -draft * 0.72 + math.sin(blade_ang) * 1.15
            add_box(bm_fittings, (bx, L * 0.425, bz), (1.8, 0.22, 0.65), rot_y=blade_ang + 0.35)

    # Forecastle V-breakwater with stiffener ribs
    bw_y = -L * 0.355
    bw_z = fb_mid + (fb_bow - fb_mid) * 0.36 + 0.75
    add_box(bm_hull, (3.8, bw_y, bw_z), (8.6, 0.55, 1.55), rot_z=0.38, bevel=0.05)
    add_box(bm_hull, (-3.8, bw_y, bw_z), (8.6, 0.55, 1.55), rot_z=-0.38, bevel=0.05)

    # Forecastle anchor capstans, anchor chains, hawsepipes & sculpted Hall anchors on bow sides!
    for sx in (-1.0, 1.0):
        add_cylinder(bm_fittings, (sx * 2.5, -L * 0.405, bw_z - 0.05), 0.95, 0.85, 1.35, segs=14)
        add_box(bm_dark, (sx * 2.3, -L * 0.43, bw_z - 0.35), (0.55, L * 0.065, 0.30))  # Dark anchor chain
        # Hall anchor stowed on bow flare
        anc_x = sx * (B * 0.145)
        anc_y = -L * 0.455
        anc_z = fb_bow * 0.62
        add_box(bm_dark, (anc_x, anc_y, anc_z), (0.65, 1.8, 3.2), rot_z=sx * 0.28, rot_x=0.22)
        add_box(bm_dark, (anc_x + sx * 0.2, anc_y + 0.3, anc_z - 1.2), (0.85, 2.4, 1.1), rot_z=sx * 0.28)

    # Bollards (twin mooring bitts) along port & starboard deck edges + bow jackstaff & stern ensign staff
    for frac in (-0.42, -0.28, -0.10, 0.10, 0.28, 0.41):
        u_b = 0.5 - frac
        hb_b = hull_half_beam(u_b, B, fullness) * 0.90
        z_b = fb_bow * 0.92 if frac < -0.35 else (fb_stern * 0.95 if frac > 0.35 else fb_mid + 0.2)
        for sx in (-1.0, 1.0):
            add_cylinder(bm_dark, (sx * hb_b, frac * L, z_b + 0.35), 0.22, 0.22, 0.75, segs=8)
            add_cylinder(bm_dark, (sx * hb_b, frac * L + 0.65, z_b + 0.35), 0.22, 0.22, 0.75, segs=8)

    # Bow jackstaff & Stern raked ensign staff
    add_cylinder(bm_fittings, (0.0, -L * 0.492, fb_bow + 2.6), 0.10, 0.05, 5.2, segs=8)
    add_cylinder(bm_fittings, (0.0, L * 0.488, fb_stern + 2.8), 0.12, 0.05, 6.0, segs=8, rot_x=0.22)

    hull_obj = make_mesh_obj("Hull", bm_hull, mat_hull, parent=root_obj)
    deck_obj = make_mesh_obj("Deck", bm_deck, mat_deck, parent=root_obj)
    make_mesh_obj("HullFittings", bm_fittings, mat_metal, parent=root_obj)
    return hull_obj, deck_obj


def add_bridge_windows(bm_dark, center, width, length, z_level, height=0.52):
    """Adds a crisp dark armored bridge observation slit / glass window band around forward & side faces."""
    cx, cy, cz = center
    add_box(bm_dark, (cx, cy - length * 0.505, z_level), (width * 0.92, 0.22, height))
    add_box(bm_dark, (cx + width * 0.505, cy - length * 0.12, z_level), (0.22, length * 0.65, height))
    add_box(bm_dark, (cx - width * 0.505, cy - length * 0.12, z_level), (0.22, length * 0.65, height))


def add_rangefinder(bm_super, bm_dark, center, width=8.0, radius=0.65):
    cx, cy, cz = center
    add_cylinder(bm_super, (cx, cy, cz - 0.85), 1.75, 1.55, 1.5, segs=16)
    add_prism_tapered(bm_super, (cx, cy, cz + 0.15), (width * 0.36, 3.3), (width * 0.28, 2.5), 1.85)
    add_cylinder(bm_super, (cx, cy, cz + 0.45), radius, radius * 0.88, width, segs=14, rot_y=math.pi * 0.5)
    # Dark optical end-lenses
    for sx in (-1.0, 1.0):
        add_cylinder(bm_dark, (sx * width * 0.505, cy - radius * 0.35, cz + 0.45), radius * 0.52, radius * 0.52, 0.35, segs=10, rot_x=math.pi * 0.5)


_FUNNEL_TOPS = []


def add_funnel(bm_super, bm_dark, center, width, length, height, rake=0.0):
    """Detailed warship funnel with distinct BLACK anti-soot cap cowl, exhaust uptake grilles, steam pipes & searchlights."""
    cx, cy, cz = center
    _FUNNEL_TOPS.append((cx, cy + rake * height * 0.82, cz + height * 1.02))
    add_prism_tapered(bm_super, (cx, cy, cz + height * 0.12), (width * 1.18, length * 1.20), (width * 1.02, length * 1.03), height * 0.24)

    # Main grey funnel trunk (up to 78% height)
    m_trunk = (
        Matrix.Translation((cx, cy + rake * height * 0.34, cz + height * 0.49))
        @ Matrix.Rotation(rake, 4, 'X')
        @ Matrix.Diagonal((width * 0.5, length * 0.5, 1.0, 1.0))
    )
    res_t = bmesh.ops.create_cone(bm_super, cap_ends=True, cap_tris=False, segments=24, radius1=1.0, radius2=0.93, depth=height * 0.56, matrix=m_trunk)
    t_set = set(res_t["verts"])
    for f in bm_super.faces:
        if all(v in t_set for v in f.verts) and len(f.verts) == 4:
            f.smooth = True

    # Iconic BLACK funnel cap (top 22% height) + dark recessed interior grille!
    m_cap = (
        Matrix.Translation((cx, cy + rake * height * 0.72, cz + height * 0.88))
        @ Matrix.Rotation(rake, 4, 'X')
        @ Matrix.Diagonal((width * 0.485, length * 0.485, 1.0, 1.0))
    )
    res_c = bmesh.ops.create_cone(bm_dark, cap_ends=True, cap_tris=False, segments=24, radius1=0.96, radius2=0.92, depth=height * 0.24, matrix=m_cap)
    c_set = set(res_c["verts"])
    for f in bm_dark.faces:
        if all(v in c_set for v in f.verts) and len(f.verts) == 4:
            f.smooth = True

    # Auxiliary steam pipes along aft edge of funnel
    for sx in (-width * 0.22, width * 0.22):
        add_cylinder(bm_dark, (cx + sx, cy + length * 0.52 + rake * height * 0.4, cz + height * 0.52), 0.22, 0.20, height * 0.82, segs=8, rot_x=rake)

    # Searchlight platform wing around funnel
    plat_z = cz + height * 0.44
    add_box(bm_super, (cx, cy + length * 0.15, plat_z), (width * 1.68, 3.8, 0.55), bevel=0.08)
    for sx in (-width * 0.72, width * 0.72):
        add_cylinder(bm_super, (cx + sx, cy + length * 0.15, plat_z + 0.95), 0.68, 0.68, 1.25, segs=12, rot_y=math.pi * 0.5)
        add_cylinder(bm_dark, (cx + sx * 1.05, cy + length * 0.15, plat_z + 0.95), 0.58, 0.58, 0.25, segs=12, rot_y=math.pi * 0.5)


def add_mast_and_radar(bm_super, bm_dark, base_pos, height, tripod=True, yard_widths=(13.0, 8.0), german_radar=True):
    bx, by, bz = base_pos
    add_cylinder(bm_super, (bx, by, bz + height * 0.5), 0.72, 0.20, height, segs=12)
    if tripod:
        for sx in (-3.4, 3.4):
            add_strut_between(bm_super, (bx + sx, by + 3.6, bz), (bx, by, bz + height * 0.58), 0.36, 0.24, segs=10)

    # Crow's nest / spotting top with splinter shield
    add_cylinder(bm_super, (bx, by, bz + height * 0.57), 2.4, 2.7, 1.5, segs=14)
    # Radar mattress / Yagi array at masthead (FuMO 23 for KM, Type 284/279 for RN)
    if german_radar:
        add_box(bm_dark, (bx, by - 0.8, bz + height * 0.64), (4.2, 0.35, 2.0))
    else:
        add_box(bm_dark, (bx, by - 0.6, bz + height * 0.96), (5.2, 0.4, 1.4))

    for idx, yw in enumerate(yard_widths):
        yz = bz + height * (0.72 + idx * 0.15)
        add_cylinder(bm_super, (bx, by, yz), 0.15, 0.10, yw, segs=8, rot_y=math.pi * 0.5)
        # Taut dark rigging stays from yardarm tips down to deckhouse
        for sx in (-1.0, 1.0):
            add_strut_between(bm_dark, (bx + sx * yw * 0.46, by, yz), (bx + sx * 5.2, by + 6.5, bz + 0.8), 0.055, 0.055, segs=6)


def add_floatplane(bm_super, bm_dark, pos, yaw=0.45):
    """Adds a compact Arado Ar 196 / Walrus catapult reconnaissance floatplane amidships!"""
    cx, cy, cz = pos
    # Fuselage & wings rotated on catapult
    m = Matrix.Translation((cx, cy, cz)) @ Matrix.Rotation(yaw, 4, 'Z')
    # Fuselage
    bmesh.ops.create_cone(bm_super, cap_ends=True, segments=10, radius1=0.62, radius2=0.22, depth=9.5, matrix=m @ Matrix.Rotation(math.pi * 0.5, 4, 'X'))
    # Main wing
    bmesh.ops.create_cube(bm_super, size=1.0, matrix=m @ Matrix.Translation((0, -0.6, 0.35)) @ Matrix.Diagonal((11.6, 1.85, 0.22, 1.0)))
    # Tail fin
    bmesh.ops.create_cube(bm_super, size=1.0, matrix=m @ Matrix.Translation((0, 4.1, 0.9)) @ Matrix.Diagonal((0.18, 1.4, 1.5, 1.0)))
    # Twin floats
    for fx in (-1.35, 1.35):
        bmesh.ops.create_cone(bm_dark, cap_ends=True, segments=8, radius1=0.36, radius2=0.18, depth=6.2, matrix=m @ Matrix.Translation((fx, -0.5, -0.95)) @ Matrix.Rotation(math.pi * 0.5, 4, 'X'))


def add_boats_rafts_and_crane(bm_super, bm_canvas, bm_dark, pos, crane_side=1.0):
    cx, cy, cz = pos
    # Two ship's launches with crisp off-white hulls & dark cabin roofs
    for dy in (-4.8, 4.8):
        add_prism_tapered(bm_canvas, (cx, cy + dy, cz + 0.65), (1.5, 7.2), (2.4, 8.8), 1.35)
        add_box(bm_dark, (cx, cy + dy - 0.5, cz + 1.52), (1.6, 3.6, 0.62), bevel=0.08)

    # Heavy lattice-style boat/aircraft crane
    cr_x = cx + crane_side * 1.6
    cr_y = cy + 0.5
    add_cylinder(bm_super, (cr_x, cr_y, cz + 4.5), 0.62, 0.48, 9.0, segs=12)
    add_strut_between(bm_super, (cr_x, cr_y, cz + 8.2), (cr_x - crane_side * 1.5, cr_y - 9.5, cz + 13.5), 0.38, 0.26, segs=8)
    add_strut_between(bm_dark, (cr_x, cr_y, cz + 9.0), (cr_x - crane_side * 1.5, cr_y - 9.2, cz + 13.3), 0.08, 0.08, segs=6)


def add_carley_rafts(bm_canvas, positions_and_normals):
    """Adds iconic WWII oval Carley life-rafts strapped to bridge & turret sides."""
    for (px, py, pz, side_sign) in positions_and_normals:
        add_box(bm_canvas, (px + side_sign * 0.22, py, pz), (0.42, 3.1, 1.9), bevel=0.35)


def build_superstructure(spec, root_obj, mat_super, bm_dark, bm_canvas):
    bm = bmesh.new()
    L = spec["length"]
    B = spec["beam"]
    z0 = spec["freeboard_mid"]
    style = spec["style"]

    if style == "bismarck":
        add_prism_tapered(bm, (0, 2.0, z0 + 2.4), (B * 0.62, L * 0.42), (B * 0.56, L * 0.39), 4.8)
        # Armored cylindrical forward conning tower projecting ahead of bridge
        add_cylinder(bm, (0, -L * 0.195, z0 + 6.8), 2.9, 2.7, 5.2, segs=18)
        add_bridge_windows(bm_dark, (0, -L * 0.195, 0), 4.8, 4.8, z0 + 8.6, 0.42)

        # Stepped German Admiral Bridge & Tower Mast
        add_prism_tapered(bm, (0, -L * 0.145, z0 + 7.3), (13.2, 18.5), (10.4, 14.2), 5.8)
        add_bridge_windows(bm_dark, (0, -L * 0.145, 0), 11.4, 15.8, z0 + 9.4, 0.55)
        add_prism_tapered(bm, (0, -L * 0.13, z0 + 12.8), (9.4, 12.2), (7.2, 9.2), 5.8)
        add_bridge_windows(bm_dark, (0, -L * 0.13, 0), 8.0, 10.2, z0 + 14.8, 0.52)
        add_prism_tapered(bm, (0, -L * 0.12, z0 + 18.0), (6.4, 7.6), (4.8, 5.8), 5.2)

        # Bridge signal wings with splinter shields
        add_box(bm, (0, -L * 0.155, z0 + 11.2), (22.0, 4.4, 1.45), bevel=0.1)
        add_box(bm, (0, -L * 0.135, z0 + 15.8), (15.2, 3.8, 1.2), bevel=0.1)

        add_rangefinder(bm, bm_dark, (0, -L * 0.12, z0 + 22.0), width=10.5, radius=0.72)
        add_rangefinder(bm, bm_dark, (0, -L * 0.185, z0 + 11.8), width=8.2, radius=0.62)

        # Massive raked single funnel with black cap & silver/dark grilles
        add_funnel(bm, bm_dark, (0, L * 0.02, z0 + 4.8), width=8.4, length=16.5, height=16.8, rake=0.06)

        # Hangars, cross-deck catapult & Arado Ar 196 floatplane!
        add_box(bm, (0, L * 0.08, z0 + 5.6), (B * 0.54, 13.0, 3.9), bevel=0.12)
        add_box(bm_dark, (0, -L * 0.038, z0 + 6.3), (B * 0.88, 2.5, 0.85))
        add_floatplane(bm, bm_dark, (4.2, -L * 0.038, z0 + 7.9), yaw=1.25)

        # Aft superstructure & aft director
        add_prism_tapered(bm, (0, L * 0.17, z0 + 7.0), (11.8, 16.2), (8.6, 11.4), 5.0)
        add_prism_tapered(bm, (0, L * 0.17, z0 + 11.4), (7.2, 8.4), (5.4, 6.2), 4.0)
        add_bridge_windows(bm_dark, (0, L * 0.17, 0), 6.2, 7.2, z0 + 12.6, 0.45)
        add_rangefinder(bm, bm_dark, (0, L * 0.18, z0 + 14.8), width=8.5, radius=0.65)

        add_mast_and_radar(bm, bm_dark, (0, L * 0.125, z0 + 9.8), height=25.0, tripod=True, yard_widths=(15.5, 9.8), german_radar=True)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.10, z0 + 21.8), height=14.5, tripod=False, yard_widths=(10.8, 6.2), german_radar=True)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (B * 0.34, L * 0.03, z0 + 4.8), crane_side=1.0)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (-B * 0.34, L * 0.03, z0 + 4.8), crane_side=-1.0)
        add_carley_rafts(bm_canvas, [(6.2, -L * 0.145, z0 + 7.2, 1), (-6.2, -L * 0.145, z0 + 7.2, -1), (5.6, L * 0.17, z0 + 7.0, 1), (-5.6, L * 0.17, z0 + 7.0, -1)])

    elif style == "prinz_eugen":
        add_prism_tapered(bm, (0, 1.5, z0 + 2.0), (B * 0.66, L * 0.44), (B * 0.56, L * 0.40), 4.0)
        add_cylinder(bm, (0, -L * 0.19, z0 + 5.8), 2.1, 1.95, 4.4, segs=16)
        add_prism_tapered(bm, (0, -L * 0.145, z0 + 6.5), (9.6, 16.2), (7.4, 12.0), 5.0)
        add_bridge_windows(bm_dark, (0, -L * 0.145, 0), 8.2, 13.5, z0 + 8.3, 0.48)
        add_prism_tapered(bm, (0, -L * 0.13, z0 + 11.3), (6.8, 9.6), (5.2, 7.2), 5.0)
        add_bridge_windows(bm_dark, (0, -L * 0.13, 0), 5.8, 8.2, z0 + 13.0, 0.44)
        add_prism_tapered(bm, (0, -L * 0.12, z0 + 15.5), (4.6, 5.8), (3.6, 4.4), 3.8)
        add_box(bm, (0, -L * 0.155, z0 + 9.6), (15.2, 3.4, 1.15), bevel=0.08)
        add_rangefinder(bm, bm_dark, (0, -L * 0.12, z0 + 18.6), width=7.5, radius=0.55)

        add_funnel(bm, bm_dark, (0, L * 0.01, z0 + 4.0), width=5.6, length=12.0, height=14.2, rake=0.08)
        add_box(bm, (0, L * 0.09, z0 + 4.4), (B * 0.56, 11.2, 3.3), bevel=0.1)
        add_box(bm_dark, (0, L * 0.055, z0 + 5.7), (B * 0.88, 2.0, 0.72))
        add_floatplane(bm, bm_dark, (0.0, L * 0.055, z0 + 7.1), yaw=1.15)

        add_prism_tapered(bm, (0, L * 0.17, z0 + 5.6), (8.4, 12.2), (6.0, 8.4), 3.8)
        add_rangefinder(bm, bm_dark, (0, L * 0.17, z0 + 8.8), width=6.5, radius=0.5)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.12, z0 + 7.5), height=21.0, tripod=True, yard_widths=(11.8, 7.2), german_radar=True)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.10, z0 + 18.2), height=12.5, tripod=False, yard_widths=(8.6, 5.0), german_radar=True)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (B * 0.34, L * 0.04, z0 + 4.0), crane_side=1.0)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (-B * 0.34, L * 0.04, z0 + 4.0), crane_side=-1.0)
        add_carley_rafts(bm_canvas, [(4.6, -L * 0.145, z0 + 6.5, 1), (-4.6, -L * 0.145, z0 + 6.5, -1)])

    elif style == "hood":
        add_prism_tapered(bm, (0, -2.0, z0 + 2.2), (B * 0.58, L * 0.44), (B * 0.51, L * 0.41), 4.4)
        # Forward Armored Conning Tower & Royal Navy Bridge
        add_cylinder(bm, (0, -L * 0.185, z0 + 6.2), 2.8, 2.5, 4.8, segs=16)
        add_prism_tapered(bm, (0, -L * 0.148, z0 + 6.8), (12.6, 18.2), (9.8, 13.8), 5.0)
        add_bridge_windows(bm_dark, (0, -L * 0.148, 0), 11.0, 15.5, z0 + 8.6, 0.52)
        add_prism_tapered(bm, (0, -L * 0.14, z0 + 11.5), (8.8, 11.8), (6.8, 8.5), 4.8)
        add_bridge_windows(bm_dark, (0, -L * 0.14, 0), 7.6, 9.8, z0 + 13.2, 0.50)
        add_box(bm, (0, -L * 0.158, z0 + 9.8), (19.6, 4.4, 1.3), bevel=0.1)
        add_box(bm, (0, -L * 0.148, z0 + 14.2), (13.0, 3.6, 1.1), bevel=0.08)

        add_mast_and_radar(bm, bm_dark, (0, -L * 0.12, z0 + 8.0), height=28.5, tripod=True, yard_widths=(16.5, 10.8), german_radar=False)
        add_rangefinder(bm, bm_dark, (0, -L * 0.12, z0 + 24.8), width=9.5, radius=0.65)

        # TWO iconic tall funnels with crisp black caps!
        add_funnel(bm, bm_dark, (0, -L * 0.02, z0 + 4.4), width=6.4, length=10.6, height=16.0, rake=0.03)
        add_funnel(bm, bm_dark, (0, L * 0.09, z0 + 4.4), width=6.4, length=10.6, height=15.6, rake=0.03)

        add_prism_tapered(bm, (0, L * 0.18, z0 + 5.6), (10.8, 14.2), (7.8, 10.0), 3.8)
        add_bridge_windows(bm_dark, (0, L * 0.18, 0), 8.6, 11.2, z0 + 6.8, 0.45)
        add_rangefinder(bm, bm_dark, (0, L * 0.18, z0 + 9.0), width=7.5, radius=0.58)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.21, z0 + 7.2), height=23.5, tripod=True, yard_widths=(12.2, 7.6), german_radar=False)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (B * 0.35, L * 0.035, z0 + 4.4), crane_side=1.0)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (-B * 0.35, L * 0.035, z0 + 4.4), crane_side=-1.0)
        add_carley_rafts(bm_canvas, [(6.0, -L * 0.148, z0 + 6.8, 1), (-6.0, -L * 0.148, z0 + 6.8, -1), (5.2, L * 0.18, z0 + 5.6, 1), (-5.2, L * 0.18, z0 + 5.6, -1)])

    elif style == "prince_of_wales":
        add_prism_tapered(bm, (0, 0.0, z0 + 2.4), (B * 0.63, L * 0.44), (B * 0.58, L * 0.42), 4.8)
        # Iconic boxy "Queen Anne's Mansions" KGV citadel bridge with crisp window strips & pom-pom director tubs
        add_box(bm, (0, -L * 0.13, z0 + 8.6), (14.4, 18.6, 8.2), bevel=0.28)
        add_bridge_windows(bm_dark, (0, -L * 0.13, 0), 14.4, 18.6, z0 + 11.4, 0.56)
        add_box(bm, (0, -L * 0.13, z0 + 14.9), (11.6, 13.6, 4.8), bevel=0.24)
        add_bridge_windows(bm_dark, (0, -L * 0.13, 0), 11.6, 13.6, z0 + 16.4, 0.52)
        add_box(bm, (0, -L * 0.15, z0 + 11.4), (20.2, 4.5, 1.35), bevel=0.1)
        add_rangefinder(bm, bm_dark, (0, -L * 0.14, z0 + 18.6), width=9.2, radius=0.65)

        add_mast_and_radar(bm, bm_dark, (0, -L * 0.07, z0 + 10.5), height=24.5, tripod=True, yard_widths=(14.8, 9.2), german_radar=False)
        add_funnel(bm, bm_dark, (0, -L * 0.01, z0 + 4.6), width=5.7, length=9.0, height=15.4, rake=0.0)
        add_funnel(bm, bm_dark, (0, L * 0.12, z0 + 4.6), width=5.5, length=8.6, height=15.0, rake=0.0)

        # Amidships hangar, cross-deck catapult & Supermarine Walrus amphibian!
        add_box(bm, (0, L * 0.055, z0 + 5.8), (B * 0.58, 11.4, 4.2), bevel=0.12)
        add_box(bm_dark, (0, L * 0.055, z0 + 8.2), (B * 0.90, 2.3, 0.8))
        add_floatplane(bm, bm_dark, (-3.5, L * 0.055, z0 + 9.6), yaw=-1.2)

        add_box(bm, (0, L * 0.19, z0 + 7.2), (10.4, 11.6, 5.2), bevel=0.2)
        add_bridge_windows(bm_dark, (0, L * 0.19, 0), 10.4, 11.6, z0 + 8.8, 0.48)
        add_rangefinder(bm, bm_dark, (0, L * 0.19, z0 + 11.4), width=7.8, radius=0.58)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.22, z0 + 9.5), height=21.5, tripod=True, yard_widths=(11.8, 7.2), german_radar=False)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (B * 0.36, L * 0.055, z0 + 4.8), crane_side=1.0)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (-B * 0.36, L * 0.055, z0 + 4.8), crane_side=-1.0)
        add_carley_rafts(bm_canvas, [(7.2, -L * 0.13, z0 + 8.2, 1), (-7.2, -L * 0.13, z0 + 8.2, -1), (5.2, L * 0.19, z0 + 7.0, 1), (-5.2, L * 0.19, z0 + 7.0, -1)])

    elif style == "graf_spee":
        # Deutschland-class pocket battleship: tall narrow armored tabular pagoda-tower foremast + single upright central funnel!
        add_prism_tapered(bm, (0, 0.0, z0 + 2.0), (B * 0.62, L * 0.42), (B * 0.54, L * 0.38), 4.0)
        add_prism_tapered(bm, (0, -L * 0.13, z0 + 7.2), (8.2, 11.2), (6.6, 8.6), 6.8)
        add_bridge_windows(bm_dark, (0, -L * 0.13, 0), 7.4, 9.8, z0 + 9.6, 0.50)
        add_prism_tapered(bm, (0, -L * 0.13, z0 + 13.8), (6.2, 7.6), (5.0, 6.2), 6.6)
        add_bridge_windows(bm_dark, (0, -L * 0.13, 0), 5.6, 6.8, z0 + 16.0, 0.46)
        add_box(bm, (0, -L * 0.14, z0 + 10.6), (14.4, 3.2, 1.1), bevel=0.08)
        add_rangefinder(bm, bm_dark, (0, -L * 0.13, z0 + 18.6), width=9.4, radius=0.62)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.11, z0 + 17.5), height=11.0, tripod=False, yard_widths=(9.2, 5.4), german_radar=True)
        add_funnel(bm, bm_dark, (0, L * 0.03, z0 + 4.0), width=5.8, length=10.6, height=14.6, rake=0.02)
        add_box(bm_dark, (0, L * 0.10, z0 + 5.2), (B * 0.85, 2.0, 0.7))
        add_floatplane(bm, bm_dark, (0.0, L * 0.10, z0 + 6.7), yaw=1.2)
        add_prism_tapered(bm, (0, L * 0.18, z0 + 5.6), (7.6, 10.0), (5.6, 7.2), 3.6)
        add_rangefinder(bm, bm_dark, (0, L * 0.18, z0 + 8.6), width=6.6, radius=0.48)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.15, z0 + 7.2), height=17.0, tripod=False, yard_widths=(9.0, 5.2), german_radar=True)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (B * 0.34, L * 0.03, z0 + 4.0), crane_side=1.0)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (-B * 0.34, L * 0.03, z0 + 4.0), crane_side=-1.0)

    elif style == "exeter":
        # York-class heavy cruiser: boxy modernized British bridge + TWO slender upright funnels!
        add_prism_tapered(bm, (0, 0.0, z0 + 1.8), (B * 0.62, L * 0.44), (B * 0.54, L * 0.40), 3.6)
        add_box(bm, (0, -L * 0.12, z0 + 6.4), (8.6, 12.2, 5.6), bevel=0.18)
        add_bridge_windows(bm_dark, (0, -L * 0.12, 0), 8.6, 12.2, z0 + 8.4, 0.46)
        add_box(bm, (0, -L * 0.12, z0 + 10.6), (6.6, 8.6, 3.2), bevel=0.14)
        add_rangefinder(bm, bm_dark, (0, -L * 0.12, z0 + 13.4), width=6.8, radius=0.48)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.08, z0 + 7.5), height=21.0, tripod=True, yard_widths=(11.2, 6.8), german_radar=False)
        add_funnel(bm, bm_dark, (0, -L * 0.01, z0 + 3.6), width=4.4, length=7.6, height=13.2, rake=0.0)
        add_funnel(bm, bm_dark, (0, L * 0.11, z0 + 3.6), width=4.2, length=7.2, height=12.8, rake=0.0)
        add_box(bm_dark, (0, L * 0.05, z0 + 4.8), (B * 0.86, 1.8, 0.65))
        add_floatplane(bm, bm_dark, (0.0, L * 0.05, z0 + 6.1), yaw=1.1)
        add_box(bm, (0, L * 0.19, z0 + 4.8), (6.8, 8.2, 3.2), bevel=0.14)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.21, z0 + 6.4), height=18.0, tripod=True, yard_widths=(9.6, 5.8), german_radar=False)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (B * 0.34, L * 0.05, z0 + 3.6), crane_side=1.0)

    elif style == "ajax":
        # Leander-class light cruiser: streamlined bridge + iconic SINGLE wide oval trunked funnel!
        add_prism_tapered(bm, (0, 0.0, z0 + 1.7), (B * 0.60, L * 0.42), (B * 0.52, L * 0.38), 3.4)
        add_prism_tapered(bm, (0, -L * 0.12, z0 + 5.8), (8.0, 11.4), (6.0, 8.2), 5.0)
        add_bridge_windows(bm_dark, (0, -L * 0.12, 0), 7.0, 9.8, z0 + 7.6, 0.44)
        add_rangefinder(bm, bm_dark, (0, -L * 0.12, z0 + 10.0), width=6.2, radius=0.45)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.08, z0 + 6.8), height=20.5, tripod=True, yard_widths=(10.5, 6.2), german_radar=False)
        add_funnel(bm, bm_dark, (0, L * 0.02, z0 + 3.4), width=5.6, length=12.4, height=13.5, rake=0.05)
        add_box(bm_dark, (0, L * 0.10, z0 + 4.5), (B * 0.84, 1.8, 0.6))
        add_floatplane(bm, bm_dark, (0.0, L * 0.10, z0 + 5.8), yaw=-1.15)
        add_box(bm, (0, L * 0.17, z0 + 4.6), (6.4, 7.6, 3.0), bevel=0.14)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.19, z0 + 6.0), height=17.5, tripod=False, yard_widths=(8.8, 5.2), german_radar=False)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (B * 0.34, L * 0.04, z0 + 3.4), crane_side=1.0)

    elif style == "warspite":
        # Modernized Queen Elizabeth-class: towering "Queen Anne's Mansions" citadel tower + single thick trunked funnel + twin hangars!
        add_prism_tapered(bm, (0, 0.0, z0 + 2.3), (B * 0.60, L * 0.42), (B * 0.55, L * 0.40), 4.6)
        add_box(bm, (0, -L * 0.12, z0 + 9.2), (14.6, 17.8, 9.6), bevel=0.30)
        add_bridge_windows(bm_dark, (0, -L * 0.12, 0), 14.6, 17.8, z0 + 12.2, 0.58)
        add_box(bm, (0, -L * 0.12, z0 + 16.2), (11.6, 13.0, 5.0), bevel=0.22)
        add_bridge_windows(bm_dark, (0, -L * 0.12, 0), 11.6, 13.0, z0 + 17.6, 0.52)
        add_box(bm, (0, -L * 0.14, z0 + 12.4), (20.4, 4.4, 1.4), bevel=0.10)
        add_rangefinder(bm, bm_dark, (0, -L * 0.12, z0 + 20.4), width=10.2, radius=0.68)
        # Single iconic thick trunked funnel closely behind bridge
        add_funnel(bm, bm_dark, (0, L * 0.01, z0 + 4.6), width=8.2, length=14.0, height=16.2, rake=0.02)
        # Prominent twin midships aircraft hangars + cross-deck catapult
        add_box(bm, (0, L * 0.08, z0 + 6.4), (B * 0.58, 12.6, 4.6), bevel=0.14)
        add_box(bm_dark, (0, L * 0.08, z0 + 9.0), (B * 0.90, 2.2, 0.78))
        add_floatplane(bm, bm_dark, (3.2, L * 0.08, z0 + 10.4), yaw=1.18)
        add_box(bm, (0, L * 0.15, z0 + 6.8), (10.2, 10.4, 4.6), bevel=0.18)
        add_rangefinder(bm, bm_dark, (0, L * 0.15, z0 + 10.6), width=7.6, radius=0.56)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.13, z0 + 9.2), height=23.5, tripod=True, yard_widths=(14.0, 8.6), german_radar=False)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (B * 0.35, L * 0.08, z0 + 4.6), crane_side=1.0)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (-B * 0.35, L * 0.08, z0 + 4.6), crane_side=-1.0)
        add_carley_rafts(bm_canvas, [(7.3, -L * 0.12, z0 + 8.6, 1), (-7.3, -L * 0.12, z0 + 8.6, -1)])

    elif style in ("gloucester", "belfast"):
        # Town/Edinburgh-class light cruisers: blocky forward bridge + large midships hangar pushing TWO raked funnels AFT!
        add_prism_tapered(bm, (0, 2.0, z0 + 2.0), (B * 0.64, L * 0.46), (B * 0.56, L * 0.42), 4.0)
        add_box(bm, (0, -L * 0.135, z0 + 7.2), (10.2, 14.0, 6.4), bevel=0.22)
        add_bridge_windows(bm_dark, (0, -L * 0.135, 0), 10.2, 14.0, z0 + 9.4, 0.48)
        add_box(bm, (0, -L * 0.135, z0 + 11.8), (7.6, 9.6, 3.4), bevel=0.16)
        add_rangefinder(bm, bm_dark, (0, -L * 0.135, z0 + 14.8), width=7.4, radius=0.52)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.09, z0 + 8.4), height=22.0, tripod=True, yard_widths=(12.0, 7.4), german_radar=False)
        # Signature midships aircraft hangar between bridge and aft-shifted funnels
        add_box(bm, (0, -L * 0.03, z0 + 5.6), (B * 0.60, 12.0, 3.8), bevel=0.12)
        add_box(bm_dark, (0, -L * 0.03, z0 + 7.8), (B * 0.88, 2.0, 0.7))
        add_floatplane(bm, bm_dark, (-2.5, -L * 0.03, z0 + 9.1), yaw=-1.2)
        add_funnel(bm, bm_dark, (0, L * 0.04, z0 + 4.0), width=4.8, length=8.8, height=13.8, rake=0.07)
        add_funnel(bm, bm_dark, (0, L * 0.145, z0 + 4.0), width=4.6, length=8.4, height=13.2, rake=0.07)
        add_box(bm, (0, L * 0.195, z0 + 5.4), (7.6, 8.8, 3.4), bevel=0.14)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.21, z0 + 7.2), height=19.0, tripod=True, yard_widths=(10.2, 6.2), german_radar=False)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (B * 0.35, L * 0.04, z0 + 4.0), crane_side=1.0)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (-B * 0.35, L * 0.04, z0 + 4.0), crane_side=-1.0)

    elif style == "giulio_cesare":
        # Italian Conte di Cavour-class: unmistakable tall CONICAL Pugliese director tower + two close-set raked funnels!
        add_prism_tapered(bm, (0, 0.0, z0 + 2.2), (B * 0.58, L * 0.40), (B * 0.52, L * 0.36), 4.4)
        # Conical Italian armored bridge tower
        add_cylinder(bm, (0, -L * 0.115, z0 + 8.6), 5.8, 4.0, 9.2, segs=20)
        add_bridge_windows(bm_dark, (0, -L * 0.115, 0), 9.6, 9.6, z0 + 10.6, 0.50)
        add_cylinder(bm, (0, -L * 0.115, z0 + 15.8), 3.8, 2.6, 5.8, segs=18)
        add_box(bm, (0, -L * 0.125, z0 + 11.4), (16.2, 3.6, 1.2), bevel=0.10)
        add_rangefinder(bm, bm_dark, (0, -L * 0.115, z0 + 20.0), width=9.6, radius=0.66)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.085, z0 + 14.0), height=15.0, tripod=False, yard_widths=(11.5, 6.8), german_radar=False)
        # Two closely spaced raked Italian funnels
        add_funnel(bm, bm_dark, (0, -L * 0.015, z0 + 4.4), width=5.6, length=8.8, height=15.2, rake=0.07)
        add_funnel(bm, bm_dark, (0, L * 0.068, z0 + 4.4), width=5.4, length=8.4, height=14.6, rake=0.07)
        add_prism_tapered(bm, (0, L * 0.14, z0 + 6.0), (9.4, 10.6), (6.8, 7.6), 3.8)
        add_rangefinder(bm, bm_dark, (0, L * 0.14, z0 + 9.2), width=7.2, radius=0.52)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.16, z0 + 7.8), height=18.5, tripod=True, yard_widths=(10.5, 6.2), german_radar=False)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (B * 0.34, L * 0.03, z0 + 4.4), crane_side=1.0)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (-B * 0.34, L * 0.03, z0 + 4.4), crane_side=-1.0)

    elif style == "zara":
        # Italian Zara-class heavy cruiser: conical Italian tower bridge + two widely spaced raked funnels + bow catapult!
        add_prism_tapered(bm, (0, 0.0, z0 + 1.9), (B * 0.62, L * 0.44), (B * 0.54, L * 0.40), 3.8)
        add_cylinder(bm, (0, -L * 0.135, z0 + 7.2), 4.6, 3.2, 7.4, segs=18)
        add_bridge_windows(bm_dark, (0, -L * 0.135, 0), 7.8, 7.8, z0 + 8.8, 0.46)
        add_cylinder(bm, (0, -L * 0.135, z0 + 13.0), 3.0, 2.2, 4.4, segs=16)
        add_rangefinder(bm, bm_dark, (0, -L * 0.135, z0 + 16.4), width=7.8, radius=0.54)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.10, z0 + 11.5), height=14.5, tripod=False, yard_widths=(10.2, 6.0), german_radar=False)
        add_funnel(bm, bm_dark, (0, -L * 0.03, z0 + 3.8), width=4.6, length=8.4, height=13.4, rake=0.06)
        add_funnel(bm, bm_dark, (0, L * 0.115, z0 + 3.8), width=4.4, length=8.0, height=12.8, rake=0.06)
        add_box(bm_dark, (0, -L * 0.40, z0 + 2.8), (2.2, 16.0, 0.7))
        add_floatplane(bm, bm_dark, (0.0, -L * 0.40, z0 + 4.2), yaw=0.0)
        add_prism_tapered(bm, (0, L * 0.175, z0 + 5.2), (7.2, 8.8), (5.2, 6.4), 3.2)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.19, z0 + 6.8), height=16.5, tripod=False, yard_widths=(9.0, 5.4), german_radar=False)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (B * 0.34, L * 0.04, z0 + 3.8), crane_side=1.0)

    elif style == "massachusetts":
        # US Navy South Dakota-class: ultra-compact muscular hull + towering US pyramidal bridge merged with single trunked funnel + giant SK radar!
        add_prism_tapered(bm, (0, 0.0, z0 + 2.4), (B * 0.56, L * 0.38), (B * 0.50, L * 0.34), 4.8)
        # Towering US pyramidal citadel bridge
        add_prism_tapered(bm, (0, -L * 0.075, z0 + 8.4), (13.6, 17.0), (10.6, 13.0), 7.6)
        add_bridge_windows(bm_dark, (0, -L * 0.075, 0), 12.2, 15.0, z0 + 10.6, 0.56)
        add_prism_tapered(bm, (0, -L * 0.075, z0 + 15.0), (9.8, 12.0), (7.2, 8.6), 6.2)
        add_bridge_windows(bm_dark, (0, -L * 0.075, 0), 8.6, 10.4, z0 + 16.8, 0.50)
        add_prism_tapered(bm, (0, -L * 0.075, z0 + 20.6), (6.6, 7.8), (4.6, 5.4), 5.4)
        add_box(bm, (0, -L * 0.095, z0 + 12.4), (19.6, 4.0, 1.35), bevel=0.10)
        # Mk.38 main director + massive rectangular US SK air-search radar frame
        add_rangefinder(bm, bm_dark, (0, -L * 0.08, z0 + 24.4), width=10.4, radius=0.70)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.06, z0 + 23.6), height=14.0, tripod=False, yard_widths=(12.6, 7.6), german_radar=False)
        add_box(bm_dark, (0, -L * 0.06, z0 + 34.5), (7.6, 0.65, 5.2))
        # Iconic South Dakota single funnel merged directly behind the tower bridge!
        add_funnel(bm, bm_dark, (0, L * 0.015, z0 + 5.8), width=7.4, length=12.2, height=16.8, rake=0.05)
        add_prism_tapered(bm, (0, L * 0.11, z0 + 7.2), (10.6, 12.4), (7.6, 8.8), 5.2)
        add_rangefinder(bm, bm_dark, (0, L * 0.11, z0 + 11.4), width=8.6, radius=0.60)
        # Stern Kingfisher floatplanes on twin quarterdeck catapults
        add_box(bm_dark, (B * 0.28, L * 0.42, z0 + 2.2), (2.2, 14.0, 0.7))
        add_floatplane(bm, bm_dark, (B * 0.28, L * 0.42, z0 + 3.6), yaw=0.35)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (B * 0.34, L * 0.06, z0 + 4.8), crane_side=1.0)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (-B * 0.34, L * 0.06, z0 + 4.8), crane_side=-1.0)

    elif style == "tuscaloosa":
        # US Navy New Orleans-class heavy cruiser: twin raked funnels + elevated midships hangar & twin side catapults!
        add_prism_tapered(bm, (0, 0.0, z0 + 1.9), (B * 0.62, L * 0.44), (B * 0.54, L * 0.40), 3.8)
        add_prism_tapered(bm, (0, -L * 0.13, z0 + 6.4), (8.6, 12.0), (6.4, 8.6), 5.6)
        add_bridge_windows(bm_dark, (0, -L * 0.13, 0), 7.6, 10.4, z0 + 8.4, 0.46)
        add_rangefinder(bm, bm_dark, (0, -L * 0.13, z0 + 11.2), width=7.2, radius=0.50)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.095, z0 + 8.6), height=19.5, tripod=True, yard_widths=(11.2, 6.8), german_radar=False)
        add_funnel(bm, bm_dark, (0, -L * 0.025, z0 + 3.8), width=4.4, length=7.6, height=13.2, rake=0.06)
        # Signature USN elevated midships aircraft hangar between the two funnels!
        add_box(bm, (0, L * 0.04, z0 + 5.8), (B * 0.60, 11.4, 4.2), bevel=0.14)
        add_box(bm_dark, (B * 0.34, L * 0.04, z0 + 8.0), (8.0, 2.0, 0.65))
        add_floatplane(bm, bm_dark, (B * 0.32, L * 0.04, z0 + 9.2), yaw=1.35)
        add_funnel(bm, bm_dark, (0, L * 0.115, z0 + 3.8), width=4.2, length=7.4, height=12.6, rake=0.06)
        add_prism_tapered(bm, (0, L * 0.18, z0 + 5.4), (7.2, 8.4), (5.2, 6.2), 3.4)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.195, z0 + 7.0), height=16.5, tripod=False, yard_widths=(9.0, 5.4), german_radar=False)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (-B * 0.34, L * 0.04, z0 + 3.8), crane_side=-1.0)

    elif style == "jean_bart":
        # French Richelieu-class: ALL-FORWARD main battery + tall French tower bridge + iconic swept-back French "MACK" (combined funnel-mast)!
        add_prism_tapered(bm, (0, L * 0.07, z0 + 2.4), (B * 0.58, L * 0.44), (B * 0.52, L * 0.40), 4.8)
        # Tall French bridge citadel set amidships (behind the 2 massive forward quad 380mm turrets!)
        add_prism_tapered(bm, (0, -L * 0.025, z0 + 8.6), (12.6, 16.4), (9.8, 12.6), 7.8)
        add_bridge_windows(bm_dark, (0, -L * 0.025, 0), 11.2, 14.4, z0 + 10.8, 0.54)
        add_prism_tapered(bm, (0, -L * 0.025, z0 + 15.6), (8.8, 11.0), (6.4, 7.8), 6.6)
        add_bridge_windows(bm_dark, (0, -L * 0.025, 0), 7.6, 9.4, z0 + 17.6, 0.48)
        add_prism_tapered(bm, (0, -L * 0.025, z0 + 21.8), (5.6, 6.6), (4.0, 4.8), 6.0)
        add_rangefinder(bm, bm_dark, (0, -L * 0.025, z0 + 25.8), width=10.6, radius=0.70)
        add_rangefinder(bm, bm_dark, (0, -L * 0.025, z0 + 21.2), width=8.6, radius=0.58)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.015, z0 + 25.0), height=11.5, tripod=False, yard_widths=(11.0, 6.5), german_radar=False)
        # Iconic heavily swept-back French MACK (combined angled funnel + aft mast)!
        add_funnel(bm, bm_dark, (0, L * 0.085, z0 + 5.2), width=6.8, length=12.4, height=18.2, rake=0.22)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.145, z0 + 10.5), height=19.0, tripod=False, yard_widths=(12.2, 7.2), german_radar=False)
        add_box(bm, (0, L * 0.16, z0 + 6.4), (10.4, 14.0, 4.4), bevel=0.14)
        add_box(bm_dark, (0, L * 0.42, z0 + 2.4), (2.2, 16.0, 0.7))
        add_floatplane(bm, bm_dark, (0.0, L * 0.42, z0 + 3.8), yaw=0.0)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (B * 0.34, L * 0.06, z0 + 4.8), crane_side=1.0)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (-B * 0.34, L * 0.06, z0 + 4.8), crane_side=-1.0)

    elif style == "primauguet":
        # French Duguay-Trouin-class fast light cruiser: razor-sharp bow + tripod foremast + TWO slender raked funnels!
        add_prism_tapered(bm, (0, 0.0, z0 + 1.6), (B * 0.58, L * 0.42), (B * 0.50, L * 0.38), 3.2)
        add_prism_tapered(bm, (0, -L * 0.13, z0 + 5.4), (7.2, 10.4), (5.4, 7.4), 4.6)
        add_bridge_windows(bm_dark, (0, -L * 0.13, 0), 6.2, 8.8, z0 + 7.0, 0.42)
        add_rangefinder(bm, bm_dark, (0, -L * 0.13, z0 + 9.4), width=5.8, radius=0.42)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.095, z0 + 6.4), height=20.0, tripod=True, yard_widths=(10.0, 6.0), german_radar=False)
        add_funnel(bm, bm_dark, (0, -L * 0.02, z0 + 3.2), width=4.0, length=7.0, height=13.0, rake=0.08)
        add_funnel(bm, bm_dark, (0, L * 0.10, z0 + 3.2), width=3.9, length=6.8, height=12.4, rake=0.08)
        add_box(bm, (0, L * 0.175, z0 + 4.4), (5.8, 7.2, 2.8), bevel=0.12)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.195, z0 + 5.8), height=16.0, tripod=False, yard_widths=(8.4, 5.0), german_radar=False)

    elif style == "scharnhorst":
        # Scharnhorst-class fast battleship: dramatic Atlantic clipper bow, German tower mast, single tall raked funnel, aft tripod mainmast!
        add_prism_tapered(bm, (0, 1.5, z0 + 2.3), (B * 0.60, L * 0.42), (B * 0.54, L * 0.38), 4.6)
        add_cylinder(bm, (0, -L * 0.175, z0 + 6.4), 2.6, 2.4, 4.8, segs=16)
        add_prism_tapered(bm, (0, -L * 0.13, z0 + 7.2), (11.6, 16.4), (9.0, 12.2), 5.6)
        add_bridge_windows(bm_dark, (0, -L * 0.13, 0), 10.2, 14.0, z0 + 9.2, 0.52)
        add_prism_tapered(bm, (0, -L * 0.12, z0 + 12.6), (8.2, 10.6), (6.2, 7.8), 5.6)
        add_bridge_windows(bm_dark, (0, -L * 0.12, 0), 7.2, 9.0, z0 + 14.6, 0.48)
        add_prism_tapered(bm, (0, -L * 0.115, z0 + 17.6), (5.6, 6.8), (4.2, 5.0), 4.8)
        add_box(bm, (0, -L * 0.14, z0 + 10.8), (18.6, 3.8, 1.3), bevel=0.10)
        add_rangefinder(bm, bm_dark, (0, -L * 0.115, z0 + 21.4), width=9.8, radius=0.66)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.095, z0 + 21.0), height=13.5, tripod=False, yard_widths=(10.2, 5.8), german_radar=True)
        add_funnel(bm, bm_dark, (0, L * 0.02, z0 + 4.6), width=7.4, length=14.4, height=16.0, rake=0.07)
        add_box(bm, (0, L * 0.10, z0 + 5.4), (B * 0.54, 12.4, 3.8), bevel=0.12)
        add_box(bm_dark, (0, L * 0.10, z0 + 7.5), (B * 0.86, 2.2, 0.75))
        add_floatplane(bm, bm_dark, (2.6, L * 0.10, z0 + 8.8), yaw=1.15)
        add_prism_tapered(bm, (0, L * 0.165, z0 + 6.4), (9.8, 12.4), (7.2, 8.6), 4.4)
        add_rangefinder(bm, bm_dark, (0, L * 0.165, z0 + 10.2), width=7.8, radius=0.56)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.145, z0 + 9.2), height=23.5, tripod=True, yard_widths=(13.8, 8.4), german_radar=True)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (B * 0.34, L * 0.03, z0 + 4.6), crane_side=1.0)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (-B * 0.34, L * 0.03, z0 + 4.6), crane_side=-1.0)

    elif style == "z29":
        # Type 1936A Narvik Heavy Destroyer: compact sleek hull, low bridge, TWO raked destroyer funnels!
        add_prism_tapered(bm, (0, -L * 0.15, z0 + 3.0), (6.4, 12.0), (5.0, 8.6), 4.4)
        add_bridge_windows(bm_dark, (0, -L * 0.15, 0), 5.6, 10.0, z0 + 4.6, 0.42)
        add_rangefinder(bm, bm_dark, (0, -L * 0.15, z0 + 6.4), width=4.2, radius=0.35)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.10, z0 + 4.8), height=14.5, tripod=False, yard_widths=(6.6, 4.0), german_radar=True)
        add_funnel(bm, bm_dark, (0, -L * 0.04, z0 + 2.2), width=3.2, length=6.2, height=9.2, rake=0.09)
        add_funnel(bm, bm_dark, (0, L * 0.08, z0 + 1.8), width=2.9, length=5.4, height=7.8, rake=0.09)
        add_box(bm, (0, L * 0.16, z0 + 2.4), (5.0, 7.6, 2.2), bevel=0.10)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.18, z0 + 3.6), height=11.0, tripod=False, yard_widths=(5.2, 3.0), german_radar=True)

    elif style == "duke_of_york":
        # HMS Duke of York (1943 Arctic refit): KGV citadel bridge + prominent 1943 Type 273/284 centimetric radar arrays + twin funnels!
        add_prism_tapered(bm, (0, 0.0, z0 + 2.4), (B * 0.63, L * 0.44), (B * 0.58, L * 0.42), 4.8)
        add_box(bm, (0, -L * 0.13, z0 + 8.6), (14.4, 18.6, 8.2), bevel=0.28)
        add_bridge_windows(bm_dark, (0, -L * 0.13, 0), 14.4, 18.6, z0 + 11.4, 0.56)
        add_box(bm, (0, -L * 0.13, z0 + 14.9), (11.6, 13.6, 4.8), bevel=0.24)
        add_bridge_windows(bm_dark, (0, -L * 0.13, 0), 11.6, 13.6, z0 + 16.4, 0.52)
        add_box(bm, (0, -L * 0.15, z0 + 11.4), (20.6, 4.6, 1.35), bevel=0.10)
        add_rangefinder(bm, bm_dark, (0, -L * 0.14, z0 + 18.8), width=9.6, radius=0.66)
        # 1943 centimetric radar lantern atop bridge
        add_cylinder(bm_dark, (0, -L * 0.11, z0 + 19.6), 1.4, 1.4, 2.2, segs=12)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.07, z0 + 10.5), height=25.5, tripod=True, yard_widths=(15.2, 9.6), german_radar=False)
        add_funnel(bm, bm_dark, (0, -L * 0.01, z0 + 4.6), width=5.7, length=9.0, height=15.4, rake=0.0)
        add_funnel(bm, bm_dark, (0, L * 0.12, z0 + 4.6), width=5.5, length=8.6, height=15.0, rake=0.0)
        add_box(bm, (0, L * 0.055, z0 + 5.8), (B * 0.58, 11.4, 4.2), bevel=0.12)
        add_box(bm, (0, L * 0.19, z0 + 7.2), (10.4, 11.6, 5.2), bevel=0.20)
        add_bridge_windows(bm_dark, (0, L * 0.19, 0), 10.4, 11.6, z0 + 8.8, 0.48)
        add_rangefinder(bm, bm_dark, (0, L * 0.19, z0 + 11.4), width=8.0, radius=0.58)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.22, z0 + 9.5), height=22.0, tripod=True, yard_widths=(12.2, 7.6), german_radar=False)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (B * 0.36, L * 0.055, z0 + 4.8), crane_side=1.0)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (-B * 0.36, L * 0.055, z0 + 4.8), crane_side=-1.0)

    elif style == "malaya":
        # HMS Malaya (QE-class with tripod foremast & compact bridge distinct from Warspite's massive tower!)
        add_prism_tapered(bm, (0, 0.0, z0 + 2.2), (B * 0.60, L * 0.42), (B * 0.54, L * 0.38), 4.4)
        add_prism_tapered(bm, (0, -L * 0.13, z0 + 7.4), (11.4, 14.0), (8.6, 10.6), 6.2)
        add_bridge_windows(bm_dark, (0, -L * 0.13, 0), 10.2, 12.2, z0 + 9.6, 0.52)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.11, z0 + 8.0), height=25.0, tripod=True, yard_widths=(14.5, 9.0), german_radar=False)
        add_rangefinder(bm, bm_dark, (0, -L * 0.11, z0 + 22.8), width=9.2, radius=0.62)
        add_funnel(bm, bm_dark, (0, L * 0.01, z0 + 4.4), width=7.8, length=13.5, height=15.8, rake=0.02)
        add_box(bm, (0, L * 0.09, z0 + 5.8), (B * 0.54, 11.0, 3.8), bevel=0.12)
        add_box(bm_dark, (0, L * 0.09, z0 + 8.0), (B * 0.88, 2.0, 0.7))
        add_floatplane(bm, bm_dark, (-2.8, L * 0.09, z0 + 9.4), yaw=-1.15)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.15, z0 + 7.5), height=20.0, tripod=True, yard_widths=(11.0, 6.8), german_radar=False)

    elif style == "county_cruiser":
        # HMS Norfolk / Suffolk (County-class heavy cruiser): iconic HIGH FLUSH FREEBOARD + THREE TALL UPRIGHT FUNNELS!
        add_prism_tapered(bm, (0, 0.0, z0 + 2.0), (B * 0.62, L * 0.46), (B * 0.54, L * 0.42), 4.0)
        add_box(bm, (0, -L * 0.15, z0 + 7.0), (9.6, 13.0, 6.0), bevel=0.20)
        add_bridge_windows(bm_dark, (0, -L * 0.15, 0), 9.6, 13.0, z0 + 9.2, 0.48)
        add_rangefinder(bm, bm_dark, (0, -L * 0.15, z0 + 11.4), width=7.4, radius=0.52)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.11, z0 + 8.0), height=22.5, tripod=True, yard_widths=(12.2, 7.2), german_radar=False)
        # Signature THREE tall slightly raked County-class funnels!
        add_funnel(bm, bm_dark, (0, -L * 0.045, z0 + 4.0), width=4.4, length=7.2, height=15.0, rake=0.04)
        add_funnel(bm, bm_dark, (0,  L * 0.035, z0 + 4.0), width=4.4, length=7.2, height=14.8, rake=0.04)
        add_funnel(bm, bm_dark, (0,  L * 0.115, z0 + 4.0), width=4.2, length=7.0, height=14.4, rake=0.04)
        add_box(bm, (0, L * 0.185, z0 + 5.2), (7.6, 8.8, 3.4), bevel=0.14)
        add_mast_and_radar(bm, bm_dark, (0, L * 0.205, z0 + 7.0), height=19.5, tripod=True, yard_widths=(10.2, 6.0), german_radar=False)
        add_boats_rafts_and_crane(bm, bm_canvas, bm_dark, (B * 0.34, L * 0.04, z0 + 4.0), crane_side=1.0)

    elif style == "wichita":
        # USS Wichita (CA-45): flush-deck hull, twin raked funnels, stern aircraft hangar/catapults!
        add_prism_tapered(bm, (0, 0.0, z0 + 2.0), (B * 0.60, L * 0.42), (B * 0.52, L * 0.38), 4.0)
        add_prism_tapered(bm, (0, -L * 0.125, z0 + 6.8), (9.0, 12.6), (6.6, 8.8), 6.0)
        add_bridge_windows(bm_dark, (0, -L * 0.125, 0), 8.0, 10.8, z0 + 9.0, 0.48)
        add_rangefinder(bm, bm_dark, (0, -L * 0.125, z0 + 11.8), width=7.6, radius=0.52)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.085, z0 + 8.8), height=19.5, tripod=False, yard_widths=(11.0, 6.4), german_radar=False)
        add_funnel(bm, bm_dark, (0, -L * 0.015, z0 + 4.0), width=4.6, length=8.0, height=13.4, rake=0.06)
        add_funnel(bm, bm_dark, (0,  L * 0.095, z0 + 4.0), width=4.4, length=7.6, height=12.8, rake=0.06)
        add_prism_tapered(bm, (0, L * 0.165, z0 + 5.6), (7.6, 8.8), (5.6, 6.4), 3.6)
        add_box(bm_dark, (B * 0.25, L * 0.41, z0 + 1.8), (1.8, 12.0, 0.6))
        add_floatplane(bm, bm_dark, (B * 0.25, L * 0.41, z0 + 3.0), yaw=0.25)

    elif style == "tribal_dd":
        # HMS Nubian (Tribal-class heavy destroyer): two raked funnels + low wide bridge!
        add_prism_tapered(bm, (0, -L * 0.12, z0 + 2.8), (6.2, 11.4), (4.8, 8.0), 4.0)
        add_bridge_windows(bm_dark, (0, -L * 0.12, 0), 5.4, 9.4, z0 + 4.2, 0.40)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.08, z0 + 4.4), height=14.0, tripod=True, yard_widths=(6.2, 3.8), german_radar=False)
        add_funnel(bm, bm_dark, (0, -L * 0.02, z0 + 2.0), width=3.1, length=6.0, height=8.8, rake=0.08)
        add_funnel(bm, bm_dark, (0,  L * 0.085, z0 + 1.6), width=2.8, length=5.2, height=7.4, rake=0.08)
        add_box(bm, (0, L * 0.16, z0 + 2.0), (4.6, 6.6, 2.0), bevel=0.08)

    elif style == "italian_dd":
        # RN Maestrale (Italian speed-demon destroyer): compact conical bridge + SINGLE wide raked central funnel!
        add_cylinder(bm, (0, -L * 0.14, z0 + 2.8), 3.0, 2.3, 4.4, segs=14)
        add_bridge_windows(bm_dark, (0, -L * 0.14, 0), 5.0, 5.0, z0 + 4.2, 0.38)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.10, z0 + 4.4), height=13.5, tripod=False, yard_widths=(5.6, 3.4), german_radar=False)
        add_funnel(bm, bm_dark, (0, -L * 0.01, z0 + 2.0), width=3.6, length=8.0, height=9.2, rake=0.10)
        add_box(bm, (0, L * 0.14, z0 + 2.0), (4.4, 6.2, 2.0), bevel=0.08)

    elif style == "usn_dd":
        # USS Wilkes / Fletcher-style US destroyer: compact bridge + TWO tall raked funnels + centerline torpedo banks!
        add_box(bm, (0, -L * 0.12, z0 + 2.8), (5.8, 10.6, 4.2), bevel=0.12)
        add_bridge_windows(bm_dark, (0, -L * 0.12, 0), 5.8, 10.6, z0 + 4.2, 0.40)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.08, z0 + 4.6), height=14.0, tripod=False, yard_widths=(6.0, 3.6), german_radar=False)
        add_funnel(bm, bm_dark, (0, -L * 0.02, z0 + 2.0), width=2.8, length=5.4, height=9.0, rake=0.08)
        add_funnel(bm, bm_dark, (0,  L * 0.09, z0 + 1.8), width=2.7, length=5.2, height=8.2, rake=0.08)
        add_box(bm, (0, L * 0.16, z0 + 2.0), (4.4, 6.2, 2.0), bevel=0.08)

    elif style == "french_dd":
        # MN Milan / Albatros (Aigle-class 40-knot contre-torpilleur): unmistakable FOUR raked slender funnels!
        add_prism_tapered(bm, (0, -L * 0.16, z0 + 3.0), (6.0, 10.8), (4.6, 7.6), 4.4)
        add_bridge_windows(bm_dark, (0, -L * 0.16, 0), 5.2, 8.8, z0 + 4.5, 0.40)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.12, z0 + 4.8), height=15.0, tripod=False, yard_widths=(6.2, 3.8), german_radar=False)
        # Signature FOUR slender raked French super-destroyer funnels!
        for fy in (-0.085, -0.035, 0.085, 0.135):
            add_funnel(bm, bm_dark, (0, L * fy, z0 + 2.0), width=2.6, length=4.2, height=8.6, rake=0.10)
        add_box(bm, (0, L * 0.19, z0 + 2.2), (4.6, 6.4, 2.0), bevel=0.08)

    elif style == "rn_s_dd":
        # HMS Saumarez / Savage (British S-class Arctic destroyer): lattice mast + SINGLE broad raked funnel!
        add_box(bm, (0, -L * 0.12, z0 + 2.8), (6.0, 10.8, 4.2), bevel=0.12)
        add_bridge_windows(bm_dark, (0, -L * 0.12, 0), 6.0, 10.8, z0 + 4.3, 0.40)
        add_mast_and_radar(bm, bm_dark, (0, -L * 0.08, z0 + 4.6), height=14.2, tripod=True, yard_widths=(6.4, 3.8), german_radar=False)
        add_funnel(bm, bm_dark, (0, -L * 0.01, z0 + 2.0), width=3.5, length=7.4, height=9.2, rake=0.09)
        add_box(bm, (0, L * 0.15, z0 + 2.0), (4.6, 6.6, 2.0), bevel=0.08)

    return make_mesh_obj("Superstructure", bm, mat_super, parent=root_obj)


def build_secondaries(spec, root_obj, mat_metal, bm_dark):
    """Detailed secondary twin turrets, light AA gun tubs (pom-poms / 37mm Flak), and torpedo launchers."""
    bm = bmesh.new()
    L = spec["length"]
    B = spec["beam"]
    z0 = spec["freeboard_mid"]
    style = spec["style"]

    def add_sec_turret(x, y, z, scale=1.0, yaw_out=1.0):
        add_cylinder(bm, (x, y, z + 0.6 * scale), 1.75 * scale, 1.65 * scale, 1.3 * scale, segs=14)
        add_prism_tapered(bm, (x, y, z + 1.55 * scale), (3.1 * scale, 3.8 * scale), (2.5 * scale, 3.0 * scale), 1.65 * scale)
        for dy in (-0.55 * scale, 0.55 * scale):
            add_cylinder(bm, (x + yaw_out * 3.1 * scale, y + dy, z + 1.65 * scale), 0.18 * scale, 0.12 * scale, 4.3 * scale, segs=10, rot_y=math.pi * 0.5)

    def add_aa_tub(x, y, z):
        # Circular splinter-shield AA tub + quad/octuple AA mount
        add_cylinder(bm, (x, y, z + 0.55), 1.85, 1.95, 1.1, segs=14)
        add_box(bm_dark, (x, y, z + 1.25), (1.4, 1.4, 1.0))

    if style == "bismarck":
        for side in (1.0, -1.0):
            for fy in (-0.12, 0.02, 0.14):
                add_sec_turret(side * B * 0.36, L * fy, z0 + 2.4, scale=1.15, yaw_out=side)
            for ay in (-0.18, -0.05, 0.08, 0.20):
                add_sec_turret(side * B * 0.29, L * ay, z0 + 5.2, scale=0.72, yaw_out=side)
            for flak_y in (-0.21, 0.22):
                add_aa_tub(side * B * 0.24, L * flak_y, z0 + 4.8)
    elif style == "prinz_eugen":
        for side in (1.0, -1.0):
            for ay in (-0.11, 0.02, 0.14):
                add_sec_turret(side * B * 0.35, L * ay, z0 + 2.5, scale=0.74, yaw_out=side)
            for ty in (-0.04, 0.10):
                add_box(bm, (side * B * 0.40, L * ty, z0 + 1.1), (2.1, 5.4, 1.35), bevel=0.1)
            add_aa_tub(side * B * 0.25, -L * 0.18, z0 + 4.0)
            add_aa_tub(side * B * 0.25, L * 0.19, z0 + 4.0)
    elif style == "hood":
        for side in (1.0, -1.0):
            for ay in (-0.08, 0.04, 0.15):
                add_sec_turret(side * B * 0.35, L * ay, z0 + 2.6, scale=0.82, yaw_out=side)
            add_aa_tub(side * B * 0.22, -L * 0.06, z0 + 4.5)
            add_aa_tub(side * B * 0.22, L * 0.14, z0 + 4.5)
    elif style == "prince_of_wales":
        for side in (1.0, -1.0):
            for idx, ay in enumerate((-0.15, -0.04, 0.08, 0.18)):
                z_off = 4.6 if (idx % 2 == 1) else 2.5
                add_sec_turret(side * B * 0.36, L * ay, z0 + z_off, scale=1.05, yaw_out=side)
        # Signature octuple Pom-Pom mounts atop B & Y turrets / centerline!
        add_aa_tub(5.5, 0.03 * L, z0 + 5.2)
        add_aa_tub(-5.5, 0.03 * L, z0 + 5.2)
    elif style == "jean_bart":
        # Three iconic aft triple 152mm DP secondary turrets clustered on stern deck!
        for (tx, ty, tz) in [(-B * 0.24, L * 0.22, z0 + 3.2), (B * 0.24, L * 0.22, z0 + 3.2), (0.0, L * 0.30, z0 + 3.6)]:
            add_sec_turret(tx, ty, tz, scale=1.35, yaw_out=1.0 if tx >= 0 else -1.0)
        for side in (1.0, -1.0):
            for ay in (-0.06, 0.04, 0.14):
                add_sec_turret(side * B * 0.35, L * ay, z0 + 3.0, scale=0.82, yaw_out=side)
    elif style == "massachusetts":
        # Dense US Navy 5"/38 twin DP turrets (4 per broadside) + 40mm Bofors AA tubs
        for side in (1.0, -1.0):
            for ay in (-0.12, -0.02, 0.08, 0.17):
                add_sec_turret(side * B * 0.36, L * ay, z0 + 3.2, scale=0.98, yaw_out=side)
            for aa_y in (-0.18, 0.21):
                add_aa_tub(side * B * 0.28, L * aa_y, z0 + 5.0)
    elif style in ("z29", "tribal_dd", "italian_dd", "usn_dd", "french_dd", "rn_s_dd"):
        # Centerline quadruple/quintuple torpedo tube banks amidships!
        add_box(bm, (0.0, L * 0.03, z0 + 1.2), (3.0, 7.4, 1.5), bevel=0.10)
        add_box(bm, (0.0, L * 0.125, z0 + 1.0), (3.0, 7.4, 1.5), bevel=0.10)
        add_aa_tub(0.0, -L * 0.21, z0 + 2.8)
    else:
        # Generic historical secondary twin batteries + AA tubs scaled to beam
        for side in (1.0, -1.0):
            for ay in (-0.10, 0.03, 0.14):
                add_sec_turret(side * B * 0.35, L * ay, z0 + 2.4, scale=0.85 if B > 24 else 0.72, yaw_out=side)
            add_aa_tub(side * B * 0.24, -L * 0.16, z0 + 4.2)
            add_aa_tub(side * B * 0.24, L * 0.16, z0 + 4.2)

    return make_mesh_obj("Secondaries", bm, mat_metal, parent=root_obj)


def build_main_turrets(spec, root_obj, mat_turret, mat_barrel, mat_canvas, mat_dark):
    """
    Creates each main battery turret with sloped armored gunhouse, rangefinder ears, ventilators,
    and child Barrels_i with separate off-white BlastBags_i and hollowed dark Muzzles_i!
    """
    L = spec["length"]
    z0 = spec["freeboard_mid"]
    bm_barb = bmesh.new()

    for idx, t in enumerate(spec["turrets"]):
        ty = t["y_frac"] * L
        tz = z0 + t["z_offset"]
        guns = t["guns"]
        t_width = t["width"]
        t_len = t["length"]
        t_h = t["height"]
        barrel_len = t["barrel_len"]
        barrel_rad = t["barrel_rad"]
        facing_aft = t.get("facing_aft", False)
        dir_sign = 1.0 if facing_aft else -1.0  # -Y is bow, +Y is stern

        # Smooth armored barbette ring
        barb_h = t["z_offset"] + 2.2
        add_cylinder(bm_barb, (0.0, ty, z0 + t["z_offset"] - barb_h * 0.5), t_width * 0.45, t_width * 0.43, barb_h, segs=24)

        # Multi-faceted armored gunhouse
        bm_t = bmesh.new()
        add_prism_tapered(
            bm_t,
            (0.0, 0.0, t_h * 0.48),
            (t_width, t_len * 0.94),
            (t_width * 0.84, t_len * 0.76),
            t_h * 0.96,
            shift_y_top=-dir_sign * t_len * 0.06,
        )
        # Sloped thick glacis faceplate
        add_prism_tapered(
            bm_t,
            (0.0, dir_sign * t_len * 0.36, t_h * 0.44),
            (t_width * 0.90, t_len * 0.28),
            (t_width * 0.78, t_len * 0.16),
            t_h * 0.88,
            shift_y_top=-dir_sign * t_len * 0.08,
        )
        # Rear overhanging counterweight bustle & armored stereoscopic rangefinder ears
        add_box(bm_t, (0.0, -dir_sign * t_len * 0.39, t_h * 0.50), (t_width * 0.82, t_len * 0.34, t_h * 0.84), bevel=0.14)
        add_cylinder(bm_t, (0.0, -dir_sign * t_len * 0.18, t_h * 0.68), 0.56, 0.46, t_width * 1.32, segs=12, rot_y=math.pi * 0.5)
        # Roof periscope hoods & armored ventilatorplate
        for sx in (-t_width * 0.25, t_width * 0.25):
            add_box(bm_t, (sx, dir_sign * t_len * 0.16, t_h + 0.28), (0.95, 1.35, 0.62), bevel=0.06)
        add_box(bm_t, (0.0, -dir_sign * t_len * 0.12, t_h + 0.16), (t_width * 0.42, t_len * 0.28, 0.32), bevel=0.05)

        turret_obj = make_mesh_obj(f"Turret_{idx}", bm_t, mat_turret, parent=root_obj, location=(0.0, ty, tz))

        # Barrels child object pivoted cleanly at trunnion
        trunnion_y = dir_sign * t_len * 0.34
        trunnion_z = t_h * 0.48
        bm_b = bmesh.new()
        bm_bags = bmesh.new()
        bm_muz = bmesh.new()

        if guns == 1:
            offsets = [0.0]
        elif guns == 2:
            offsets = [-t_width * 0.21, t_width * 0.21]
        elif guns == 3:
            offsets = [-t_width * 0.28, 0.0, t_width * 0.28]
        elif guns == 4:
            offsets = [-t_width * 0.33, -t_width * 0.11, t_width * 0.11, t_width * 0.33]
        else:
            offsets = [0.0]

        for ox in offsets:
            # Sculpted waterproof off-white canvas blast bag (bloomers) at gun port!
            add_box(bm_bags, (ox, dir_sign * 0.85, 0.0), (barrel_rad * 3.3, 2.0, barrel_rad * 2.95), bevel=0.28)
            add_cylinder(bm_bags, (ox, dir_sign * 1.95, 0.0), barrel_rad * 1.55, barrel_rad * 1.32, 1.1, segs=14, rot_x=math.pi * 0.5 * (-dir_sign))

            # Three-stepped tapered naval gun barrel
            add_cylinder(bm_b, (ox, dir_sign * (barrel_len * 0.24), 0.0), barrel_rad * 1.36, barrel_rad * 1.12, barrel_len * 0.40, segs=16, rot_x=math.pi * 0.5 * (-dir_sign))
            add_cylinder(bm_b, (ox, dir_sign * (barrel_len * 0.62), 0.0), barrel_rad * 1.12, barrel_rad * 0.88, barrel_len * 0.38, segs=16, rot_x=math.pi * 0.5 * (-dir_sign))
            add_cylinder(bm_b, (ox, dir_sign * (barrel_len * 0.90), 0.0), barrel_rad * 0.88, barrel_rad * 0.78, barrel_len * 0.22, segs=16, rot_x=math.pi * 0.5 * (-dir_sign))
            # Muzzle swell ring
            add_cylinder(bm_b, (ox, dir_sign * (barrel_len * 0.995), 0.0), barrel_rad * 0.90, barrel_rad * 0.88, 0.58, segs=16, rot_x=math.pi * 0.5 * (-dir_sign))
            # Dark bore tip
            add_cylinder(bm_muz, (ox, dir_sign * (barrel_len * 1.015), 0.0), barrel_rad * 0.56, barrel_rad * 0.56, 0.26, segs=12, rot_x=math.pi * 0.5 * (-dir_sign))

        barrels_obj = make_mesh_obj(f"Barrels_{idx}", bm_b, mat_barrel, parent=turret_obj, location=(0.0, trunnion_y, trunnion_z))
        make_mesh_obj(f"BlastBags_{idx}", bm_bags, mat_canvas, parent=barrels_obj, location=(0.0, 0.0, 0.0))
        make_mesh_obj(f"Muzzles_{idx}", bm_muz, mat_dark, parent=barrels_obj, location=(0.0, 0.0, 0.0))

    make_mesh_obj("Barbettes", bm_barb, mat_turret, parent=root_obj)


SHIP_SPECS = [
    {
        "id": "Bismarck",
        "style": "bismarck",
        "length": 251.0,
        "beam": 36.0,
        "draft": 9.3,
        "freeboard_mid": 6.4,
        "freeboard_bow": 10.4,
        "freeboard_stern": 5.8,
        "fullness": 0.72,
        "twin_rudder": True,
        "props": 3,
        "hull_col": (0.46, 0.49, 0.52),
        "super_col": (0.56, 0.59, 0.62),
        "turret_col": (0.36, 0.39, 0.42),
        "turrets": [
            {"y_frac": -0.30, "z_offset": 1.6, "guns": 2, "width": 10.6, "length": 13.8, "height": 4.2, "barrel_len": 16.5, "barrel_rad": 0.44, "facing_aft": False},
            {"y_frac": -0.22, "z_offset": 5.2, "guns": 2, "width": 10.6, "length": 13.8, "height": 4.2, "barrel_len": 16.5, "barrel_rad": 0.44, "facing_aft": False},
            {"y_frac":  0.24, "z_offset": 4.8, "guns": 2, "width": 10.6, "length": 13.8, "height": 4.2, "barrel_len": 16.5, "barrel_rad": 0.44, "facing_aft": True},
            {"y_frac":  0.32, "z_offset": 1.5, "guns": 2, "width": 10.6, "length": 13.8, "height": 4.2, "barrel_len": 16.5, "barrel_rad": 0.44, "facing_aft": True},
        ],
    },
    {
        "id": "PrinzEugen",
        "style": "prinz_eugen",
        "length": 212.5,
        "beam": 21.8,
        "draft": 7.2,
        "freeboard_mid": 5.4,
        "freeboard_bow": 9.1,
        "freeboard_stern": 4.8,
        "fullness": 0.58,
        "twin_rudder": False,
        "props": 3,
        "hull_col": (0.48, 0.51, 0.54),
        "super_col": (0.58, 0.61, 0.64),
        "turret_col": (0.38, 0.41, 0.44),
        "turrets": [
            {"y_frac": -0.31, "z_offset": 1.3, "guns": 2, "width": 6.4, "length": 9.4, "height": 3.0, "barrel_len": 11.2, "barrel_rad": 0.27, "facing_aft": False},
            {"y_frac": -0.23, "z_offset": 4.2, "guns": 2, "width": 6.4, "length": 9.4, "height": 3.0, "barrel_len": 11.2, "barrel_rad": 0.27, "facing_aft": False},
            {"y_frac":  0.23, "z_offset": 4.0, "guns": 2, "width": 6.4, "length": 9.4, "height": 3.0, "barrel_len": 11.2, "barrel_rad": 0.27, "facing_aft": True},
            {"y_frac":  0.31, "z_offset": 1.2, "guns": 2, "width": 6.4, "length": 9.4, "height": 3.0, "barrel_len": 11.2, "barrel_rad": 0.27, "facing_aft": True},
        ],
    },
    {
        "id": "Hood",
        "style": "hood",
        "length": 262.3,
        "beam": 31.7,
        "draft": 10.2,
        "freeboard_mid": 6.2,
        "freeboard_bow": 10.6,
        "freeboard_stern": 4.2,
        "low_quarterdeck": True,
        "fullness": 0.60,
        "twin_rudder": False,
        "props": 4,
        "hull_col": (0.36, 0.40, 0.44),
        "super_col": (0.43, 0.47, 0.51),
        "turret_col": (0.34, 0.38, 0.42),
        "turrets": [
            {"y_frac": -0.30, "z_offset": 1.6, "guns": 2, "width": 10.2, "length": 13.4, "height": 4.0, "barrel_len": 15.8, "barrel_rad": 0.44, "facing_aft": False},
            {"y_frac": -0.22, "z_offset": 5.0, "guns": 2, "width": 10.2, "length": 13.4, "height": 4.0, "barrel_len": 15.8, "barrel_rad": 0.44, "facing_aft": False},
            {"y_frac":  0.24, "z_offset": 4.2, "guns": 2, "width": 10.2, "length": 13.4, "height": 4.0, "barrel_len": 15.8, "barrel_rad": 0.44, "facing_aft": True},
            {"y_frac":  0.33, "z_offset": 0.8, "guns": 2, "width": 10.2, "length": 13.4, "height": 4.0, "barrel_len": 15.8, "barrel_rad": 0.44, "facing_aft": True},
        ],
    },
    {
        "id": "PrinceOfWales",
        "style": "prince_of_wales",
        "length": 227.1,
        "beam": 31.4,
        "draft": 9.9,
        "freeboard_mid": 6.5,
        "freeboard_bow": 9.5,
        "freeboard_stern": 5.9,
        "fullness": 0.74,
        "twin_rudder": False,
        "props": 4,
        "hull_col": (0.40, 0.44, 0.48),
        "super_col": (0.46, 0.50, 0.54),
        "turret_col": (0.36, 0.40, 0.45),
        "turrets": [
            {"y_frac": -0.30, "z_offset": 1.7, "guns": 4, "width": 13.2, "length": 13.6, "height": 4.1, "barrel_len": 15.2, "barrel_rad": 0.40, "facing_aft": False},
            {"y_frac": -0.21, "z_offset": 5.4, "guns": 2, "width": 9.4,  "length": 12.6, "height": 3.9, "barrel_len": 15.2, "barrel_rad": 0.40, "facing_aft": False},
            {"y_frac":  0.30, "z_offset": 1.7, "guns": 4, "width": 13.2, "length": 13.6, "height": 4.1, "barrel_len": 15.2, "barrel_rad": 0.40, "facing_aft": True},
        ],
    },
    # --- Stage 1: Battle of the River Plate (1939.12.13) ---
    {
        "id": "GrafSpee", "style": "graf_spee",
        "length": 186.0, "beam": 21.6, "draft": 7.3,
        "freeboard_mid": 5.2, "freeboard_bow": 8.6, "freeboard_stern": 4.5,
        "fullness": 0.68, "twin_rudder": False, "props": 2,
        "hull_col": (0.50, 0.53, 0.56), "super_col": (0.60, 0.63, 0.66), "turret_col": (0.40, 0.43, 0.46),
        "turrets": [
            {"y_frac": -0.29, "z_offset": 1.6, "guns": 3, "width": 9.2, "length": 11.4, "height": 3.5, "barrel_len": 13.8, "barrel_rad": 0.34, "facing_aft": False},
            {"y_frac":  0.30, "z_offset": 1.4, "guns": 3, "width": 9.2, "length": 11.4, "height": 3.5, "barrel_len": 13.8, "barrel_rad": 0.34, "facing_aft": True},
        ],
    },
    {
        "id": "Exeter", "style": "exeter",
        "length": 175.3, "beam": 17.7, "draft": 6.2,
        "freeboard_mid": 5.0, "freeboard_bow": 8.2, "freeboard_stern": 4.2,
        "fullness": 0.56, "twin_rudder": False, "props": 4,
        "hull_col": (0.54, 0.58, 0.61), "super_col": (0.62, 0.66, 0.69), "turret_col": (0.48, 0.52, 0.56),
        "turrets": [
            {"y_frac": -0.30, "z_offset": 1.3, "guns": 2, "width": 5.8, "length": 8.4, "height": 2.8, "barrel_len": 10.6, "barrel_rad": 0.25, "facing_aft": False},
            {"y_frac": -0.21, "z_offset": 4.0, "guns": 2, "width": 5.8, "length": 8.4, "height": 2.8, "barrel_len": 10.6, "barrel_rad": 0.25, "facing_aft": False},
            {"y_frac":  0.29, "z_offset": 1.2, "guns": 2, "width": 5.8, "length": 8.4, "height": 2.8, "barrel_len": 10.6, "barrel_rad": 0.25, "facing_aft": True},
        ],
    },
    {
        "id": "Ajax", "style": "ajax",
        "length": 169.0, "beam": 17.0, "draft": 5.8,
        "freeboard_mid": 4.8, "freeboard_bow": 7.8, "freeboard_stern": 4.1,
        "fullness": 0.55, "twin_rudder": False, "props": 4,
        "hull_col": (0.56, 0.60, 0.63), "super_col": (0.64, 0.68, 0.71), "turret_col": (0.50, 0.54, 0.58),
        "turrets": [
            {"y_frac": -0.31, "z_offset": 1.2, "guns": 2, "width": 5.0, "length": 7.4, "height": 2.5, "barrel_len": 8.8, "barrel_rad": 0.21, "facing_aft": False},
            {"y_frac": -0.22, "z_offset": 3.7, "guns": 2, "width": 5.0, "length": 7.4, "height": 2.5, "barrel_len": 8.8, "barrel_rad": 0.21, "facing_aft": False},
            {"y_frac":  0.23, "z_offset": 3.5, "guns": 2, "width": 5.0, "length": 7.4, "height": 2.5, "barrel_len": 8.8, "barrel_rad": 0.21, "facing_aft": True},
            {"y_frac":  0.32, "z_offset": 1.1, "guns": 2, "width": 5.0, "length": 7.4, "height": 2.5, "barrel_len": 8.8, "barrel_rad": 0.21, "facing_aft": True},
        ],
    },
    # --- Stage 2: Battle of Calabria (1940.07.09) ---
    {
        "id": "Warspite", "style": "warspite",
        "length": 195.8, "beam": 31.7, "draft": 9.8,
        "freeboard_mid": 6.2, "freeboard_bow": 9.6, "freeboard_stern": 5.4,
        "fullness": 0.78, "twin_rudder": False, "props": 4,
        "hull_col": (0.42, 0.47, 0.52), "super_col": (0.50, 0.55, 0.60), "turret_col": (0.38, 0.43, 0.48),
        "turrets": [
            {"y_frac": -0.29, "z_offset": 1.6, "guns": 2, "width": 10.2, "length": 13.0, "height": 4.0, "barrel_len": 15.6, "barrel_rad": 0.44, "facing_aft": False},
            {"y_frac": -0.20, "z_offset": 5.1, "guns": 2, "width": 10.2, "length": 13.0, "height": 4.0, "barrel_len": 15.6, "barrel_rad": 0.44, "facing_aft": False},
            {"y_frac":  0.22, "z_offset": 4.7, "guns": 2, "width": 10.2, "length": 13.0, "height": 4.0, "barrel_len": 15.6, "barrel_rad": 0.44, "facing_aft": True},
            {"y_frac":  0.31, "z_offset": 1.5, "guns": 2, "width": 10.2, "length": 13.0, "height": 4.0, "barrel_len": 15.6, "barrel_rad": 0.44, "facing_aft": True},
        ],
    },
    {
        "id": "Gloucester", "style": "gloucester",
        "length": 180.3, "beam": 19.0, "draft": 6.3,
        "freeboard_mid": 5.2, "freeboard_bow": 8.4, "freeboard_stern": 4.5,
        "fullness": 0.58, "twin_rudder": False, "props": 4,
        "hull_col": (0.46, 0.51, 0.55), "super_col": (0.54, 0.59, 0.63), "turret_col": (0.42, 0.47, 0.52),
        "turrets": [
            {"y_frac": -0.31, "z_offset": 1.3, "guns": 3, "width": 6.4, "length": 8.2, "height": 2.7, "barrel_len": 9.0, "barrel_rad": 0.21, "facing_aft": False},
            {"y_frac": -0.22, "z_offset": 4.0, "guns": 3, "width": 6.4, "length": 8.2, "height": 2.7, "barrel_len": 9.0, "barrel_rad": 0.21, "facing_aft": False},
            {"y_frac":  0.24, "z_offset": 3.8, "guns": 3, "width": 6.4, "length": 8.2, "height": 2.7, "barrel_len": 9.0, "barrel_rad": 0.21, "facing_aft": True},
            {"y_frac":  0.33, "z_offset": 1.2, "guns": 3, "width": 6.4, "length": 8.2, "height": 2.7, "barrel_len": 9.0, "barrel_rad": 0.21, "facing_aft": True},
        ],
    },
    {
        "id": "GiulioCesare", "style": "giulio_cesare",
        "length": 186.4, "beam": 28.0, "draft": 9.2,
        "freeboard_mid": 5.8, "freeboard_bow": 9.2, "freeboard_stern": 5.0,
        "fullness": 0.72, "twin_rudder": False, "props": 2,
        "hull_col": (0.56, 0.59, 0.61), "super_col": (0.64, 0.67, 0.69), "turret_col": (0.50, 0.53, 0.56),
        "turrets": [
            {"y_frac": -0.30, "z_offset": 1.5, "guns": 3, "width": 10.6, "length": 12.2, "height": 3.7, "barrel_len": 14.0, "barrel_rad": 0.37, "facing_aft": False},
            {"y_frac": -0.21, "z_offset": 4.9, "guns": 2, "width": 8.6,  "length": 11.4, "height": 3.6, "barrel_len": 14.0, "barrel_rad": 0.37, "facing_aft": False},
            {"y_frac":  0.22, "z_offset": 4.6, "guns": 2, "width": 8.6,  "length": 11.4, "height": 3.6, "barrel_len": 14.0, "barrel_rad": 0.37, "facing_aft": True},
            {"y_frac":  0.31, "z_offset": 1.4, "guns": 3, "width": 10.6, "length": 12.2, "height": 3.7, "barrel_len": 14.0, "barrel_rad": 0.37, "facing_aft": True},
        ],
    },
    {
        "id": "Zara", "style": "zara",
        "length": 182.8, "beam": 20.6, "draft": 6.8,
        "freeboard_mid": 5.2, "freeboard_bow": 8.6, "freeboard_stern": 4.5,
        "fullness": 0.60, "twin_rudder": False, "props": 2,
        "hull_col": (0.54, 0.57, 0.60), "super_col": (0.62, 0.65, 0.68), "turret_col": (0.48, 0.51, 0.54),
        "turrets": [
            {"y_frac": -0.30, "z_offset": 1.3, "guns": 2, "width": 6.0, "length": 8.8, "height": 2.9, "barrel_len": 10.8, "barrel_rad": 0.25, "facing_aft": False},
            {"y_frac": -0.21, "z_offset": 4.1, "guns": 2, "width": 6.0, "length": 8.8, "height": 2.9, "barrel_len": 10.8, "barrel_rad": 0.25, "facing_aft": False},
            {"y_frac":  0.23, "z_offset": 3.9, "guns": 2, "width": 6.0, "length": 8.8, "height": 2.9, "barrel_len": 10.8, "barrel_rad": 0.25, "facing_aft": True},
            {"y_frac":  0.32, "z_offset": 1.2, "guns": 2, "width": 6.0, "length": 8.8, "height": 2.9, "barrel_len": 10.8, "barrel_rad": 0.25, "facing_aft": True},
        ],
    },
    # --- Stage 4: Naval Battle of Casablanca (1942.11.08) ---
    {
        "id": "Massachusetts", "style": "massachusetts",
        "length": 207.3, "beam": 33.0, "draft": 10.4,
        "freeboard_mid": 6.5, "freeboard_bow": 10.4, "freeboard_stern": 5.8,
        "fullness": 0.80, "twin_rudder": True, "props": 4,
        "hull_col": (0.34, 0.42, 0.52), "super_col": (0.48, 0.53, 0.58), "turret_col": (0.32, 0.39, 0.48),
        "turrets": [
            {"y_frac": -0.29, "z_offset": 1.7, "guns": 3, "width": 12.6, "length": 14.2, "height": 4.3, "barrel_len": 17.6, "barrel_rad": 0.48, "facing_aft": False},
            {"y_frac": -0.19, "z_offset": 5.4, "guns": 3, "width": 12.6, "length": 14.2, "height": 4.3, "barrel_len": 17.6, "barrel_rad": 0.48, "facing_aft": False},
            {"y_frac":  0.27, "z_offset": 1.8, "guns": 3, "width": 12.6, "length": 14.2, "height": 4.3, "barrel_len": 17.6, "barrel_rad": 0.48, "facing_aft": True},
        ],
    },
    {
        "id": "Tuscaloosa", "style": "tuscaloosa",
        "length": 179.2, "beam": 18.8, "draft": 6.4,
        "freeboard_mid": 5.2, "freeboard_bow": 8.4, "freeboard_stern": 4.4,
        "fullness": 0.58, "twin_rudder": False, "props": 4,
        "hull_col": (0.34, 0.43, 0.53), "super_col": (0.48, 0.53, 0.58), "turret_col": (0.34, 0.42, 0.50),
        "turrets": [
            {"y_frac": -0.30, "z_offset": 1.3, "guns": 3, "width": 7.0, "length": 9.2, "height": 3.0, "barrel_len": 11.0, "barrel_rad": 0.25, "facing_aft": False},
            {"y_frac": -0.21, "z_offset": 4.1, "guns": 3, "width": 7.0, "length": 9.2, "height": 3.0, "barrel_len": 11.0, "barrel_rad": 0.25, "facing_aft": False},
            {"y_frac":  0.28, "z_offset": 1.3, "guns": 3, "width": 7.0, "length": 9.2, "height": 3.0, "barrel_len": 11.0, "barrel_rad": 0.25, "facing_aft": True},
        ],
    },
    {
        "id": "JeanBart", "style": "jean_bart",
        "length": 247.9, "beam": 33.0, "draft": 9.6,
        "freeboard_mid": 6.4, "freeboard_bow": 10.6, "freeboard_stern": 5.6,
        "fullness": 0.70, "twin_rudder": False, "props": 4,
        "hull_col": (0.42, 0.47, 0.53), "super_col": (0.52, 0.56, 0.61), "turret_col": (0.38, 0.43, 0.49),
        "turrets": [
            {"y_frac": -0.32, "z_offset": 1.7, "guns": 4, "width": 13.8, "length": 14.4, "height": 4.3, "barrel_len": 17.0, "barrel_rad": 0.44, "facing_aft": False},
            {"y_frac": -0.19, "z_offset": 5.4, "guns": 4, "width": 13.8, "length": 14.4, "height": 4.3, "barrel_len": 17.0, "barrel_rad": 0.44, "facing_aft": False},
        ],
    },
    {
        "id": "Primauguet", "style": "primauguet",
        "length": 181.3, "beam": 17.2, "draft": 5.5,
        "freeboard_mid": 4.8, "freeboard_bow": 8.4, "freeboard_stern": 4.0,
        "fullness": 0.52, "twin_rudder": False, "props": 4,
        "hull_col": (0.50, 0.54, 0.59), "super_col": (0.58, 0.62, 0.66), "turret_col": (0.46, 0.50, 0.55),
        "turrets": [
            {"y_frac": -0.32, "z_offset": 1.2, "guns": 2, "width": 5.0, "length": 7.6, "height": 2.5, "barrel_len": 8.8, "barrel_rad": 0.21, "facing_aft": False},
            {"y_frac": -0.23, "z_offset": 3.7, "guns": 2, "width": 5.0, "length": 7.6, "height": 2.5, "barrel_len": 8.8, "barrel_rad": 0.21, "facing_aft": False},
            {"y_frac":  0.24, "z_offset": 3.5, "guns": 2, "width": 5.0, "length": 7.6, "height": 2.5, "barrel_len": 8.8, "barrel_rad": 0.21, "facing_aft": True},
            {"y_frac":  0.33, "z_offset": 1.1, "guns": 2, "width": 5.0, "length": 7.6, "height": 2.5, "barrel_len": 8.8, "barrel_rad": 0.21, "facing_aft": True},
        ],
    },
    # --- Stage 5: Battle of the North Cape (1943.12.26) ---
    {
        "id": "Scharnhorst", "style": "scharnhorst",
        "length": 235.4, "beam": 30.0, "draft": 9.1,
        "freeboard_mid": 6.1, "freeboard_bow": 11.0, "freeboard_stern": 5.4,
        "fullness": 0.68, "twin_rudder": True, "props": 3,
        "hull_col": (0.38, 0.42, 0.46), "super_col": (0.54, 0.58, 0.62), "turret_col": (0.34, 0.38, 0.42),
        "turrets": [
            {"y_frac": -0.29, "z_offset": 1.6, "guns": 3, "width": 10.4, "length": 13.0, "height": 3.9, "barrel_len": 15.2, "barrel_rad": 0.35, "facing_aft": False},
            {"y_frac": -0.20, "z_offset": 5.1, "guns": 3, "width": 10.4, "length": 13.0, "height": 3.9, "barrel_len": 15.2, "barrel_rad": 0.35, "facing_aft": False},
            {"y_frac":  0.28, "z_offset": 1.6, "guns": 3, "width": 10.4, "length": 13.0, "height": 3.9, "barrel_len": 15.2, "barrel_rad": 0.35, "facing_aft": True},
        ],
    },
    {
        "id": "Z29", "style": "z29",
        "length": 127.0, "beam": 12.0, "draft": 4.2,
        "freeboard_mid": 3.4, "freeboard_bow": 6.4, "freeboard_stern": 2.5,
        "low_quarterdeck": True, "fullness": 0.48, "twin_rudder": True, "props": 2,
        "hull_col": (0.42, 0.46, 0.50), "super_col": (0.56, 0.60, 0.64), "turret_col": (0.38, 0.42, 0.46),
        "turrets": [
            {"y_frac": -0.30, "z_offset": 1.2, "guns": 2, "width": 4.4, "length": 6.2, "height": 2.3, "barrel_len": 7.2, "barrel_rad": 0.19, "facing_aft": False},
            {"y_frac":  0.22, "z_offset": 1.5, "guns": 1, "width": 2.9, "length": 4.6, "height": 2.0, "barrel_len": 7.0, "barrel_rad": 0.19, "facing_aft": True},
            {"y_frac":  0.33, "z_offset": 0.8, "guns": 1, "width": 2.9, "length": 4.6, "height": 2.0, "barrel_len": 7.0, "barrel_rad": 0.19, "facing_aft": True},
        ],
    },
    {
        "id": "DukeOfYork", "style": "duke_of_york",
        "length": 227.1, "beam": 31.4, "draft": 9.9,
        "freeboard_mid": 6.5, "freeboard_bow": 9.5, "freeboard_stern": 5.9,
        "fullness": 0.74, "twin_rudder": False, "props": 4,
        "hull_col": (0.38, 0.43, 0.48), "super_col": (0.50, 0.55, 0.60), "turret_col": (0.34, 0.39, 0.44),
        "turrets": [
            {"y_frac": -0.30, "z_offset": 1.7, "guns": 4, "width": 13.2, "length": 13.6, "height": 4.1, "barrel_len": 15.2, "barrel_rad": 0.40, "facing_aft": False},
            {"y_frac": -0.21, "z_offset": 5.4, "guns": 2, "width": 9.4,  "length": 12.6, "height": 3.9, "barrel_len": 15.2, "barrel_rad": 0.40, "facing_aft": False},
            {"y_frac":  0.30, "z_offset": 1.7, "guns": 4, "width": 13.2, "length": 13.6, "height": 4.1, "barrel_len": 15.2, "barrel_rad": 0.40, "facing_aft": True},
        ],
    },
    {
        "id": "Belfast", "style": "belfast",
        "length": 187.0, "beam": 19.3, "draft": 6.2,
        "freeboard_mid": 5.3, "freeboard_bow": 8.6, "freeboard_stern": 4.6,
        "fullness": 0.58, "twin_rudder": False, "props": 4,
        "hull_col": (0.44, 0.50, 0.56), "super_col": (0.56, 0.62, 0.68), "turret_col": (0.40, 0.46, 0.52),
        "turrets": [
            {"y_frac": -0.31, "z_offset": 1.3, "guns": 3, "width": 6.4, "length": 8.4, "height": 2.8, "barrel_len": 9.2, "barrel_rad": 0.21, "facing_aft": False},
            {"y_frac": -0.22, "z_offset": 4.1, "guns": 3, "width": 6.4, "length": 8.4, "height": 2.8, "barrel_len": 9.2, "barrel_rad": 0.21, "facing_aft": False},
            {"y_frac":  0.24, "z_offset": 3.9, "guns": 3, "width": 6.4, "length": 8.4, "height": 2.8, "barrel_len": 9.2, "barrel_rad": 0.21, "facing_aft": True},
            {"y_frac":  0.33, "z_offset": 1.2, "guns": 3, "width": 6.4, "length": 8.4, "height": 2.8, "barrel_len": 9.2, "barrel_rad": 0.21, "facing_aft": True},
        ],
    },
    # --- v1.1.0 Large Fleet & Light Ship Expansion (8 new warship classes) ---
    {
        "id": "Malaya", "style": "malaya",
        "length": 195.8, "beam": 31.7, "draft": 9.8,
        "freeboard_mid": 6.2, "freeboard_bow": 9.6, "freeboard_stern": 5.4,
        "fullness": 0.78, "twin_rudder": False, "props": 4,
        "hull_col": (0.44, 0.49, 0.54), "super_col": (0.52, 0.57, 0.62), "turret_col": (0.40, 0.45, 0.50),
        "turrets": [
            {"y_frac": -0.29, "z_offset": 1.6, "guns": 2, "width": 10.2, "length": 13.0, "height": 4.0, "barrel_len": 15.6, "barrel_rad": 0.44, "facing_aft": False},
            {"y_frac": -0.20, "z_offset": 5.1, "guns": 2, "width": 10.2, "length": 13.0, "height": 4.0, "barrel_len": 15.6, "barrel_rad": 0.44, "facing_aft": False},
            {"y_frac":  0.22, "z_offset": 4.7, "guns": 2, "width": 10.2, "length": 13.0, "height": 4.0, "barrel_len": 15.6, "barrel_rad": 0.44, "facing_aft": True},
            {"y_frac":  0.31, "z_offset": 1.5, "guns": 2, "width": 10.2, "length": 13.0, "height": 4.0, "barrel_len": 15.6, "barrel_rad": 0.44, "facing_aft": True},
        ],
    },
    {
        "id": "Nubian", "style": "tribal_dd",
        "length": 114.9, "beam": 11.1, "draft": 3.8,
        "freeboard_mid": 3.1, "freeboard_bow": 5.8, "freeboard_stern": 2.2,
        "low_quarterdeck": True, "fullness": 0.47, "twin_rudder": False, "props": 2,
        "hull_col": (0.48, 0.53, 0.58), "super_col": (0.56, 0.61, 0.65), "turret_col": (0.44, 0.49, 0.54),
        "turrets": [
            {"y_frac": -0.31, "z_offset": 1.0, "guns": 2, "width": 3.8, "length": 5.2, "height": 2.0, "barrel_len": 6.0, "barrel_rad": 0.16, "facing_aft": False},
            {"y_frac": -0.21, "z_offset": 3.0, "guns": 2, "width": 3.8, "length": 5.2, "height": 2.0, "barrel_len": 6.0, "barrel_rad": 0.16, "facing_aft": False},
            {"y_frac":  0.22, "z_offset": 2.2, "guns": 2, "width": 3.8, "length": 5.2, "height": 2.0, "barrel_len": 6.0, "barrel_rad": 0.16, "facing_aft": True},
            {"y_frac":  0.33, "z_offset": 0.8, "guns": 2, "width": 3.8, "length": 5.2, "height": 2.0, "barrel_len": 6.0, "barrel_rad": 0.16, "facing_aft": True},
        ],
    },
    {
        "id": "Maestrale", "style": "italian_dd",
        "length": 106.7, "beam": 10.2, "draft": 3.5,
        "freeboard_mid": 3.0, "freeboard_bow": 5.6, "freeboard_stern": 2.1,
        "low_quarterdeck": True, "fullness": 0.46, "twin_rudder": False, "props": 2,
        "hull_col": (0.56, 0.59, 0.62), "super_col": (0.64, 0.67, 0.70), "turret_col": (0.50, 0.53, 0.56),
        "turrets": [
            {"y_frac": -0.29, "z_offset": 1.1, "guns": 2, "width": 3.8, "length": 5.2, "height": 2.0, "barrel_len": 6.2, "barrel_rad": 0.16, "facing_aft": False},
            {"y_frac":  0.30, "z_offset": 1.0, "guns": 2, "width": 3.8, "length": 5.2, "height": 2.0, "barrel_len": 6.2, "barrel_rad": 0.16, "facing_aft": True},
        ],
    },
    {
        "id": "Norfolk", "style": "county_cruiser",
        "length": 192.9, "beam": 20.1, "draft": 6.4,
        "freeboard_mid": 6.0, "freeboard_bow": 9.0, "freeboard_stern": 5.4,
        "fullness": 0.58, "twin_rudder": False, "props": 4,
        "hull_col": (0.44, 0.49, 0.55), "super_col": (0.54, 0.59, 0.64), "turret_col": (0.40, 0.45, 0.50),
        "turrets": [
            {"y_frac": -0.31, "z_offset": 1.3, "guns": 2, "width": 6.0, "length": 8.6, "height": 2.9, "barrel_len": 10.8, "barrel_rad": 0.25, "facing_aft": False},
            {"y_frac": -0.22, "z_offset": 4.1, "guns": 2, "width": 6.0, "length": 8.6, "height": 2.9, "barrel_len": 10.8, "barrel_rad": 0.25, "facing_aft": False},
            {"y_frac":  0.24, "z_offset": 3.9, "guns": 2, "width": 6.0, "length": 8.6, "height": 2.9, "barrel_len": 10.8, "barrel_rad": 0.25, "facing_aft": True},
            {"y_frac":  0.33, "z_offset": 1.2, "guns": 2, "width": 6.0, "length": 8.6, "height": 2.9, "barrel_len": 10.8, "barrel_rad": 0.25, "facing_aft": True},
        ],
    },
    {
        "id": "Wichita", "style": "wichita",
        "length": 185.4, "beam": 18.8, "draft": 6.4,
        "freeboard_mid": 5.4, "freeboard_bow": 8.6, "freeboard_stern": 4.8,
        "fullness": 0.59, "twin_rudder": False, "props": 4,
        "hull_col": (0.35, 0.43, 0.53), "super_col": (0.49, 0.54, 0.59), "turret_col": (0.34, 0.42, 0.50),
        "turrets": [
            {"y_frac": -0.30, "z_offset": 1.3, "guns": 3, "width": 7.0, "length": 9.2, "height": 3.0, "barrel_len": 11.2, "barrel_rad": 0.25, "facing_aft": False},
            {"y_frac": -0.21, "z_offset": 4.1, "guns": 3, "width": 7.0, "length": 9.2, "height": 3.0, "barrel_len": 11.2, "barrel_rad": 0.25, "facing_aft": False},
            {"y_frac":  0.27, "z_offset": 1.3, "guns": 3, "width": 7.0, "length": 9.2, "height": 3.0, "barrel_len": 11.2, "barrel_rad": 0.25, "facing_aft": True},
        ],
    },
    {
        "id": "Wilkes", "style": "usn_dd",
        "length": 103.9, "beam": 10.8, "draft": 3.6,
        "freeboard_mid": 3.1, "freeboard_bow": 5.6, "freeboard_stern": 2.2,
        "low_quarterdeck": True, "fullness": 0.48, "twin_rudder": False, "props": 2,
        "hull_col": (0.34, 0.43, 0.53), "super_col": (0.48, 0.54, 0.60), "turret_col": (0.36, 0.44, 0.52),
        "turrets": [
            {"y_frac": -0.30, "z_offset": 1.0, "guns": 1, "width": 2.8, "length": 4.4, "height": 2.0, "barrel_len": 6.0, "barrel_rad": 0.16, "facing_aft": False},
            {"y_frac": -0.20, "z_offset": 2.8, "guns": 1, "width": 2.8, "length": 4.4, "height": 2.0, "barrel_len": 6.0, "barrel_rad": 0.16, "facing_aft": False},
            {"y_frac":  0.22, "z_offset": 2.0, "guns": 1, "width": 2.8, "length": 4.4, "height": 2.0, "barrel_len": 6.0, "barrel_rad": 0.16, "facing_aft": True},
            {"y_frac":  0.32, "z_offset": 0.8, "guns": 1, "width": 2.8, "length": 4.4, "height": 2.0, "barrel_len": 6.0, "barrel_rad": 0.16, "facing_aft": True},
        ],
    },
    {
        "id": "Milan", "style": "french_dd",
        "length": 129.0, "beam": 11.8, "draft": 4.1,
        "freeboard_mid": 3.3, "freeboard_bow": 6.4, "freeboard_stern": 2.4,
        "low_quarterdeck": True, "fullness": 0.46, "twin_rudder": False, "props": 2,
        "hull_col": (0.48, 0.53, 0.58), "super_col": (0.56, 0.61, 0.66), "turret_col": (0.44, 0.49, 0.54),
        "turrets": [
            {"y_frac": -0.32, "z_offset": 1.1, "guns": 1, "width": 2.9, "length": 4.6, "height": 2.0, "barrel_len": 6.8, "barrel_rad": 0.18, "facing_aft": False},
            {"y_frac": -0.22, "z_offset": 3.0, "guns": 1, "width": 2.9, "length": 4.6, "height": 2.0, "barrel_len": 6.8, "barrel_rad": 0.18, "facing_aft": False},
            {"y_frac":  0.03, "z_offset": 2.4, "guns": 1, "width": 2.9, "length": 4.6, "height": 2.0, "barrel_len": 6.8, "barrel_rad": 0.18, "facing_aft": True},
            {"y_frac":  0.23, "z_offset": 2.2, "guns": 1, "width": 2.9, "length": 4.6, "height": 2.0, "barrel_len": 6.8, "barrel_rad": 0.18, "facing_aft": True},
            {"y_frac":  0.33, "z_offset": 0.9, "guns": 1, "width": 2.9, "length": 4.6, "height": 2.0, "barrel_len": 6.8, "barrel_rad": 0.18, "facing_aft": True},
        ],
    },
    {
        "id": "Saumarez", "style": "rn_s_dd",
        "length": 110.6, "beam": 10.9, "draft": 3.8,
        "freeboard_mid": 3.1, "freeboard_bow": 5.8, "freeboard_stern": 2.2,
        "low_quarterdeck": True, "fullness": 0.47, "twin_rudder": False, "props": 2,
        "hull_col": (0.42, 0.48, 0.54), "super_col": (0.54, 0.60, 0.66), "turret_col": (0.38, 0.44, 0.50),
        "turrets": [
            {"y_frac": -0.30, "z_offset": 1.0, "guns": 1, "width": 2.8, "length": 4.4, "height": 2.0, "barrel_len": 5.8, "barrel_rad": 0.16, "facing_aft": False},
            {"y_frac": -0.20, "z_offset": 2.8, "guns": 1, "width": 2.8, "length": 4.4, "height": 2.0, "barrel_len": 5.8, "barrel_rad": 0.16, "facing_aft": False},
            {"y_frac":  0.22, "z_offset": 2.0, "guns": 1, "width": 2.8, "length": 4.4, "height": 2.0, "barrel_len": 5.8, "barrel_rad": 0.16, "facing_aft": True},
            {"y_frac":  0.32, "z_offset": 0.8, "guns": 1, "width": 2.8, "length": 4.4, "height": 2.0, "barrel_len": 5.8, "barrel_rad": 0.16, "facing_aft": True},
        ],
    },
]


def build_and_export_ship(spec):
    clear_scene()
    ship_id = spec["id"]
    print(f"Building high-detail v2 warship: {ship_id} ({spec['length']}m x {spec['beam']}m)...")

    root = bpy.data.objects.new(f"{ship_id}_Root", None)
    bpy.context.collection.objects.link(root)

    mat_hull = get_or_create_mat(f"{ship_id}_HullMat", spec["hull_col"], metallic=0.30, roughness=0.55)
    mat_deck = get_or_create_mat(f"{ship_id}_DeckMat", (0.58, 0.50, 0.38), metallic=0.05, roughness=0.78)
    mat_super = get_or_create_mat(f"{ship_id}_SuperMat", spec["super_col"], metallic=0.28, roughness=0.58)
    mat_turret = get_or_create_mat(f"{ship_id}_TurretMat", spec["turret_col"], metallic=0.38, roughness=0.48)
    mat_metal = get_or_create_mat(f"{ship_id}_MetalMat", (0.24, 0.27, 0.30), metallic=0.58, roughness=0.42)
    mat_dark = get_or_create_mat(f"{ship_id}_DarkMat", (0.08, 0.09, 0.11), metallic=0.25, roughness=0.72)
    mat_canvas = get_or_create_mat(f"{ship_id}_CanvasMat", (0.83, 0.81, 0.75), metallic=0.04, roughness=0.86)

    bm_dark = bmesh.new()
    bm_canvas = bmesh.new()

    _FUNNEL_TOPS.clear()
    build_lofted_hull_and_deck(spec, root, mat_hull, mat_deck, mat_metal, bm_dark)
    build_superstructure(spec, root, mat_super, bm_dark, bm_canvas)
    build_secondaries(spec, root, mat_metal, bm_dark)
    build_main_turrets(spec, root, mat_turret, mat_metal, mat_canvas, mat_dark)

    make_mesh_obj("DarkAccents", bm_dark, mat_dark, parent=root)
    make_mesh_obj("BoatsAndCanvas", bm_canvas, mat_canvas, parent=root)
    for fi, fpos in enumerate(_FUNNEL_TOPS):
        f_emp = bpy.data.objects.new(f"FunnelTop_{fi}", None)
        bpy.context.collection.objects.link(f_emp)
        f_emp.parent = root
        f_emp.location = fpos

    # Convert from Blender (-Y fwd, +Z up) to Unity (+Z fwd, +Y up) — right-handed +90 deg X rotation
    conv = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))
    for obj in list(bpy.context.collection.objects):
        lx, ly, lz = obj.location
        obj.location = (lx, lz, -ly)
        if obj.type == 'MESH' and obj.data is not None:
            obj.data.transform(conv)
            obj.data.update()

    os.makedirs(OUT_DIR, exist_ok=True)
    fbx_path = os.path.join(OUT_DIR, f"{ship_id}.fbx")

    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.export_scene.fbx(
        filepath=fbx_path,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        use_space_transform=False,
        bake_space_transform=False,
        object_types={'EMPTY', 'MESH'},
        use_mesh_modifiers=True,
        mesh_smooth_type='FACE',
        path_mode='AUTO',
    )
    print(f"Exported: {fbx_path} ({os.path.getsize(fbx_path) // 1024} KB)")


def main():
    targets = None
    if "--" in sys.argv:
        idx = sys.argv.index("--")
        if idx + 1 < len(sys.argv):
            targets = set(sys.argv[idx + 1 :])

    for s in SHIP_SPECS:
        if targets is None or s["id"] in targets:
            build_and_export_ship(s)


if __name__ == "__main__":
    main()
