#!/usr/bin/env python3
"""
Corrida de Transito Simulador - V6 asset factory (Blender headless).

Generates every vehicle/prop as FBX from pure Python - no external assets.

Conventions (Blender side):
  - metres, origin at ground centre of the asset (z=0 = tyre contact / floor)
  - X = width (left = -X, right = +X), Y = length with FRONT at +Y, Z = up
  - FBX export: axis_forward='-Z', axis_up='Y'  ->  Unity: front +Z, up +Y,
    left -X, 1 unit = 1 metre, root scale 1 (FBX_SCALE_ALL).
  - Object names are the integration contract: Body*, Glass*, Wheel_FL/FR/RL/RR
    (separate objects, pivot at wheel centre), Headlight_L/R, Taillight_L/R,
    Turn_LF/RF/LR/RR, Trim*, Chrome*, Interior, Driver, Plate*, TaxiSign,
    Trunk/Canopy*, LampHead, ConeBody/ConeStripe, PumpBody/PumpScreen, Arch*.

Usage (Blender 4.5):
  blender -b --factory-startup --python make_assets.py -- \
      --out <dir-for-fbx> --manifest <manifest.json>
  blender -b --factory-startup --python make_assets.py -- \
      --validate <dir-with-fbx> --manifest <validate.json>
  blender -b --factory-startup --python make_assets.py -- \
      --fbxdir <dir-with-fbx> --preview <dir-for-pngs>
Optional: --only car_sedan,prop_tree  (build a subset)
Default --out is ../../Assets/Resources/Models relative to this script.
"""

import bpy
import json
import math
import os
import random
import sys
from mathutils import Vector

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []


def arg_val(flag, default=None):
    if flag in ARGS and ARGS.index(flag) + 1 < len(ARGS):
        return ARGS[ARGS.index(flag) + 1]
    return default


NAME_COUNTS = {}
MATS = {}


# ---------------------------------------------------------------- materials
def hex_rgb(h):
    h = h.lstrip("#")
    vals = [int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4)]
    return tuple(v ** 2.2 for v in vals)  # sRGB -> linear for Principled


def make_materials(paint="#C1272D", paint_alt="#E8E8E8"):
    """Reference colours only - Unity swaps materials by object name."""
    for m in list(bpy.data.materials):
        bpy.data.materials.remove(m)
    MATS.clear()
    # name: (colour, roughness, metallic, emission, emission_strength, alpha)
    defs = {
        "Paint":        (paint,     0.32, 0.15, None,      0.0, 1.0),
        "PaintAlt":     (paint_alt, 0.40, 0.05, None,      0.0, 1.0),
        "Glass":        ("#16232E", 0.08, 0.20, None,      0.0, 0.42),
        "GlassBuilding": ("#2A4A5E", 0.12, 0.35, None,     0.0, 1.0),
        "Tire":         ("#151515", 0.95, 0.0,  None,      0.0, 1.0),
        "Trim":         ("#23262A", 0.75, 0.10, None,      0.0, 1.0),
        "Chrome":       ("#C9CED4", 0.28, 0.90, None,      0.0, 1.0),
        "LightF":       ("#FFF3D6", 0.25, 0.0,  "#FFE9B0", 1.6, 1.0),
        "LightR":       ("#B01218", 0.30, 0.0,  "#FF2020", 0.9, 1.0),
        "Turn":         ("#E8860B", 0.30, 0.0,  "#FF9500", 0.8, 1.0),
        "Interior":     ("#3A3F45", 0.90, 0.0,  None,      0.0, 1.0),
        "InteriorAlt":  ("#6B7280", 0.90, 0.0,  None,      0.0, 1.0),
        "Plate":        ("#F2F2F2", 0.50, 0.0,  None,      0.0, 1.0),
        "Skin":         ("#C68863", 0.70, 0.0,  None,      0.0, 1.0),
        "Shirt":        ("#256D85", 0.85, 0.0,  None,      0.0, 1.0),
        "Pants":        ("#2E3A4A", 0.90, 0.0,  None,      0.0, 1.0),
        "Hair":         ("#2B211C", 0.90, 0.0,  None,      0.0, 1.0),
        "Wood":         ("#8A5A33", 0.85, 0.0,  None,      0.0, 1.0),
        "Leaf":         ("#3E7C3A", 0.95, 0.0,  None,      0.0, 1.0),
        "Leaf2":        ("#5C9A48", 0.95, 0.0,  None,      0.0, 1.0),
        "Trunk":        ("#5D4230", 0.95, 0.0,  None,      0.0, 1.0),
        "Sign":         ("#1450A0", 0.50, 0.0,  None,      0.0, 1.0),
        "SignWhite":    ("#F5F5F5", 0.50, 0.0,  None,      0.0, 1.0),
        "LampGlow":     ("#FFF1C4", 0.40, 0.0,  "#FFDF8A", 2.2, 1.0),
        "PumpScreen":   ("#0E3A3A", 0.20, 0.10, "#19C2B8", 0.9, 1.0),
        "ConeOrange":   ("#E85D04", 0.70, 0.0,  None,      0.0, 1.0),
        "Wall":         ("#E4DCCB", 0.90, 0.0,  None,      0.0, 1.0),
        "WallAlt":      ("#B56545", 0.90, 0.0,  None,      0.0, 1.0),
        "Roof":         ("#4A4A4E", 0.95, 0.0,  None,      0.0, 1.0),
        "WindowLit":    ("#FFD98A", 0.40, 0.0,  "#FFC766", 0.7, 1.0),
        "TaxiSign":     ("#FFD23F", 0.40, 0.0,  "#FFC400", 0.55, 1.0),
        "HydrantRed":   ("#C1272D", 0.55, 0.10, None,      0.0, 1.0),
        "MetalGreen":   ("#2F5D50", 0.60, 0.30, None,      0.0, 1.0),
        "Ground":       ("#9AA08F", 1.00, 0.0,  None,      0.0, 1.0),
        "Asphalt":      ("#3C4043", 0.95, 0.0,  None,      0.0, 1.0),
        "RoadPaint":    ("#E8E8E8", 0.80, 0.0,  None,      0.0, 1.0),
    }
    for name, (col, rough, metal, emis, estr, alpha) in defs.items():
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        bsdf = m.node_tree.nodes["Principled BSDF"]
        r, g, b = hex_rgb(col)
        bsdf.inputs["Base Color"].default_value = (r, g, b, 1.0)
        bsdf.inputs["Roughness"].default_value = rough
        bsdf.inputs["Metallic"].default_value = metal
        bsdf.inputs["Alpha"].default_value = alpha
        if emis:
            er, eg, eb = hex_rgb(emis)
            if "Emission Color" in bsdf.inputs:
                bsdf.inputs["Emission Color"].default_value = (er, eg, eb, 1.0)
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = estr
        MATS[name] = m
    return MATS


def M(name):
    return MATS[name] if name else None


# ------------------------------------------------------------------- basics
def clear_scene():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()
    for coll in (bpy.data.meshes, bpy.data.curves, bpy.data.cameras,
                 bpy.data.lights, bpy.data.worlds):
        for item in list(coll):
            if item.users == 0:
                coll.remove(item)
    NAME_COUNTS.clear()


def uname(base):
    """Body, Body2, Body3 ... (never Blender's .001 suffix)."""
    if base not in NAME_COUNTS and base not in bpy.data.objects:
        NAME_COUNTS[base] = 1
        return base
    n = NAME_COUNTS.get(base, 1) + 1
    while "%s%d" % (base, n) in bpy.data.objects:
        n += 1
    NAME_COUNTS[base] = n
    return "%s%d" % (base, n)


def set_active(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def apply_tf(obj, loc=True, rot=True, scale=True):
    set_active(obj)
    bpy.ops.object.transform_apply(location=loc, rotation=rot, scale=scale)


def smooth_by_angle(obj, deg=50.0):
    """Smooth shading + applied EdgeSplit: crisp FBX normals everywhere."""
    if obj.type != "MESH":
        return
    for p in obj.data.polygons:
        p.use_smooth = True
    mod = obj.modifiers.new("edgesplit", "EDGE_SPLIT")
    mod.split_angle = math.radians(deg)
    set_active(obj)
    bpy.ops.object.modifier_apply(modifier=mod.name)


def flat_shade(obj):
    for p in obj.data.polygons:
        p.use_smooth = False


def bevel_apply(obj, width, seg=2):
    if width <= 0:
        return
    mod = obj.modifiers.new("bev", "BEVEL")
    mod.width = width
    mod.segments = seg
    set_active(obj)
    bpy.ops.object.modifier_apply(modifier=mod.name)


def assign(obj, material):
    if material:
        obj.data.materials.append(M(material))
    return obj


# --------------------------------------------------------------- primitives
def box(name, loc, dims, material, bevel_w=0.0, rot=(0, 0, 0), bevel_seg=None):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0, 0, 0))
    obj = bpy.context.active_object
    obj.name = uname(name)
    obj.dimensions = dims
    apply_tf(obj, loc=False, rot=False, scale=True)
    if bevel_w > 0:
        seg = bevel_seg if bevel_seg else (2 if bevel_w > 0.055 else 1)
        bevel_apply(obj, min(bevel_w, min(dims) * 0.45), seg)
        smooth_by_angle(obj, 42)
    assign(obj, material)
    obj.location = loc
    obj.rotation_euler = rot
    return obj


def cyl(name, loc, radius, depth, material, axis="Z", vertices=24,
        rot=(0, 0, 0), bevel_w=0.0):
    bpy.ops.mesh.primitive_cylinder_add(vertices=vertices, radius=radius,
                                        depth=depth, location=(0, 0, 0))
    obj = bpy.context.active_object
    obj.name = uname(name)
    base = {"Z": (0, 0, 0), "X": (0, math.pi / 2, 0),
            "Y": (math.pi / 2, 0, 0)}[axis]
    obj.rotation_euler = tuple(base[i] + rot[i] for i in range(3))
    apply_tf(obj, loc=False, rot=True, scale=True)
    if bevel_w > 0:
        bevel_apply(obj, min(bevel_w, radius * 0.6, depth * 0.45), 2)
    smooth_by_angle(obj, 50)
    assign(obj, material)
    obj.location = loc
    return obj


def cone_trunc(name, loc, r_bottom, r_top, depth, material, vertices=24,
               rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cone_add(vertices=vertices, radius1=r_bottom,
                                    radius2=r_top, depth=depth,
                                    location=(0, 0, 0))
    obj = bpy.context.active_object
    obj.name = uname(name)
    obj.rotation_euler = rot
    apply_tf(obj, loc=False, rot=True, scale=True)
    smooth_by_angle(obj, 50)
    assign(obj, material)
    obj.location = loc
    return obj


def sphere(name, loc, scale, material, seg=18, rings=12):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=rings,
                                         radius=1.0, location=(0, 0, 0))
    obj = bpy.context.active_object
    obj.name = uname(name)
    obj.scale = scale
    apply_tf(obj, loc=False, rot=False, scale=True)
    smooth_by_angle(obj, 70)
    assign(obj, material)
    obj.location = loc
    return obj


def ico(name, loc, radius, scale, material, subdiv=2, displace=0.0, seed=1):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=subdiv, radius=radius,
                                          location=(0, 0, 0))
    obj = bpy.context.active_object
    obj.name = uname(name)
    if displace > 0:
        rng = random.Random(seed)
        for v in obj.data.vertices:
            n = v.co.normalized()
            v.co = v.co + n * (rng.uniform(-displace, displace) * radius)
        obj.data.update()
    obj.scale = scale
    apply_tf(obj, loc=False, rot=False, scale=True)
    flat_shade(obj)
    assign(obj, material)
    obj.location = loc
    return obj


def torus(name, loc, major, minor, material, rot=(0, 0, 0),
          major_seg=24, minor_seg=12):
    bpy.ops.mesh.primitive_torus_add(major_radius=major, minor_radius=minor,
                                     major_segments=major_seg,
                                     minor_segments=minor_seg,
                                     location=(0, 0, 0))
    obj = bpy.context.active_object
    obj.name = uname(name)
    obj.rotation_euler = rot
    apply_tf(obj, loc=False, rot=True, scale=True)
    smooth_by_angle(obj, 60)
    assign(obj, material)
    obj.location = loc
    return obj


def tube(name, points, radius, material, bevel_res=2, res_u=6):
    """Bezier tube through points, converted to mesh (lamp arm, hose...)."""
    nm = uname(name)
    cu = bpy.data.curves.new(nm, "CURVE")
    cu.dimensions = "3D"
    cu.resolution_u = res_u
    cu.bevel_depth = radius
    cu.bevel_resolution = bevel_res
    cu.fill_mode = "FULL"
    sp = cu.splines.new("BEZIER")
    sp.bezier_points.add(len(points) - 1)
    for bp, p in zip(sp.bezier_points, points):
        bp.co = p
        bp.handle_left_type = "AUTO"
        bp.handle_right_type = "AUTO"
    obj = bpy.data.objects.new(nm, cu)
    bpy.context.scene.collection.objects.link(obj)
    set_active(obj)
    bpy.ops.object.convert(target="MESH")
    obj = bpy.context.active_object
    obj.name = nm
    smooth_by_angle(obj, 60)
    assign(obj, material)
    return obj


def cyl_between(name, p1, p2, radius, material, vertices=10):
    p1, p2 = Vector(p1), Vector(p2)
    d = p2 - p1
    obj = cyl(name, (0, 0, 0), radius, d.length, material, vertices=vertices)
    obj.rotation_mode = "QUATERNION"
    obj.rotation_quaternion = d.normalized().to_track_quat("Z", "Y")
    obj.location = (p1 + p2) / 2
    return obj


def box_between(name, p1, p2, width, thickness, material, bevel_w=0.0):
    """Box whose length runs p1->p2 (pillars, windshield panels...)."""
    p1, p2 = Vector(p1), Vector(p2)
    d = p2 - p1
    obj = box(name, (0, 0, 0), (width, thickness, d.length), material,
              bevel_w=bevel_w)
    obj.rotation_mode = "QUATERNION"
    obj.rotation_quaternion = d.normalized().to_track_quat("Z", "Y")
    obj.location = (p1 + p2) / 2
    return obj


# ------------------------------------------------------------ custom meshes
def mesh_obj(name, verts, faces, material, uvs=None, smooth_deg=55):
    nm = uname(name)
    me = bpy.data.meshes.new(nm + "Mesh")
    me.from_pydata(verts, [], faces)
    me.update()
    obj = bpy.data.objects.new(nm, me)
    bpy.context.scene.collection.objects.link(obj)
    uv_layer = me.uv_layers.new(name="UVMap")
    for loop in me.loops:
        if uvs:
            uv_layer.data[loop.index].uv = uvs[loop.vertex_index]
        else:
            v = verts[loop.vertex_index]
            uv_layer.data[loop.index].uv = (v[0] * 0.5, v[1] * 0.5)
    if smooth_deg:
        smooth_by_angle(obj, smooth_deg)
    else:
        flat_shade(obj)
    assign(obj, material)
    return obj


# Cross-sections for lofts: (x factor of half-width, z factor bottom->top),
# walked up the left side, across the top, down the right side, under the floor.
SECTIONS = {
    "car": [(-0.78, 0.0), (-0.95, 0.06), (-1.0, 0.28), (-0.99, 0.60),
            (-0.93, 0.85), (-0.74, 0.97), (-0.40, 1.0), (0.40, 1.0),
            (0.74, 0.97), (0.93, 0.85), (0.99, 0.60), (1.0, 0.28),
            (0.95, 0.06), (0.78, 0.0)],
    # lower body: full width up to the beltline, rounded shoulders, flat deck
    "body": [(-0.80, 0.0), (-0.96, 0.07), (-1.0, 0.30), (-1.0, 0.62),
             (-0.98, 0.85), (-0.90, 0.96), (-0.55, 1.0), (0.55, 1.0),
             (0.90, 0.96), (0.98, 0.85), (1.0, 0.62), (1.0, 0.30),
             (0.96, 0.07), (0.80, 0.0)],
    "van": [(-0.84, 0.0), (-0.97, 0.05), (-1.0, 0.22), (-1.0, 0.68),
            (-0.96, 0.90), (-0.82, 0.98), (-0.45, 1.0), (0.45, 1.0),
            (0.82, 0.98), (0.96, 0.90), (1.0, 0.68), (1.0, 0.22),
            (0.97, 0.05), (0.84, 0.0)],
    "box": [(-0.88, 0.0), (-0.98, 0.04), (-1.0, 0.18), (-1.0, 0.78),
            (-0.97, 0.93), (-0.86, 0.99), (-0.50, 1.0), (0.50, 1.0),
            (0.86, 0.99), (0.97, 0.93), (1.0, 0.78), (1.0, 0.18),
            (0.98, 0.04), (0.88, 0.0)],
}


def loft(name, stations, material, section="car", smooth_deg=55):
    """Lofted body: stations are (y, half_width, z_bottom, z_top), rear->front.
    This is what gives the cars a real curved silhouette (sloped bonnet,
    raked windscreen, rounded roof and shoulders) instead of a box."""
    sec = SECTIONS[section]
    n = len(sec)
    verts, uvs = [], []
    for (y, hw, zb, zt) in stations:
        for j, (xf, zf) in enumerate(sec):
            verts.append((xf * hw, y, zb + zf * (zt - zb)))
            uvs.append((j / (n - 1) * 2.0, y * 0.5))
    faces = []
    for i in range(len(stations) - 1):
        for j in range(n):
            j2 = (j + 1) % n
            faces.append((i * n + j, i * n + j2, (i + 1) * n + j2, (i + 1) * n + j))
    for idx, flip in ((0, True), (len(stations) - 1, False)):
        y, hw, zb, zt = stations[idx]
        ci = len(verts)
        verts.append((0.0, y, (zb + zt) / 2))
        uvs.append((0.5, y * 0.5))
        for j in range(n):
            j2 = (j + 1) % n
            if flip:
                faces.append((ci, idx * n + j2, idx * n + j))
            else:
                faces.append((ci, idx * n + j, idx * n + j2))
    return mesh_obj(name, verts, faces, material, uvs, smooth_deg=smooth_deg)


def lathe(name, profile, material, segments=28, loc=(0, 0, 0), smooth_deg=55):
    """Surface of revolution around Z. profile = [(radius, z), ...] bottom->top."""
    verts, uvs = [], []
    for (r, z) in profile:
        for s in range(segments):
            a = 2 * math.pi * s / segments
            verts.append((r * math.cos(a), r * math.sin(a), z))
            uvs.append((s / segments * 2.0, z))
    faces = []
    for i in range(len(profile) - 1):
        for s in range(segments):
            s2 = (s + 1) % segments
            faces.append((i * segments + s, i * segments + s2,
                          (i + 1) * segments + s2, (i + 1) * segments + s))
    # bottom cap (faces down) and top cap (faces up)
    for idx, flip in ((0, True), (len(profile) - 1, False)):
        r, z = profile[idx]
        if r < 0.005:
            continue
        ci = len(verts)
        verts.append((0.0, 0.0, z))
        uvs.append((0.5, z))
        for s in range(segments):
            s2 = (s + 1) % segments
            if flip:
                faces.append((ci, idx * segments + s2, idx * segments + s))
            else:
                faces.append((ci, idx * segments + s, idx * segments + s2))
    obj = mesh_obj(name, verts, faces, material, uvs, smooth_deg=smooth_deg)
    obj.location = loc
    return obj


def arch_trim(name, center, radius, tube_r, material, arc_seg=12, tube_seg=6):
    """Half-torus wheel-arch flare in the Y-Z plane."""
    cx, cy, cz = center
    verts, uvs = [], []
    for i in range(arc_seg + 1):
        th = -0.45 + (math.pi + 0.9) * i / arc_seg
        radial = Vector((0, math.cos(th), math.sin(th)))
        c = Vector((cx, cy, cz)) + radial * radius
        for j in range(tube_seg):
            ph = 2 * math.pi * j / tube_seg
            off = Vector((math.cos(ph), 0, 0)) * tube_r + radial * (math.sin(ph) * tube_r)
            verts.append(tuple(c + off))
            uvs.append((i / arc_seg * 2.0, j / tube_seg))
    faces = []
    for i in range(arc_seg):
        for j in range(tube_seg):
            j2 = (j + 1) % tube_seg
            a = i * tube_seg + j
            faces.append((a, i * tube_seg + j2, (i + 1) * tube_seg + j2,
                          (i + 1) * tube_seg + j))
    return mesh_obj(name, verts, faces, material, uvs, smooth_deg=60)


def join_objects(objs, name):
    """Join parts into one object (materials preserved). Parts are baked to
    world space first, so the joined origin is the asset origin - except
    wheels, whose parts are built around (0,0,0) and moved afterwards."""
    objs = [o for o in objs if o]
    for o in objs:
        apply_tf(o)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    obj = bpy.context.active_object
    obj.name = uname(name)
    return obj


def cut_with(obj, cutter):
    """Boolean-difference a cutter out of obj, then delete the cutter.
    Used to open real window apertures so the interior shows through glass
    instead of paint-coloured bodywork."""
    mod = obj.modifiers.new("cut", "BOOLEAN")
    mod.operation = "DIFFERENCE"
    mod.solver = "EXACT"
    mod.object = cutter
    set_active(obj)
    bpy.ops.object.modifier_apply(modifier=mod.name)
    mesh = cutter.data
    bpy.data.objects.remove(cutter, do_unlink=True)
    if mesh and mesh.users == 0:
        bpy.data.meshes.remove(mesh)
    return obj


# ------------------------------------------------------- finalize / measure
def mesh_objects():
    return [o for o in bpy.context.scene.objects if o.type == "MESH"]


def count_tris(objs):
    return sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs)


def bounds(objs):
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    pts = []
    for o in objs:
        eo = o.evaluated_get(dg)
        pts.extend(eo.matrix_world @ v.co for v in eo.data.vertices)
    mn = [min(p[i] for p in pts) for i in range(3)]
    mx = [max(p[i] for p in pts) for i in range(3)]
    return mn, mx, [mx[i] - mn[i] for i in range(3)]


def finalize(root_name):
    """Ensure UVs, bake transforms (wheels keep their pivot), add root empty."""
    objs = mesh_objects()
    for obj in objs:
        if not obj.data.uv_layers:
            set_active(obj)
            bpy.ops.object.mode_set(mode="EDIT")
            bpy.ops.mesh.select_all(action="SELECT")
            try:
                bpy.ops.uv.smart_project(angle_limit=1.15)
            except Exception:
                pass
            bpy.ops.object.mode_set(mode="OBJECT")
        if not obj.name.startswith("Wheel_"):
            apply_tf(obj)
    root = bpy.data.objects.new(root_name, None)
    bpy.context.scene.collection.objects.link(root)
    root.empty_display_type = "PLAIN_AXES"
    root.empty_display_size = 0.5
    for obj in objs:
        obj.parent = root
        obj.matrix_parent_inverse = root.matrix_world.inverted()
    bpy.context.view_layer.update()
    return root


def export_asset(name, outdir):
    root = finalize(name)
    objs = mesh_objects()
    tris = count_tris(objs)
    mn, mx, dims = bounds(objs)
    os.makedirs(outdir, exist_ok=True)
    path = os.path.join(outdir, name + ".fbx")
    bpy.ops.object.select_all(action="DESELECT")
    root.select_set(True)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True,
        axis_forward="-Z", axis_up="Y",
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=False, object_types={"EMPTY", "MESH"},
        use_mesh_modifiers=True, mesh_smooth_type="FACE",
        use_tspace=False, add_leaf_bones=False)
    info = {
        "asset": name, "file": path, "bytes": os.path.getsize(path),
        "tris": tris, "objects": sorted(o.name for o in objs),
        "min": [round(v, 3) for v in mn], "max": [round(v, 3) for v in mx],
        "dims_m": [round(v, 3) for v in dims],
    }
    print("ASSET " + json.dumps(info))
    return info


# ---------------------------------------------------------- vehicle helpers
def make_wheel(name, center, radius, width, side, style="car"):
    """One joined object, pivot at the wheel centre, spin axis = X.
    side: -1 left / +1 right (rim face points outwards)."""
    parts = []
    minor = width / 2
    major = radius - minor
    parts.append(torus("tmp", (0, 0, 0), major, minor, "Tire",
                       rot=(0, math.pi / 2, 0), major_seg=18, minor_seg=9))
    rim_mat = "Chrome" if style == "car" else "Trim"
    rim_r = radius * 0.60
    # brake disc + rim barrel
    parts.append(cyl("tmp", (-side * width * 0.10, 0, 0), radius * 0.46,
                     width * 0.35, "Trim", axis="X", vertices=16))
    parts.append(cyl("tmp", (0, 0, 0), rim_r, width * 0.72, rim_mat,
                     axis="X", vertices=16))
    if style == "car":
        for k in range(5):
            a = 2 * math.pi * k / 5 + 0.3
            d = Vector((0, math.cos(a), math.sin(a)))
            spoke = box("tmp", (side * (width / 2 - 0.028),
                                d.y * rim_r * 0.48, d.z * rim_r * 0.48),
                        (0.045, rim_r * 1.12, rim_r * 0.24), "Chrome",
                        bevel_w=0.012, rot=(a, 0, 0))
            parts.append(spoke)
    else:  # steel wheel: ring of lug holes faked with dark studs
        for k in range(6):
            a = 2 * math.pi * k / 6
            parts.append(cyl("tmp", (side * (width * 0.37),
                                     math.cos(a) * rim_r * 0.55,
                                     math.sin(a) * rim_r * 0.55),
                             radius * 0.07, 0.03, "Chrome", axis="X",
                             vertices=10))
    parts.append(cyl("tmp", (side * width * 0.30, 0, 0), radius * 0.20,
                     width * 0.55, rim_mat, axis="X", vertices=14))
    parts.append(cyl("tmp", (side * (width / 2 - 0.01), 0, 0), radius * 0.11,
                     0.035, "Chrome", axis="X", vertices=14))
    wheel = join_objects(parts, name)
    wheel.location = center
    return wheel


def wheel_positions(wheelbase, track_x, y_offset=0.0):
    return {
        "FL": (-track_x, y_offset + wheelbase / 2),
        "FR": (track_x, y_offset + wheelbase / 2),
        "RL": (-track_x, y_offset - wheelbase / 2),
        "RR": (track_x, y_offset - wheelbase / 2),
    }


def add_wheels(positions, radius, width, style="car"):
    for key, (x, y) in positions.items():
        make_wheel("Wheel_" + key, (x, y, radius), radius, width,
                   1 if x > 0 else -1, style)


def arch_disc(name, center, radius, thickness, material, seg=16):
    """Dark half-disc behind the tyre faking the arch opening. The arc runs
    past horizontal at both ends but never below z=0."""
    cx, cy, cz = center
    verts, uvs = [], []
    for sx in (-thickness / 2, thickness / 2):
        verts.append((cx + sx, cy, cz))
        uvs.append((0.5, 0.5))
        for i in range(seg + 1):
            th = -0.5 + (math.pi + 1.0) * i / seg
            verts.append((cx + sx, cy + radius * math.cos(th),
                          cz + radius * math.sin(th)))
            uvs.append((0.5 + 0.5 * math.cos(th), 0.5 + 0.5 * math.sin(th)))
    ring = seg + 2  # centre + arc points, per side
    faces = []
    for i in range(seg):
        faces.append((ring, ring + 1 + i, ring + 2 + i))          # +X face
        faces.append((0, 2 + i, 1 + i))                            # -X face
        a, b = 1 + i, 2 + i
        faces.append((a, b, ring + b, ring + a))                   # rim
    a, b = 1, seg + 1
    faces.append((a, ring + a, ring + b, b))                       # bottom chord
    return mesh_obj(name, verts, faces, material, uvs, smooth_deg=0)


def add_arches(positions, wheel_radius, half_width, tube_r=0.045):
    for key, (x, y) in positions.items():
        s = 1 if x > 0 else -1
        arch_disc("Trim", (s * (half_width - 0.015), y, wheel_radius),
                  wheel_radius + 0.075, 0.04, "Trim")
        arch_trim("Trim", (s * (half_width + 0.005), y, wheel_radius),
                  wheel_radius + 0.085, tube_r, "Trim")


def seat_parts(x, y, base_z, width=0.52, back_h=0.62, material="Interior"):
    parts = [box("tmp", (x, y, base_z), (width, 0.52, 0.15), material,
                 bevel_w=0.05)]
    parts.append(box("tmp", (x, y - 0.30, base_z + back_h / 2),
                     (width, 0.15, back_h), material, bevel_w=0.05,
                     rot=(math.radians(-13), 0, 0)))
    parts.append(box("tmp", (x, y - 0.40, base_z + back_h + 0.10),
                     (0.27, 0.11, 0.19), material, bevel_w=0.04,
                     rot=(math.radians(-13), 0, 0)))
    return parts


def make_driver(seat_x, seat_y, base_z, steer_y, steer_z, scale=1.0):
    """Simple seated silhouette, single object named Driver."""
    s = scale
    parts = []
    torso_z = base_z + 0.36 * s
    parts.append(sphere("tmp", (seat_x, seat_y - 0.10 * s, torso_z),
                        (0.205 * s, 0.155 * s, 0.27 * s), "Shirt", seg=14, rings=10))
    parts.append(sphere("tmp", (seat_x, seat_y + 0.02 * s, base_z + 0.08 * s),
                        (0.19 * s, 0.20 * s, 0.14 * s), "Pants", seg=14, rings=10))
    head_z = torso_z + 0.34 * s
    parts.append(sphere("tmp", (seat_x, seat_y - 0.06 * s, head_z),
                        (0.112 * s, 0.118 * s, 0.125 * s), "Skin", seg=14, rings=10))
    parts.append(sphere("tmp", (seat_x, seat_y - 0.10 * s, head_z + 0.045 * s),
                        (0.118 * s, 0.120 * s, 0.095 * s), "Hair", seg=14, rings=10))
    for side in (-1, 1):
        shoulder = (seat_x + side * 0.20 * s, seat_y - 0.06 * s,
                    torso_z + 0.16 * s)
        hand = (seat_x + side * 0.17 * s, steer_y - 0.04, steer_z + 0.03)
        elbow = (seat_x + side * 0.27 * s, seat_y + 0.16 * s,
                 torso_z - 0.10 * s)
        parts.append(cyl_between("tmp", shoulder, elbow, 0.052 * s, "Shirt"))
        parts.append(cyl_between("tmp", elbow, hand, 0.044 * s, "Skin"))
        parts.append(sphere("tmp", hand, (0.05 * s,) * 3, "Skin",
                            seg=10, rings=7))
        hip = (seat_x + side * 0.11 * s, seat_y + 0.08 * s, base_z + 0.06 * s)
        knee = (seat_x + side * 0.14 * s, seat_y + 0.44 * s, base_z + 0.02 * s)
        foot = (seat_x + side * 0.13 * s, seat_y + 0.66 * s,
                max(0.16, base_z - 0.38 * s))
        parts.append(cyl_between("tmp", hip, knee, 0.075 * s, "Pants"))
        parts.append(cyl_between("tmp", knee, foot, 0.058 * s, "Pants"))
    return join_objects(parts, "Driver")


def add_mirrors(y, z, half_width, scale=1.0, arm_len=0.13):
    for s in (-1, 1):
        cyl_between("Trim", (s * (half_width - 0.04), y, z - 0.05 * scale),
                    (s * (half_width + arm_len * 0.7), y + 0.02, z),
                    0.022 * scale, "Trim", vertices=8)
        box("Trim", (s * (half_width + arm_len), y, z),
            (0.07 * scale, 0.20 * scale, 0.13 * scale), "Trim",
            bevel_w=0.03 * scale)
        box("Glass", (s * (half_width + arm_len), y - 0.105 * scale, z),
            (0.055 * scale, 0.015, 0.105 * scale), "Glass")


def add_lights(front_y, rear_y, half_width, head_z, tail_z, head_w=0.42,
               tail_w=0.44, head_h=0.16, tail_h=0.14, inset=0.30):
    for s, side in ((-1, "L"), (1, "R")):
        x = s * (half_width - inset)
        box("Headlight_" + side, (x, front_y, head_z),
            (head_w, 0.07, head_h), "LightF", bevel_w=0.035,
            rot=(math.radians(-8), 0, s * math.radians(-6)))
        box("Taillight_" + side, (x, rear_y, tail_z),
            (tail_w, 0.06, tail_h), "LightR", bevel_w=0.03)
        box("Turn_" + side + "F", (s * (half_width - 0.07), front_y - 0.10,
                                   head_z - 0.02),
            (0.13, 0.16, 0.11), "Turn", bevel_w=0.03)
        box("Turn_" + side + "R", (s * (half_width - 0.07), rear_y + 0.08,
                                   tail_z),
            (0.13, 0.14, 0.11), "Turn", bevel_w=0.03)


# ------------------------------------------------------------------- cars
SMALL_CARS = {
    "car_sedan": dict(
        paint="#2456A6", length=4.30, width=1.85, wheelbase=2.70, y_off=0.0,
        body=[(-2.15, 0.84, 0.32, 0.92), (-2.05, 0.90, 0.24, 0.98),
              (-1.70, 0.925, 0.20, 1.00), (-1.15, 0.925, 0.18, 0.98),
              (-0.40, 0.92, 0.18, 0.95), (0.40, 0.92, 0.18, 0.94),
              (1.00, 0.925, 0.18, 0.96), (1.50, 0.92, 0.20, 0.92),
              (1.90, 0.90, 0.24, 0.84), (2.12, 0.84, 0.30, 0.74),
              (2.15, 0.80, 0.36, 0.68)],
        cabin=[(-1.30, 0.76, 0.88, 0.99), (-1.05, 0.80, 0.88, 1.28),
               (-0.70, 0.79, 0.88, 1.43), (-0.10, 0.78, 0.88, 1.45),
               (0.45, 0.78, 0.88, 1.43), (0.80, 0.79, 0.88, 1.24),
               (1.08, 0.80, 0.88, 0.97)],
        roof=[(-0.78, 0.66, 1.36, 1.455), (-0.40, 0.68, 1.39, 1.465),
              (0.10, 0.68, 1.40, 1.465), (0.52, 0.66, 1.36, 1.45)],
        a_pillar=((1.02, 0.96), (0.48, 1.43)),
        c_pillar=((-1.24, 0.97), (-0.72, 1.43)),
        tail_z=0.88, bench_y=-0.82, spoiler=False, taxi=False),
    "car_hatch": dict(
        paint="#C1272D", length=4.15, width=1.85, wheelbase=2.62, y_off=-0.05,
        body=[(-2.075, 0.82, 0.34, 0.96), (-2.00, 0.89, 0.25, 1.01),
              (-1.55, 0.925, 0.20, 1.02), (-0.70, 0.925, 0.18, 0.98),
              (0.30, 0.92, 0.18, 0.95), (1.00, 0.925, 0.18, 0.96),
              (1.50, 0.92, 0.20, 0.92), (1.88, 0.90, 0.24, 0.84),
              (2.05, 0.84, 0.30, 0.74), (2.075, 0.80, 0.36, 0.68)],
        cabin=[(-1.62, 0.74, 0.88, 1.00), (-1.45, 0.78, 0.88, 1.32),
               (-1.10, 0.79, 0.88, 1.455), (-0.30, 0.78, 0.88, 1.48),
               (0.40, 0.78, 0.88, 1.46), (0.80, 0.79, 0.88, 1.26),
               (1.08, 0.80, 0.88, 0.97)],
        roof=[(-1.15, 0.66, 1.38, 1.47), (-0.50, 0.68, 1.41, 1.49),
              (0.15, 0.68, 1.41, 1.49), (0.50, 0.66, 1.38, 1.47)],
        a_pillar=((1.02, 0.96), (0.48, 1.45)),
        c_pillar=((-1.52, 1.00), (-1.08, 1.46)),
        tail_z=0.94, bench_y=-0.95, spoiler=True, taxi=False),
}
SMALL_CARS["car_taxi"] = dict(SMALL_CARS["car_sedan"], paint="#F2B705",
                              taxi=True)


def build_small_car(kind):
    cfg = SMALL_CARS[kind]
    make_materials(paint=cfg["paint"])
    L, W = cfg["length"], cfg["width"]
    hw = W / 2
    loft("Body", cfg["body"], "Paint", section="body")
    loft("Glass", cfg["cabin"], "Glass", section="car")
    loft("Body", cfg["roof"], "Paint", section="car")  # Body2 = roof panel
    # pillars over the glasshouse
    (ay1, az1), (ay2, az2) = cfg["a_pillar"]
    (cy1, cz1), (cy2, cz2) = cfg["c_pillar"]
    for s in (-1, 1):
        box_between("Body", (s * 0.78, ay1, az1), (s * 0.66, ay2, az2),
                    0.10, 0.06, "Paint", bevel_w=0.02)
        box_between("Body", (s * 0.78, cy1, cz1), (s * 0.66, cy2, cz2),
                    0.17, 0.06, "Paint", bevel_w=0.02)
        box("Trim", (s * 0.785, -0.08, 1.18), (0.04, 0.07, 0.48), "Trim")
        box("Chrome", (s * 0.80, -0.05, 0.965), (0.025, 2.10, 0.035),
            "Chrome")
        # door handles + side skirt
        for hy in (0.30, -0.60):
            box("Chrome", (s * 0.89, hy, 0.87), (0.03, 0.20, 0.035),
                "Chrome", bevel_w=0.012)
        box("Trim", (s * 0.90, -0.02, 0.24), (0.06, 1.85, 0.16), "Trim",
            bevel_w=0.03)
    # bumpers, grille, intake, fog lamps
    box("Trim", (0, L / 2 - 0.11, 0.42), (1.72, 0.20, 0.30), "Trim",
        bevel_w=0.08)
    box("Trim", (0, -L / 2 + 0.11, 0.45), (1.74, 0.20, 0.32), "Trim",
        bevel_w=0.08)
    box("Trim", (0, L / 2 - 0.01, 0.65), (0.88, 0.06, 0.17), "Trim",
        bevel_w=0.03)
    for gz in (0.60, 0.70):
        box("Chrome", (0, L / 2 + 0.025, gz), (0.80, 0.02, 0.03), "Chrome")
    box("Trim", (0, L / 2 - 0.005, 0.40), (1.05, 0.05, 0.14), "Trim",
        bevel_w=0.03)
    for s in (-1, 1):
        box("Headlight", (s * 0.64, L / 2 - 0.005, 0.40),
            (0.26, 0.04, 0.09), "LightF", bevel_w=0.03)
    add_lights(L / 2 - 0.02, -L / 2 + 0.01, hw, head_z=0.68,
               tail_z=cfg["tail_z"], head_w=0.44, inset=0.30)
    add_mirrors(0.80, 1.10, 0.80, scale=1.0)
    box("Plate", (0, L / 2 + 0.015, 0.42), (0.44, 0.03, 0.13), "Plate",
        bevel_w=0.01)
    box("Plate", (0, -L / 2 - 0.015, 0.72), (0.44, 0.03, 0.13), "Plate",
        bevel_w=0.01)
    cyl("Chrome", (0.62, -L / 2 + 0.05, 0.24), 0.035, 0.16, "Chrome",
        axis="Y", vertices=14)
    box("Trim", (0, 0.74, 1.33), (0.26, 0.03, 0.09), "Trim")  # rear-view
    if cfg["spoiler"]:
        box("Body", (0, -1.60, 1.43), (1.18, 0.32, 0.045), "Paint",
            bevel_w=0.02, rot=(math.radians(13), 0, 0))
        for s in (-1, 1):
            box("Trim", (s * 0.45, -1.52, 1.36), (0.06, 0.16, 0.11), "Trim")
    if cfg["taxi"]:
        box("Trim", (0, -0.05, 1.495), (0.52, 0.24, 0.05), "Trim",
            bevel_w=0.015)
        box("TaxiSign", (0, -0.05, 1.62), (0.56, 0.26, 0.20), "TaxiSign",
            bevel_w=0.04)
        for s in (-1, 1):
            for i in range(11):
                mat = "Trim" if i % 2 == 0 else "Plate"
                box("TrimChecker" if i % 2 == 0 else "PlateChecker",
                    (s * 0.93, -0.95 + i * 0.19, 0.62), (0.02, 0.17, 0.11),
                    mat)
    # interior: dash, console, seats, bench, steering wheel
    parts = [box("tmp", (0, 0.84, 1.00), (1.45, 0.36, 0.24), "Interior",
                 bevel_w=0.06),
             box("tmp", (0, 0.30, 0.72), (0.28, 0.85, 0.22), "Interior",
                 bevel_w=0.05)]
    for sx in (-0.40, 0.40):
        parts += seat_parts(sx, 0.02, 0.62)
    by = cfg["bench_y"]
    parts.append(box("tmp", (0, by, 0.62), (1.28, 0.52, 0.16), "Interior",
                     bevel_w=0.05))
    parts.append(box("tmp", (0, by - 0.30, 0.94), (1.28, 0.16, 0.60),
                     "Interior", bevel_w=0.05,
                     rot=(math.radians(-13), 0, 0)))
    parts.append(torus("tmp", (-0.40, 0.56, 1.04), 0.185, 0.024, "Interior",
                       rot=(math.radians(68), 0, 0), major_seg=20,
                       minor_seg=8))
    parts.append(cyl_between("tmp", (-0.40, 0.80, 0.95), (-0.40, 0.58, 1.03),
                             0.028, "Interior"))
    join_objects(parts, "Interior")
    make_driver(-0.40, 0.02, 0.62, steer_y=0.56, steer_z=1.04)
    # wheels + arches
    pos = wheel_positions(cfg["wheelbase"], hw - 0.11 + 0.01, cfg["y_off"])
    add_arches(pos, 0.33, hw)
    add_wheels(pos, 0.33, 0.22, style="car")


def build_van():
    make_materials(paint="#D8DDE2", paint_alt="#8A939C")
    body = loft("Body", [(-2.45, 0.92, 0.34, 1.88), (-2.38, 0.96, 0.26, 1.93),
                  (-2.00, 0.975, 0.22, 1.95), (-0.50, 0.975, 0.22, 1.95),
                  (0.90, 0.97, 0.22, 1.93), (1.35, 0.96, 0.22, 1.72),
                  (1.75, 0.95, 0.22, 1.32), (2.15, 0.93, 0.24, 1.18),
                  (2.42, 0.88, 0.30, 1.05), (2.45, 0.84, 0.38, 0.98)],
         "Paint", section="van", smooth_deg=0)
    cut_with(body, box_between("tmp", (0, 1.84, 1.26), (0, 1.30, 1.78),
                               1.62, 0.60, None))
    for sgn in (-1, 1):
        cut_with(body, box("tmp", (sgn * 0.97, 1.12, 1.52),
                           (0.30, 0.90, 0.46), None))
        cut_with(body, box("tmp", (sgn * 0.97, -0.95, 1.55),
                           (0.30, 2.20, 0.48), None))
    cut_with(body, box("tmp", (0, -2.45, 1.52), (1.22, 0.30, 0.48), None))
    smooth_by_angle(body, 55)
    # glass: windscreen panel, side windows, rear window
    box_between("Glass", (0, 1.82, 1.28), (0, 1.32, 1.76), 1.60, 0.035,
                "Glass")
    for s in (-1, 1):
        box("Glass", (s * 0.972, 1.12, 1.52), (0.03, 0.98, 0.52), "Glass",
            bevel_w=0.02)
        box("Glass", (s * 0.978, -0.95, 1.55), (0.03, 2.30, 0.55), "Glass",
            bevel_w=0.02)
        for py in (0.62, -0.20, -1.70):
            box("Trim", (s * 0.985, py, 1.55), (0.025, 0.07, 0.58), "Trim")
        box("Trim", (s * 0.98, -0.55, 1.08), (0.025, 2.40, 0.045), "Trim")
        box("Trim", (s * 0.978, -0.10, 0.62), (0.02, 4.30, 0.22), "Trim")
        for hy in (0.78, 0.30):
            box("Chrome", (s * 0.99, hy, 1.12), (0.03, 0.20, 0.04),
                "Chrome", bevel_w=0.012)
    box("Glass", (0, -2.46, 1.52), (1.30, 0.03, 0.55), "Glass", bevel_w=0.02)
    box("Trim", (0, -2.465, 1.10), (0.03, 0.02, 1.45), "Trim")
    # bumpers / grille / lights / mirrors / plates
    box("Trim", (0, 2.36, 0.48), (1.86, 0.22, 0.34), "Trim", bevel_w=0.08)
    box("Trim", (0, -2.38, 0.48), (1.88, 0.22, 0.34), "Trim", bevel_w=0.08)
    box("Trim", (0, 2.45, 0.82), (1.05, 0.06, 0.22), "Trim", bevel_w=0.03)
    box("Chrome", (0, 2.49, 0.82), (0.95, 0.02, 0.05), "Chrome")
    add_lights(2.43, -2.45, 0.975, head_z=0.92, tail_z=1.02, head_w=0.46,
               head_h=0.20, tail_w=0.28, tail_h=0.58, inset=0.32)
    add_mirrors(1.58, 1.58, 0.96, scale=1.18, arm_len=0.16)
    box("Plate", (0, 2.485, 0.48), (0.44, 0.03, 0.13), "Plate", bevel_w=0.01)
    box("Plate", (0, -2.475, 0.85), (0.44, 0.03, 0.13), "Plate", bevel_w=0.01)
    # interior
    parts = [box("tmp", (0, 1.58, 1.20), (1.65, 0.38, 0.26), "Interior",
                 bevel_w=0.06)]
    for sx in (-0.45, 0.45):
        parts += seat_parts(sx, 1.05, 0.78, width=0.56)
    for ry in (0.05, -1.05):
        parts.append(box("tmp", (0, ry, 0.78), (1.55, 0.52, 0.16),
                         "Interior", bevel_w=0.05))
        parts.append(box("tmp", (0, ry - 0.32, 1.12), (1.55, 0.16, 0.62),
                         "Interior", bevel_w=0.05,
                         rot=(math.radians(-10), 0, 0)))
    parts.append(torus("tmp", (-0.45, 1.40, 1.30), 0.20, 0.026, "Interior",
                       rot=(math.radians(66), 0, 0), major_seg=20,
                       minor_seg=8))
    parts.append(cyl_between("tmp", (-0.45, 1.56, 1.20), (-0.45, 1.42, 1.28),
                             0.03, "Interior"))
    join_objects(parts, "Interior")
    make_driver(-0.45, 1.05, 0.78, steer_y=1.40, steer_z=1.30)
    pos = wheel_positions(3.05, 0.865, y_offset=0.10)
    add_arches(pos, 0.36, 0.975, tube_r=0.05)
    add_wheels(pos, 0.36, 0.24, style="car")


def build_bus():
    make_materials(paint="#0E7C86", paint_alt="#F2F4F4")
    body = loft("Body", [(-5.00, 1.18, 0.42, 2.92), (-4.90, 1.24, 0.32, 3.04),
                  (-4.40, 1.25, 0.28, 3.10), (3.80, 1.25, 0.28, 3.10),
                  (4.55, 1.24, 0.30, 3.06), (4.92, 1.20, 0.36, 2.98),
                  (5.00, 1.14, 0.46, 2.82)], "Paint", section="box",
                smooth_deg=0)
    cut_with(body, box("tmp", (0, 5.00, 2.02), (1.98, 0.40, 1.10), None))
    for sgn in (-1, 1):
        cut_with(body, box("tmp", (sgn * 1.25, -0.40, 2.25),
                           (0.40, 7.45, 0.86), None))
    cut_with(body, box("tmp", (1.25, 4.18, 1.48), (0.40, 1.04, 1.90), None))
    cut_with(body, box("tmp", (0, -5.00, 2.25), (1.62, 0.40, 0.82), None))
    smooth_by_angle(body, 55)
    box("PaintAlt", (0, -0.20, 3.09), (2.24, 8.70, 0.10), "PaintAlt",
        bevel_w=0.05)  # white roof cap
    for py in (2.60, -0.60):
        box("Chrome", (0, py, 3.16), (1.35, 2.10, 0.12), "Chrome",
            bevel_w=0.06)  # roof A/C pods
    # windscreen + destination sign + side window bands
    box("Glass", (0, 5.005, 2.02), (2.06, 0.04, 1.18), "Glass", bevel_w=0.03)
    box("Trim", (0, 4.99, 2.78), (1.55, 0.05, 0.34), "Trim",
        rot=(math.radians(-16), 0, 0))
    box("LampGlow", (0, 5.02, 2.78), (1.42, 0.02, 0.24), "LampGlow",
        rot=(math.radians(-16), 0, 0))
    for s in (-1, 1):
        box("Glass", (s * 1.252, -0.40, 2.25), (0.03, 7.60, 0.95), "Glass",
            bevel_w=0.02)
        for i in range(7):
            box("Trim", (s * 1.26, -3.95 + i * 1.18, 2.25),
                (0.025, 0.08, 0.98), "Trim")
        box("PaintAltStripe", (s * 1.252, -0.20, 1.08), (0.02, 9.20, 0.34),
            "PaintAlt")
        box("Trim", (s * 1.252, -0.20, 0.42), (0.02, 9.20, 0.16), "Trim")
    box("Glass", (0, -5.005, 2.25), (1.70, 0.04, 0.90), "Glass", bevel_w=0.03)
    # front door (right side, ahead of the front axle)
    box("Glass", (1.262, 4.18, 1.48), (0.03, 1.12, 1.98), "Glass",
        bevel_w=0.02)
    box("Trim", (1.27, 4.18, 1.48), (0.02, 0.06, 1.98), "Trim")
    box("Trim", (1.24, 4.18, 0.38), (0.30, 1.10, 0.10), "Trim")
    # bumpers / lights / mirrors / plates
    box("Trim", (0, 4.98, 0.55), (2.36, 0.18, 0.36), "Trim", bevel_w=0.07)
    box("Trim", (0, -4.98, 0.55), (2.36, 0.18, 0.36), "Trim", bevel_w=0.07)
    box("Trim", (0, 5.01, 1.02), (1.30, 0.05, 0.30), "Trim", bevel_w=0.03)
    add_lights(5.02, -5.02, 1.25, head_z=0.98, tail_z=1.30, head_w=0.52,
               head_h=0.26, tail_w=0.24, tail_h=0.80, inset=0.38)
    add_mirrors(4.80, 2.55, 1.22, scale=1.55, arm_len=0.22)
    box("Plate", (0, 5.085, 0.55), (0.46, 0.03, 0.14), "Plate", bevel_w=0.01)
    box("Plate", (0, -5.085, 0.80), (0.46, 0.03, 0.14), "Plate", bevel_w=0.01)
    # interior: floor, dash, driver seat, passenger rows, big wheel
    parts = [box("tmp", (0, -0.10, 0.72), (2.30, 9.30, 0.10), "Interior"),
             box("tmp", (-0.55, 4.58, 1.42), (1.55, 0.42, 0.34), "Interior",
                 bevel_w=0.06)]
    parts += seat_parts(-0.72, 3.85, 1.02, width=0.58, back_h=0.72)
    for row in range(7):
        ry = 2.30 - row * 1.02
        for sx in (-0.63, 0.63):
            parts.append(box("tmp", (sx, ry, 1.04), (1.02, 0.48, 0.14),
                             "Interior"))
            parts.append(box("tmp", (sx, ry - 0.30, 1.44),
                             (1.02, 0.14, 0.78), "Interior",
                             rot=(math.radians(-9), 0, 0)))
    parts.append(torus("tmp", (-0.72, 4.24, 1.58), 0.26, 0.030, "Interior",
                       rot=(math.radians(62), 0, 0), major_seg=22,
                       minor_seg=8))
    parts.append(cyl_between("tmp", (-0.72, 4.56, 1.44), (-0.72, 4.27, 1.55),
                             0.035, "Interior"))
    join_objects(parts, "Interior")
    make_driver(-0.72, 3.85, 1.02, steer_y=4.24, steer_z=1.58, scale=1.05)
    pos = {"FL": (-1.09, 3.10), "FR": (1.09, 3.10),
           "RL": (-1.09, -2.50), "RR": (1.09, -2.50)}
    add_arches(pos, 0.48, 1.25, tube_r=0.06)
    add_wheels(pos, 0.48, 0.34, style="steel")


def build_truck():
    make_materials(paint="#E07B24", paint_alt="#F2F2F0")
    # cab
    body = loft("Body", [(1.02, 1.00, 0.38, 2.52), (1.70, 1.05, 0.30, 2.62),
                  (2.25, 1.05, 0.30, 2.30), (2.70, 1.03, 0.30, 1.55),
                  (3.05, 1.00, 0.34, 1.35), (3.25, 0.94, 0.45, 1.22)],
         "Paint", section="van", smooth_deg=0)
    cut_with(body, box_between("tmp", (0, 2.76, 1.48), (0, 2.20, 2.36),
                               1.70, 0.60, None))
    for sgn in (-1, 1):
        cut_with(body, box("tmp", (sgn * 1.05, 1.95, 2.02),
                           (0.30, 0.97, 0.64), None))
    smooth_by_angle(body, 55)
    box_between("Glass", (0, 2.74, 1.50), (0, 2.22, 2.34), 1.78, 0.035,
                "Glass")
    for s in (-1, 1):
        box("Glass", (s * 1.052, 1.95, 2.02), (0.03, 1.05, 0.72), "Glass",
            bevel_w=0.02)
        box("Chrome", (s * 1.06, 1.55, 1.52), (0.03, 0.20, 0.04), "Chrome",
            bevel_w=0.012)
        box("Trim", (s * 1.02, 1.95, 0.68), (0.34, 0.85, 0.08), "Trim")
        box("Trim", (s * 0.98, 1.95, 0.42), (0.30, 0.85, 0.08), "Trim")
    # cargo box (bau) + rear doors + stripe
    box("PaintAlt", (0, -1.18, 1.72), (2.30, 4.14, 2.36), "PaintAlt",
        bevel_w=0.06)
    for s in (-1, 1):
        box("BodyStripe", (s * 1.152, -1.18, 1.05), (0.02, 3.95, 0.34),
            "Paint")
        box("PaintAlt", (s * 0.565, -3.26, 1.72), (1.09, 0.04, 2.24),
            "PaintAlt", bevel_w=0.02)
        box("Trim", (s * 0.10, -3.29, 1.55), (0.05, 0.04, 0.55), "Trim")
        for hz in (0.85, 1.72, 2.55):
            box("Trim", (s * 1.08, -3.29, hz), (0.10, 0.04, 0.16), "Trim")
    # chassis, tank, exhaust stack, mudflaps
    box("Trim", (0, -0.20, 0.48), (1.55, 5.90, 0.26), "Trim")
    cyl("Chrome", (0.88, 0.25, 0.52), 0.27, 1.15, "Chrome", axis="Y",
        vertices=20)
    box("Trim", (-0.88, 0.25, 0.52), (0.45, 1.00, 0.50), "Trim", bevel_w=0.04)
    cyl("Chrome", (1.04, 0.96, 1.70), 0.055, 2.30, "Chrome", vertices=14)
    tube("Chrome", [(1.04, 0.96, 2.78), (1.04, 0.90, 2.86),
                    (1.04, 0.80, 2.89)], 0.055, "Chrome", bevel_res=2,
         res_u=4)
    for s in (-1, 1):
        box("Trim", (s * 1.00, -2.52, 0.36), (0.38, 0.04, 0.58), "Trim")
    # grille / bumpers / lights / mirrors / plates
    box("Chrome", (0, 3.25, 0.95), (1.52, 0.06, 0.56), "Chrome",
        bevel_w=0.04)
    for gz in (0.82, 0.98, 1.14):
        box("Trim", (0, 3.29, gz), (1.40, 0.02, 0.07), "Trim")
    box("Trim", (0, 3.20, 0.50), (2.10, 0.20, 0.34), "Trim", bevel_w=0.07)
    box("Trim", (0, -3.30, 0.52), (2.20, 0.12, 0.26), "Trim")
    add_lights(3.24, -3.31, 1.15, head_z=1.02, tail_z=0.88, head_w=0.40,
               head_h=0.24, tail_w=0.34, tail_h=0.22, inset=0.30)
    add_mirrors(2.58, 2.18, 1.04, scale=1.35, arm_len=0.20)
    box("Plate", (0, 3.315, 0.50), (0.46, 0.03, 0.14), "Plate", bevel_w=0.01)
    box("Plate", (0, -3.375, 0.52), (0.46, 0.03, 0.14), "Plate", bevel_w=0.01)
    # interior
    parts = [box("tmp", (0, 2.45, 1.48), (1.85, 0.40, 0.30), "Interior",
                 bevel_w=0.06)]
    for sx in (-0.50, 0.50):
        parts += seat_parts(sx, 1.82, 1.02, width=0.58, back_h=0.70)
    parts.append(torus("tmp", (-0.50, 2.34, 1.66), 0.23, 0.028, "Interior",
                       rot=(math.radians(64), 0, 0), major_seg=20,
                       minor_seg=8))
    parts.append(cyl_between("tmp", (-0.50, 2.45, 1.52), (-0.50, 2.37, 1.63),
                             0.032, "Interior"))
    join_objects(parts, "Interior")
    make_driver(-0.50, 1.82, 1.02, steer_y=2.34, steer_z=1.66, scale=1.05)
    pos = {"FL": (-0.92, 2.25), "FR": (0.92, 2.25),
           "RL": (-1.00, -1.95), "RR": (1.00, -1.95)}
    add_arches({"FL": pos["FL"], "FR": pos["FR"]}, 0.46, 1.05, tube_r=0.055)
    add_arches({"RL": pos["RL"], "RR": pos["RR"]}, 0.46, 1.15, tube_r=0.055)
    add_wheels(pos, 0.46, 0.32, style="steel")


# ------------------------------------------------------------------- props
def build_tree():
    make_materials()
    lathe("Trunk", [(0.30, 0.0), (0.24, 0.25), (0.17, 1.10), (0.13, 2.00),
                    (0.09, 2.70)], "Trunk", segments=14)
    for i, (ang, tilt) in enumerate([(0.4, 0.75), (2.5, 0.65), (4.4, 0.85)]):
        top = (math.cos(ang) * tilt, math.sin(ang) * tilt, 3.35)
        cyl_between("Trunk", (0, 0, 2.25), top, 0.065, "Trunk", vertices=10)
    canopies = [((0.0, 0.0, 3.85), 1.35, (1.0, 1.0, 0.88), "Leaf"),
                ((0.95, 0.35, 3.25), 0.92, (1.0, 0.92, 0.85), "Leaf2"),
                ((-0.90, -0.30, 3.35), 0.98, (0.95, 1.0, 0.85), "Leaf"),
                ((0.15, -0.95, 3.30), 0.85, (1.0, 0.95, 0.82), "Leaf2"),
                ((-0.25, 0.90, 3.45), 0.88, (0.95, 0.95, 0.85), "Leaf2")]
    for i, (loc, r, sc, mat) in enumerate(canopies):
        ico("Canopy", loc, r, sc, mat, subdiv=2, displace=0.16, seed=11 + i)


def build_lamp():
    """Street light, arm reaching towards +X (over the road)."""
    make_materials(paint="#3E4A52")
    lathe("LampBase", [(0.30, 0.0), (0.30, 0.10), (0.17, 0.22), (0.14, 0.55),
                       (0.11, 0.80)], "Trim", segments=16)
    cyl("LampPole", (0, 0, 3.05), 0.075, 4.60, "Trim", vertices=16)
    tube("LampArm", [(0, 0, 5.25), (0.25, 0, 5.72), (0.95, 0, 5.95),
                     (1.75, 0, 6.02), (2.25, 0, 6.00)], 0.055, "Trim",
         bevel_res=2, res_u=5)
    box("LampHead", (2.42, 0, 5.99), (0.78, 0.34, 0.13), "Trim",
        bevel_w=0.05)
    box("LampGlow", (2.42, 0, 5.915), (0.64, 0.24, 0.03), "LampGlow")


def build_bench():
    make_materials()
    for i in range(4):  # seat slats, front edge towards +Y
        box("BenchSeat", (0, -0.24 + i * 0.155, 0.46), (1.80, 0.13, 0.045),
            "Wood", bevel_w=0.015)
    for i in range(3):  # backrest slats
        box("BenchBack", (0, -0.34 - i * 0.045, 0.68 + i * 0.19),
            (1.80, 0.04, 0.14), "Wood", bevel_w=0.015,
            rot=(math.radians(-13), 0, 0))
    for s in (-1, 1):
        box("BenchLeg", (s * 0.78, 0.20, 0.22), (0.07, 0.07, 0.44),
            "MetalGreen")
        box_between("BenchLeg", (s * 0.78, -0.26, 0.04), (s * 0.78, -0.46, 1.08),
                    0.07, 0.07, "MetalGreen")
        box("BenchArm", (s * 0.78, -0.02, 0.66), (0.06, 0.62, 0.05),
            "MetalGreen", bevel_w=0.02)
        box("BenchFoot", (s * 0.78, -0.02, 0.025), (0.10, 0.72, 0.05),
            "MetalGreen")


def build_trash():
    make_materials()
    lathe("TrashBody", [(0.26, 0.0), (0.30, 0.06), (0.32, 0.45),
                        (0.33, 0.78), (0.35, 0.84)], "MetalGreen",
          segments=20)
    torus("TrashRim", (0, 0, 0.85), 0.335, 0.028, "Trim", major_seg=22,
          minor_seg=8)
    cyl("TrashOpening", (0, 0, 0.80), 0.30, 0.03, "Trim", vertices=20)
    for i in range(10):  # vertical ribs
        a = 2 * math.pi * i / 10
        box("TrashRib", (math.cos(a) * 0.328, math.sin(a) * 0.328, 0.44),
            (0.035, 0.035, 0.68), "MetalGreen", rot=(0, 0, a))
    torus("TrashBand", (0, 0, 0.18), 0.315, 0.018, "Chrome", major_seg=22,
          minor_seg=6)


def build_hydrant():
    make_materials()
    lathe("HydrantBody", [(0.24, 0.0), (0.24, 0.07), (0.16, 0.12),
                          (0.155, 0.48), (0.19, 0.54), (0.19, 0.60),
                          (0.13, 0.66)], "HydrantRed", segments=20)
    sphere("HydrantTop", (0, 0, 0.66), (0.13, 0.13, 0.11), "HydrantRed")
    cyl("HydrantNut", (0, 0, 0.78), 0.045, 0.07, "Chrome", vertices=6)
    for s in (-1, 1):  # side outlets
        cyl("HydrantCap", (s * 0.20, 0, 0.42), 0.085, 0.14, "HydrantRed",
            axis="X", vertices=16)
        cyl("HydrantCap", (s * 0.28, 0, 0.42), 0.065, 0.05, "Chrome",
            axis="X", vertices=6)
    cyl("HydrantCap", (0, 0.20, 0.42), 0.105, 0.14, "HydrantRed", axis="Y",
        vertices=16)
    cyl("HydrantCap", (0, 0.285, 0.42), 0.08, 0.05, "Chrome", axis="Y",
        vertices=6)
    for i in range(6):  # flange bolts
        a = 2 * math.pi * i / 6
        cyl("HydrantBolt", (math.cos(a) * 0.20, math.sin(a) * 0.20, 0.085),
            0.022, 0.04, "Chrome", vertices=6)


def build_busstop():
    """Shelter 3.6 m long (X), opening towards +Y."""
    make_materials(paint="#1450A0")
    for sx in (-1.65, 0.0, 1.65):
        cyl("BusStopPost", (sx, -0.55, 1.25), 0.05, 2.50, "Trim",
            vertices=14)
    for sx in (-1.65, 1.65):
        cyl("BusStopPost", (sx, 0.55, 1.25), 0.05, 2.50, "Trim",
            vertices=14)
    box("BusStopRoof", (0, 0, 2.58), (3.85, 1.55, 0.10), "Paint",
        bevel_w=0.04, rot=(math.radians(4), 0, 0))
    box("BusStopRoofTrim", (0, 0.76, 2.50), (3.85, 0.06, 0.16), "Trim")
    box("Glass", (0, -0.55, 1.28), (3.35, 0.03, 1.85), "Glass")
    box("Glass", (-1.65, 0, 1.28), (0.03, 1.10, 1.85), "Glass")
    box("Trim", (0, -0.55, 2.22), (3.40, 0.06, 0.08), "Trim")
    box("Trim", (0, -0.55, 0.34), (3.40, 0.06, 0.08), "Trim")
    # bench inside
    for i in range(3):
        box("BusStopBench", (0, -0.38 + i * 0.15, 0.52), (3.10, 0.12, 0.04),
            "Wood", bevel_w=0.012)
    for sx in (-1.35, 1.35):
        box("BusStopBenchLeg", (sx, -0.24, 0.25), (0.07, 0.45, 0.50), "Trim")
    # ad panel on the right end + route sign pole
    box("BusStopAd", (1.68, 0, 1.25), (0.08, 1.05, 1.80), "Trim",
        bevel_w=0.02)
    box("SignWhite", (1.73, 0, 1.25), (0.02, 0.90, 1.60), "SignWhite")
    cyl("BusStopSignPole", (2.15, 0.45, 1.45), 0.035, 2.90, "Trim",
        vertices=12)
    box("Sign", (2.15, 0.45, 2.72), (0.62, 0.04, 0.62), "Sign", bevel_w=0.03)
    box("SignWhite", (2.15, 0.478, 2.72), (0.44, 0.015, 0.44), "SignWhite")


def build_cone():
    make_materials()
    box("ConeBase", (0, 0, 0.025), (0.42, 0.42, 0.05), "ConeOrange",
        bevel_w=0.02)
    lathe("ConeBody", [(0.175, 0.04), (0.165, 0.10), (0.115, 0.38),
                       (0.070, 0.66), (0.045, 0.75)], "ConeOrange",
          segments=20)
    lathe("ConeStripe", [(0.128, 0.34), (0.112, 0.44), (0.097, 0.54)],
          "SignWhite", segments=20)


def build_gaspump():
    """Fuel pump, screen facing +Y."""
    make_materials(paint="#C1272D", paint_alt="#F2F2F0")
    box("PumpBase", (0, 0, 0.06), (0.72, 0.58, 0.12), "Trim", bevel_w=0.02)
    box("PumpBody", (0, 0, 0.82), (0.58, 0.44, 1.42), "PaintAlt",
        bevel_w=0.05)
    box("PumpStripe", (0, 0.225, 0.42), (0.58, 0.02, 0.30), "Paint")
    box("PumpTop", (0, 0, 1.62), (0.66, 0.50, 0.20), "Paint", bevel_w=0.04)
    box("SignWhite", (0, 0.255, 1.62), (0.50, 0.015, 0.13), "SignWhite")
    box("Trim", (0, 0.225, 1.22), (0.44, 0.03, 0.42), "Trim", bevel_w=0.02)
    box("PumpScreen", (0, 0.245, 1.28), (0.36, 0.015, 0.26), "PumpScreen")
    for i in range(3):
        box("Trim", (-0.13 + i * 0.13, 0.245, 1.06), (0.09, 0.02, 0.07),
            "Trim", bevel_w=0.01)
    box("Trim", (0, 0.23, 0.82), (0.30, 0.025, 0.16), "Trim")  # card slot
    # hose loop on the right side + nozzle in its holster
    tube("PumpHose", [(0.30, 0.05, 1.42), (0.52, 0.10, 1.15),
                      (0.55, 0.08, 0.62), (0.44, 0.05, 0.30),
                      (0.31, 0.02, 0.55)], 0.032, "Tire", bevel_res=2,
         res_u=6)
    box("Trim", (0.32, 0.10, 1.02), (0.10, 0.16, 0.42), "Trim", bevel_w=0.02)
    box_between("PumpNozzle", (0.34, 0.12, 1.28), (0.38, 0.16, 0.98),
                0.07, 0.09, "Trim", bevel_w=0.02)
    cyl_between("PumpNozzle", (0.38, 0.16, 1.24), (0.30, 0.10, 1.38),
                0.022, "Chrome", vertices=10)


def build_checkpoint():
    """Finish arch: 11 m clear span, 6 m clear height, passage along Y."""
    make_materials(paint="#E85D04", paint_alt="#F5F5F5")
    for s, side in ((-1, "L"), (1, "R")):
        box("ArchBase_" + side, (s * 5.85, 0, 0.25), (1.15, 1.15, 0.50),
            "Trim", bevel_w=0.04)
        box("ArchPillar_" + side, (s * 5.85, 0, 3.45), (0.70, 0.70, 6.90),
            "Trim", bevel_w=0.05)
        box("ArchStripe_" + side, (s * 5.85, 0.36, 3.45), (0.72, 0.03, 5.60),
            "Paint")
        box("ArchStripe_" + side, (s * 5.85, -0.36, 3.45),
            (0.72, 0.03, 5.60), "Paint")
        cyl_between("ArchBrace_" + side, (s * 5.85, 0, 5.15),
                    (s * 4.55, 0, 6.25), 0.055, "Trim", vertices=10)
    box("ArchBeam", (0, 0, 6.45), (12.40, 0.75, 0.90), "PaintAlt", bevel_w=0.05)
    box("ArchSign", (0, 0.40, 6.45), (4.80, 0.06, 0.98), "SignWhite",
        bevel_w=0.03)
    box("ArchSign", (0, -0.40, 6.45), (4.80, 0.06, 0.98), "SignWhite",
        bevel_w=0.03)
    for fy in (0.44, -0.44):  # chequered rows on both faces of the beam
        for row, rz in enumerate((6.72, 6.45, 6.18)):
            for i in range(24):
                if (i + row) % 2 == 0:
                    box("ArchChecker", (-5.75 + i * 0.50, fy, rz),
                        (0.48, 0.03, 0.26), "Trim")
    for i in range(5):  # start lights under the beam
        sphere("ArchLight", (-1.60 + i * 0.80, 0, 5.94), (0.11, 0.11, 0.11),
               "LampGlow", seg=12, rings=8)
        cyl("ArchLightStem", (-1.60 + i * 0.80, 0, 6.02), 0.025, 0.10,
            "Trim", vertices=8)


def build_building():
    """Modular residential block: 20 x 20 m footprint, 30 m tall, entrance
    and marquise facing +Y. Windows/balconies joined into a few objects."""
    make_materials()
    box("Building", (0, 0, 15.0), (20.0, 20.0, 30.0), "Wall", bevel_w=0.06)
    box("BuildingPodium", (0, 0, 1.80), (20.6, 20.6, 3.60), "WallAlt",
        bevel_w=0.05)
    trim_parts, glass_parts, lit_parts, balcony_parts = [], [], [], []
    rng = random.Random(42)
    floors = [5.55 + i * 3.0 for i in range(8)]  # window centres, 8 floors
    for fz in floors:
        trim_parts.append(box("tmp", (0, 0, fz - 1.42), (20.28, 20.28, 0.20),
                              "WallAlt"))
        # front (+Y): balcony doors at -6.4/0/6.4, windows between
        for bx in (-6.4, 0.0, 6.4):
            lit = rng.random() < 0.18
            (lit_parts if lit else glass_parts).append(
                box("tmp", (bx, 10.03, fz - 0.10), (2.10, 0.08, 2.15),
                    "WindowLit" if lit else "GlassBuilding"))
            balcony_parts.append(box("tmp", (bx, 10.62, fz - 1.28),
                                     (3.30, 1.25, 0.16), "WallAlt"))
            glass_parts.append(box("tmp", (bx, 11.22, fz - 0.72),
                                   (3.30, 0.05, 0.80), "GlassBuilding"))
        for wx in (-3.2, 3.2):
            lit = rng.random() < 0.18
            (lit_parts if lit else glass_parts).append(
                box("tmp", (wx, 10.03, fz), (1.55, 0.08, 1.65),
                    "WindowLit" if lit else "GlassBuilding"))
        # back (-Y): six windows
        for wx in (-7.2, -3.6, 0.0, 3.6, 7.2):
            lit = rng.random() < 0.18
            (lit_parts if lit else glass_parts).append(
                box("tmp", (wx, -10.03, fz), (1.70, 0.08, 1.65),
                    "WindowLit" if lit else "GlassBuilding"))
        # sides: five windows each
        for s in (-1, 1):
            for wy in (-6.8, -2.3, 2.3, 6.8):
                lit = rng.random() < 0.18
                (lit_parts if lit else glass_parts).append(
                    box("tmp", (s * 10.03, wy, fz), (0.08, 1.70, 1.65),
                        "WindowLit" if lit else "GlassBuilding"))
            # A/C units under some side windows
            if rng.random() < 0.8:
                trim_parts.append(box(
                    "tmp", (s * 10.28, rng.choice([-5.6, 1.9, 5.6]),
                            fz - 1.15), (0.55, 0.85, 0.62), "Chrome"))
    join_objects(glass_parts, "BuildingGlass")
    if lit_parts:
        join_objects(lit_parts, "BuildingGlassLit")
    join_objects(balcony_parts, "BuildingBalcony")
    # entrance, marquise, sign band, storefronts (front, +Y)
    box("BuildingEntrance", (0, 10.32, 1.65), (4.60, 0.10, 3.30),
        "GlassBuilding")
    for s in (-1, 1):
        box("BuildingEntrance", (s * 6.80, 10.32, 1.65), (5.60, 0.10, 3.30),
            "GlassBuilding")
        cyl("BuildingColumn", (s * 4.20, 12.30, 1.95), 0.17, 3.90, "Chrome",
            vertices=16)
    trim_parts.append(box("tmp", (0, 11.35, 4.02), (9.60, 2.70, 0.24),
                          "WallAlt"))
    box("BuildingSign", (0, 10.38, 3.38), (9.60, 0.14, 0.72), "Sign")
    # parapet (platibanda) + roof furniture
    for s in (-1, 1):
        trim_parts.append(box("tmp", (0, s * 9.85, 30.35), (20.30, 0.35, 0.70),
                              "WallAlt"))
        trim_parts.append(box("tmp", (s * 9.85, 0, 30.35), (0.35, 20.30, 0.70),
                              "WallAlt"))
    join_objects(trim_parts, "BuildingTrim")
    roof_parts = [box("tmp", (0, 0, 30.06), (19.50, 19.50, 0.14), "Roof"),
                  box("tmp", (-5.0, -4.0, 31.08), (4.20, 3.60, 2.16), "Wall"),
                  box("tmp", (-5.0, -4.0, 32.24), (4.50, 3.90, 0.18),
                      "Roof"),
                  cyl("tmp", (5.6, -5.0, 30.98), 1.65, 1.96, "Sign",
                      vertices=18),
                  cone_trunc("tmp", (5.6, -5.0, 32.18), 1.80, 0.25, 0.44,
                             "Roof", vertices=18)]
    for i, (ax, ay) in enumerate([(4.5, 4.0), (7.0, 1.5), (-7.5, 5.0),
                                  (0.5, 7.5)]):
        roof_parts.append(box("tmp", (ax, ay, 30.55), (1.25, 0.95, 0.85),
                              "Chrome"))
        roof_parts.append(cyl("tmp", (ax, ay, 30.99), 0.34, 0.05, "Trim",
                              vertices=12))
    join_objects(roof_parts, "BuildingRoof")


# ------------------------------------------------------------- registry
ASSETS = {
    "car_hatch": lambda: build_small_car("car_hatch"),
    "car_sedan": lambda: build_small_car("car_sedan"),
    "car_taxi": lambda: build_small_car("car_taxi"),
    "car_van": build_van,
    "car_bus": build_bus,
    "car_truck": build_truck,
    "prop_tree": build_tree,
    "prop_lamp": build_lamp,
    "prop_bench": build_bench,
    "prop_trash": build_trash,
    "prop_hydrant": build_hydrant,
    "prop_busstop": build_busstop,
    "prop_cone": build_cone,
    "prop_gaspump": build_gaspump,
    "prop_checkpoint": build_checkpoint,
    "prop_building": build_building,
}
VEHICLES = ["car_hatch", "car_sedan", "car_taxi", "car_van", "car_bus",
            "car_truck"]


# ------------------------------------------------------------- validation
def validate(fbxdir, manifest_path=None):
    """Re-import every FBX fresh and report objects/tris/bounds/orientation.
    Round-trip check: headlights must sit at +Y, taillights at -Y, wheels
    keep their names/pivots, ground contact at z~=0, UVs everywhere."""
    results = {}
    for fname in sorted(os.listdir(fbxdir)):
        if not fname.lower().endswith(".fbx"):
            continue
        name = fname[:-4]
        clear_scene()
        make_materials()
        bpy.ops.import_scene.fbx(filepath=os.path.join(fbxdir, fname))
        objs = mesh_objects()
        mn, mx, dims = bounds(objs)
        entry = {
            "tris": count_tris(objs),
            "objects": sorted(o.name for o in objs),
            "min": [round(v, 3) for v in mn],
            "max": [round(v, 3) for v in mx],
            "dims_m": [round(v, 3) for v in dims],
            "uv_missing": [o.name for o in objs if not o.data.uv_layers],
            "roots": sorted(o.name for o in bpy.context.scene.objects
                            if o.parent is None),
            "min_z_object": min(objs, key=lambda o: bounds([o])[0][2]).name,
            "max_z_object": max(objs, key=lambda o: bounds([o])[1][2]).name,
        }
        if name in VEHICLES:
            wheels = {}
            for o in objs:
                if o.name.startswith("Wheel_"):
                    w = o.matrix_world.translation
                    wheels[o.name] = [round(v, 3) for v in w]
            entry["wheels"] = wheels
            for probe in ("Headlight_L", "Taillight_L", "Body", "Glass",
                          "Driver", "Interior"):
                hit = [o for o in objs if o.name == probe]
                if hit:
                    pmn, pmx, _ = bounds(hit)
                    entry[probe + "_centre"] = [
                        round((pmn[i] + pmx[i]) / 2, 3) for i in range(3)]
                else:
                    entry[probe + "_centre"] = None
        results[name] = entry
        print("VALIDATE " + name + " " + json.dumps(entry))
    if manifest_path:
        with open(manifest_path, "w", encoding="utf-8") as fh:
            json.dump(results, fh, indent=2)
    return results


# ---------------------------------------------------------------- previews
def setup_render():
    clear_scene()
    make_materials()
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.eevee.taa_render_samples = 64
    scene.render.resolution_x = 1400
    scene.render.resolution_y = 900
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    world = bpy.data.worlds.new("World")
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs[0].default_value = (0.42, 0.58, 0.80, 1.0)
    bg.inputs[1].default_value = 0.85
    scene.world = world
    sun_data = bpy.data.lights.new("Sun", "SUN")
    sun_data.energy = 3.6
    sun_data.angle = 0.6
    sun = bpy.data.objects.new("Sun", sun_data)
    scene.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(52), 0, math.radians(38))
    bpy.ops.mesh.primitive_plane_add(size=400, location=(0, 0, -0.02))
    ground = bpy.context.active_object
    ground.name = "PreviewGround"
    assign(ground, "Ground")
    return scene


def import_asset(fbxdir, name, loc, rot_z=0.0):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(fbxdir, name + ".fbx"))
    roots = [o for o in bpy.data.objects
             if o not in before and o.parent is None]
    for r in roots:
        r.location = loc
        r.rotation_euler = (0, 0, rot_z)
    bpy.context.view_layer.update()
    return roots


def asphalt_pad(w, d, loc=(0, 0)):
    box("PreviewAsphalt", (loc[0], loc[1], -0.005), (w, d, 0.03), "Asphalt")
    for i in range(int(w // 3)):
        x = loc[0] - w / 2 + 1.5 + i * 3
        box("PreviewLine", (x, loc[1], 0.012), (0.14, d - 1.0, 0.012),
            "RoadPaint")


def camera_at(scene, loc, target, lens=38):
    cam_data = bpy.data.cameras.new("Cam")
    cam_data.lens = lens
    cam = bpy.data.objects.new("Cam", cam_data)
    scene.collection.objects.link(cam)
    cam.location = loc
    direction = Vector(target) - Vector(loc)
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam


def render_to(scene, path):
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("PREVIEW " + path)


def previews(fbxdir, outdir):
    os.makedirs(outdir, exist_ok=True)
    # 1. all six vehicles (small row in front, bus + truck behind)
    scene = setup_render()
    asphalt_pad(24, 17, (0, -0.5))
    for i, name in enumerate(["car_hatch", "car_sedan", "car_taxi",
                              "car_van"]):
        import_asset(fbxdir, name, (-7.6 + i * 5.05, 3.6, 0))
    import_asset(fbxdir, "car_bus", (-5.4, -3.6, 0))
    import_asset(fbxdir, "car_truck", (3.6, -3.2, 0))
    camera_at(scene, (13.5, 17.5, 10.5), (0, -0.4, 0.7), lens=36)
    render_to(scene, os.path.join(outdir, "corrida-v6-preview-cars.png"))
    # 2. sedan close-up, front three-quarter (silhouette / wheels / glass)
    scene = setup_render()
    asphalt_pad(10, 8, (0, 0))
    import_asset(fbxdir, "car_sedan", (0, 0, 0))
    camera_at(scene, (4.6, 5.6, 2.4), (0, 0, 0.65), lens=42)
    render_to(scene, os.path.join(outdir, "corrida-v6-preview-sedan.png"))
    # 3. street props grid
    scene = setup_render()
    asphalt_pad(17, 11, (0, 0))
    grid = [("prop_tree", (-6.8, -2.8)), ("prop_lamp", (-3.6, -2.4)),
            ("prop_busstop", (0.8, -2.8)),
            ("prop_bench", (-6.2, 2.4)), ("prop_trash", (-3.6, 2.4)),
            ("prop_hydrant", (-1.6, 2.4)), ("prop_cone", (0.2, 2.4)),
            ("prop_cone", (1.2, 1.7)), ("prop_gaspump", (3.8, 2.2))]
    for name, (x, y) in grid:
        import_asset(fbxdir, name, (x, y, 0))
    camera_at(scene, (1.5, 17.5, 8.0), (-0.8, 0.2, 1.0), lens=36)
    render_to(scene, os.path.join(outdir, "corrida-v6-preview-props.png"))
    # 4. building with a sedan at the kerb for scale
    scene = setup_render()
    asphalt_pad(34, 16, (0, 16))
    import_asset(fbxdir, "prop_building", (0, 0, 0))
    import_asset(fbxdir, "car_sedan", (6.0, 15.5, 0), rot_z=-math.pi / 2)
    import_asset(fbxdir, "prop_tree", (-9.0, 13.5, 0))
    import_asset(fbxdir, "prop_lamp", (13.5, 16.5, 0), rot_z=math.pi)
    camera_at(scene, (41, 55, 29), (0, 1.0, 12.0), lens=34)
    render_to(scene, os.path.join(outdir, "corrida-v6-preview-building.png"))
    # 5. checkpoint arch + fuel pump + sedan driving through
    scene = setup_render()
    asphalt_pad(18, 16, (0, 0))
    import_asset(fbxdir, "prop_checkpoint", (0, 0, 0))
    import_asset(fbxdir, "car_sedan", (-1.8, 0.4, 0))
    import_asset(fbxdir, "prop_gaspump", (4.4, 3.4, 0))
    import_asset(fbxdir, "prop_cone", (2.6, -2.6, 0))
    import_asset(fbxdir, "prop_cone", (-4.2, 2.8, 0))
    camera_at(scene, (10.5, 14.5, 6.0), (0, 0, 2.3), lens=38)
    render_to(scene, os.path.join(outdir,
                                  "corrida-v6-preview-checkpoint.png"))


# -------------------------------------------------------------------- main
def main():
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    if "--validate" in ARGS:
        validate(arg_val("--validate"), arg_val("--manifest"))
        return
    if "--preview" in ARGS:
        previews(arg_val("--fbxdir"), arg_val("--preview"))
        return
    here = os.path.dirname(os.path.abspath(__file__))
    default_out = os.path.normpath(os.path.join(
        here, "..", "..", "Assets", "Resources", "Models"))
    outdir = arg_val("--out", default_out)
    only = arg_val("--only")
    infos = []
    for name, builder in ASSETS.items():
        if only and name not in only.split(","):
            continue
        clear_scene()
        builder()
        infos.append(export_asset(name, outdir))
    manifest = arg_val("--manifest")
    if manifest:
        with open(manifest, "w", encoding="utf-8") as fh:
            json.dump(infos, fh, indent=2)
    print("DONE built %d assets -> %s" % (len(infos), outdir))


main()
