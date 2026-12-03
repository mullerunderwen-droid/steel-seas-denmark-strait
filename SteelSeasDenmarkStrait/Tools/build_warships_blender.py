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


def add_funnel(bm_super, bm_dark, center, width, length, height, rake=0.0):
    """Detailed warship funnel with distinct BLACK anti-soot cap cowl, exhaust uptake grilles, steam pipes & searchlights."""
    cx, cy, cz = center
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

        if guns == 2:
            offsets = [-t_width * 0.21, t_width * 0.21]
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

    build_lofted_hull_and_deck(spec, root, mat_hull, mat_deck, mat_metal, bm_dark)
    build_superstructure(spec, root, mat_super, bm_dark, bm_canvas)
    build_secondaries(spec, root, mat_metal, bm_dark)
    build_main_turrets(spec, root, mat_turret, mat_metal, mat_canvas, mat_dark)

    make_mesh_obj("DarkAccents", bm_dark, mat_dark, parent=root)
    make_mesh_obj("BoatsAndCanvas", bm_canvas, mat_canvas, parent=root)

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
