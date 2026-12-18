import bpy, sys, math
from mathutils import Quaternion, Vector

args = sys.argv[sys.argv.index('--') + 1:]
SRC, OUT = args[0], args[1]
RENDER_DIR = args[2] if len(args) > 2 else None

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
for a in list(bpy.data.actions):
    bpy.data.actions.remove(a)

B = arm.data.bones
P = arm.pose.bones
for pb in P:
    pb.rotation_mode = 'QUATERNION'

def H(n):
    return B[n].head_local.copy()

REST = {b.name: b.matrix_local.to_quaternion() for b in B}
FWD = Vector((0, -1, 0))

def Q(axis, deg):
    return Quaternion(Vector(axis).normalized(), math.radians(deg))
def X(d): return Q((1, 0, 0), d)
def Y(d): return Q((0, 1, 0), d)
def Z(d): return Q((0, 0, 1), d)
I = Quaternion()

def toward(d, target):
    """axis so that a positive rotation moves direction d toward target"""
    return d.normalized().cross(target).normalized()

# ---------- per-side rig data ----------
SIDE = {}
for s, sgn in (('l', 1), ('r', -1)):
    d_up = H('lowerarm_' + s) - H('upperarm_' + s)
    d_lo = H('hand_' + s) - H('lowerarm_' + s)
    d_hand = H('middle_01_' + s) - H('hand_' + s)
    across = H('pinky_01_' + s) - H('index_01_' + s)
    n = d_hand.cross(across).normalized()
    if n.x * sgn > 0:
        n = -n                      # palm normal points toward the body
    fingers = {}
    for f in ('index', 'middle', 'ring', 'pinky', 'thumb'):
        a, b = (f + '_01_' + s, f + '_02_' + s)
        fd = H(b) - H(a)
        fingers[f] = toward(fd, n)
    SIDE[s] = dict(sgn=sgn, d_up=d_up.normalized(), d_lo=d_lo.normalized(),
                   elbow=toward(d_lo, FWD), palm=n,
                   wrist_ext=toward(d_hand, -n), fingers=fingers)

def arm_pose(s, down=35, fwd=0, out=0, elbow=15, twist_up=0, twist_lo=0, wrist=0):
    """down: lower arm from A-pose; fwd: swing forward (+) ; out: abduct outward"""
    S = SIDE[s]
    sg = S['sgn']
    up = X(-fwd) @ Y(sg * (down - out)) @ Q(S['d_up'], twist_up)
    return {
        'upperarm_' + s: up,
        'lowerarm_' + s: Q(S['elbow'], elbow) @ Q(S['d_lo'], twist_lo),
        'hand_' + s: Q(S['wrist_ext'], wrist),
    }

def hand_pose(s, curl=(15, 15, 15, 15), thumb=10):
    """curl per finger: index, middle, ring, pinky (degrees per phalanx)"""
    S = SIDE[s]
    out = {}
    for f, c in zip(('index', 'middle', 'ring', 'pinky'), curl):
        ax = S['fingers'][f]
        out[f + '_01_' + s] = Q(ax, c * 0.8)
        out[f + '_02_' + s] = Q(ax, c * 1.0)
        out[f + '_03_' + s] = Q(ax, c * 0.7)
    ax = S['fingers']['thumb']
    out['thumb_02_' + s] = Q(ax, thumb)
    out['thumb_03_' + s] = Q(ax, thumb)
    return out

def leg_pose(s, thigh=0, knee=0, foot=None, spread=0):
    """thigh: + forward ; knee: + flex ; foot keeps sole flat by default"""
    sg = 1 if s == 'l' else -1
    if foot is None:
        foot = 0
    return {
        'thigh_' + s: X(-thigh) @ Y(-sg * spread),
        'calf_' + s: X(knee),
        'foot_' + s: X(thigh - knee + foot),
    }

def merge(*ds):
    o = {}
    for d in ds:
        o.update(d)
    return o

ANIMATED = set()

def apply(pose):
    """pose: dict bone -> armature-space rest-frame quaternion, plus '_pelvis_loc' Vector"""
    for pb in P:
        pb.rotation_quaternion = I
        pb.location = (0, 0, 0)
    for n, q in pose.items():
        if n == '_pelvis_loc':
            m = REST['pelvis'].inverted()
            P['pelvis'].location = m @ q
            continue
        M = REST[n]
        P[n].rotation_quaternion = M.inverted() @ q @ M

def lerp_pose(a, b, t):
    o = {}
    for k in set(a) | set(b):
        if k == '_pelvis_loc':
            va = a.get(k, Vector()); vb = b.get(k, Vector())
            o[k] = va.lerp(vb, t)
        else:
            qa = a.get(k, I); qb = b.get(k, I)
            o[k] = qa.slerp(qb, t)
    return o

def smooth(t):
    return t * t * (3 - 2 * t)

def keyed(keys):
    """keys: list of (frame, pose, ease) -> function frame->pose"""
    def f(fr):
        for (f0, p0, _), (f1, p1, e) in zip(keys, keys[1:]):
            if f0 <= fr <= f1:
                t = (fr - f0) / (f1 - f0)
                return lerp_pose(p0, p1, smooth(t) if e else t)
        return keys[-1][1]
    return f

def bake(name, fn, frames):
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    arm.animation_data_create()
    arm.animation_data.action = act
    bones = set()
    for fr in range(frames[0], frames[1] + 1):
        pose = fn(fr)
        bones |= {k for k in pose if k != '_pelvis_loc'}
    bones.add('pelvis')
    for fr in range(frames[0], frames[1] + 1):
        apply(fn(fr))
        for n in bones:
            P[n].keyframe_insert('rotation_quaternion', frame=fr, group=n)
        P['pelvis'].keyframe_insert('location', frame=fr, group='pelvis')
    act.frame_range = frames
    act.use_frame_range = True
    return act

# =================== base idle stance ===================
def idle_base(breath=0.0, sway=0.0):
    return merge(
        {'_pelvis_loc': Vector((0, 0, -0.02 - 0.004 * breath)),
         'pelvis': Z(2 * sway),
         'spine_01': X(2),
         'spine_03': X(1.5 * breath),
         'spine_05': X(-1.5 * breath) @ Z(-2 * sway),
         'neck_01': X(-2),
         'head': X(-1 + 1.0 * breath) @ Z(3 * sway)},
        arm_pose('l', down=36 + 2 * breath, fwd=8, elbow=22 + 3 * breath, wrist=-5),
        arm_pose('r', down=36 + 2 * breath, fwd=8, elbow=22 + 3 * breath, wrist=-5),
        hand_pose('l', curl=(14, 20, 24, 28), thumb=8),
        hand_pose('r', curl=(14, 20, 24, 28), thumb=8),
        leg_pose('l', thigh=4, knee=8, spread=3),
        leg_pose('r', thigh=4, knee=8, spread=3),
    )

IDLE0 = idle_base()

# ------------------------- IDLE (60 f loop) -------------------------
def idle_fn(fr):
    p = 2 * math.pi * fr / 60.0
    return idle_base(breath=math.sin(p), sway=math.sin(p + 0.7) * 0.6)

# ------------------------- RUN (20 f loop) --------------------------
def run_fn(fr):
    p = 2 * math.pi * fr / 20.0
    pose = {}
    for s, ph in (('l', 0.0), ('r', math.pi)):
        q = p + ph
        thigh = 38 * math.sin(q) + 8
        knee = 18 + 82 * (0.5 + 0.5 * math.cos(q)) ** 1.6
        foot = -12 * math.sin(q)
        pose.update(leg_pose(s, thigh=thigh, knee=knee, foot=foot))
        # opposite arm swing
        swing = -38 * math.sin(q)
        pose.update(arm_pose(s, down=40, fwd=swing + 10, out=4, elbow=85 + 10 * math.sin(q), wrist=-5))
        pose.update(hand_pose(s, curl=(45, 55, 60, 65), thumb=25))
    pose.update({
        '_pelvis_loc': Vector((0, 0, -0.06 + 0.035 * abs(math.sin(p)))),
        'pelvis': Z(9 * math.sin(p)) @ X(4),
        'spine_01': X(10),
        'spine_03': X(4) @ Z(-8 * math.sin(p)),
        'spine_05': Z(-6 * math.sin(p)),
        'neck_01': X(-8),
        'head': X(-6) @ Z(4 * math.sin(p)),
    })
    return pose

# ---------------------- THROW WEB (36 f) ----------------------------
WEB_HAND = hand_pose('r', curl=(-5, 95, 95, -8), thumb=-10)

TW_ANTIC = merge(IDLE0, {
    '_pelvis_loc': Vector((0, 0, -0.05)),
    'pelvis': Z(-10),
    'spine_01': X(4),
    'spine_03': Z(-14) @ X(4),
    'spine_05': Z(-8),
    'head': Z(12),
    'neck_01': X(-4),
}, arm_pose('r', down=30, fwd=-25, out=10, elbow=110, wrist=20),
   arm_pose('l', down=30, fwd=25, out=0, elbow=70),
   hand_pose('r', curl=(60, 70, 75, 80), thumb=30),
   leg_pose('l', thigh=10, knee=18, spread=6), leg_pose('r', thigh=-4, knee=14, spread=6))

TW_SHOOT = merge(IDLE0, {
    '_pelvis_loc': Vector((0, -0.04, -0.04)),
    'pelvis': Z(14),
    'spine_01': X(6),
    'spine_03': Z(16) @ X(2),
    'spine_05': Z(10),
    'neck_01': X(-6),
    'head': Z(-16) @ X(-6),
}, arm_pose('r', down=38, fwd=105, out=0, elbow=4, twist_up=-45, twist_lo=-45, wrist=65),
   arm_pose('l', down=32, fwd=-20, out=6, elbow=60),
   WEB_HAND,
   leg_pose('l', thigh=14, knee=20, spread=6), leg_pose('r', thigh=-8, knee=12, spread=6))

TW_HOLD = merge(TW_SHOOT, {'spine_03': Z(14) @ X(2), '_pelvis_loc': Vector((0, -0.03, -0.035))},
                arm_pose('r', down=38, fwd=100, out=0, elbow=8, twist_up=-45, twist_lo=-45, wrist=60))

throw_fn = keyed([
    (0, IDLE0, True),
    (8, TW_ANTIC, True),
    (12, TW_SHOOT, False),
    (22, TW_HOLD, True),
    (36, IDLE0, True),
])

# ------------------------- JUMP (44 f) ------------------------------
J_CROUCH = merge(IDLE0, {
    '_pelvis_loc': Vector((0, 0.05, -0.22)),
    'pelvis': X(8),
    'spine_01': X(18), 'spine_03': X(10), 'neck_01': X(-14), 'head': X(-12),
}, arm_pose('l', down=40, fwd=-40, elbow=35), arm_pose('r', down=40, fwd=-40, elbow=35),
   leg_pose('l', thigh=50, knee=95, spread=6), leg_pose('r', thigh=50, knee=95, spread=6))

J_PUSH = merge(IDLE0, {
    '_pelvis_loc': Vector((0, 0, 0.04)),
    'pelvis': X(-2),
    'spine_01': X(-4), 'spine_03': X(-4), 'neck_01': X(-2), 'head': X(-6),
}, arm_pose('l', down=10, fwd=150, out=10, elbow=15), arm_pose('r', down=10, fwd=150, out=10, elbow=15),
   hand_pose('l', curl=(5, 5, 5, 5), thumb=0), hand_pose('r', curl=(5, 5, 5, 5), thumb=0),
   leg_pose('l', thigh=-6, knee=2, foot=-35), leg_pose('r', thigh=-6, knee=2, foot=-35))

J_AIR = merge(IDLE0, {
    '_pelvis_loc': Vector((0, 0, 0.0)),
    'pelvis': X(6),
    'spine_01': X(12), 'spine_03': X(6), 'neck_01': X(-10), 'head': X(-8),
}, arm_pose('l', down=-10, fwd=60, out=30, elbow=50), arm_pose('r', down=-10, fwd=60, out=30, elbow=50),
   hand_pose('l', curl=(30, 35, 40, 45), thumb=15), hand_pose('r', curl=(30, 35, 40, 45), thumb=15),
   leg_pose('l', thigh=75, knee=115, foot=-10, spread=10), leg_pose('r', thigh=55, knee=120, foot=-15, spread=10))

J_FALL = merge(J_AIR, arm_pose('l', down=0, fwd=40, out=40, elbow=30), arm_pose('r', down=0, fwd=40, out=40, elbow=30),
               leg_pose('l', thigh=30, knee=45, foot=-15, spread=8), leg_pose('r', thigh=22, knee=40, foot=-15, spread=8))

J_LAND = merge(J_CROUCH, {'_pelvis_loc': Vector((0, 0.04, -0.26))},
               arm_pose('l', down=20, fwd=35, out=20, elbow=45), arm_pose('r', down=20, fwd=35, out=20, elbow=45))

jump_fn = keyed([
    (0, IDLE0, True),
    (8, J_CROUCH, True),
    (12, J_PUSH, False),
    (18, J_AIR, True),
    (28, J_FALL, True),
    (32, J_LAND, False),
    (44, IDLE0, True),
])

ACTS = [
    ('Idle', idle_fn, (0, 60)),
    ('Run', run_fn, (0, 20)),
    ('ThrowWeb', throw_fn, (0, 36)),
    ('Jump', jump_fn, (0, 44)),
]
made = [bake(n, f, r) for n, f, r in ACTS]

scene = bpy.context.scene
scene.render.fps = 30

# ---------------- optional preview renders ----------------
if RENDER_DIR:
    import os
    os.makedirs(RENDER_DIR, exist_ok=True)
    cam_d = bpy.data.cameras.new('cam'); cam_d.type = 'ORTHO'; cam_d.ortho_scale = 2.4
    camh = bpy.data.cameras.new('camh'); camh.type = 'ORTHO'; camh.ortho_scale = 0.8
    for tag, loc, rot, cd in (('front', (1.6, -3.2, 1.0), (90, 0, 27), cam_d), ('side', (-4.0, 0.0, 1.0), (90, 0, -90), cam_d),
                              ('hand', (-0.3, -3.0, 1.35), (90, 0, 0), camh), ('handside', (-3.0, -0.55, 1.35), (90, 0, -90), camh)):
        cam = bpy.data.objects.new('cam_' + tag, cd)
        scene.collection.objects.link(cam)
        cam.location = loc
        cam.rotation_euler = [math.radians(v) for v in rot]
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.render.resolution_x = 320; scene.render.resolution_y = 420
    picks = {'Idle': [], 'Run': [], 'ThrowWeb': [8, 14, 20], 'Jump': []}
    for act in made:
        arm.animation_data.action = act
        for fr in picks[act.name]:
            scene.frame_set(fr)
            for tag in (('front', 'side', 'hand', 'handside') if act.name == 'ThrowWeb' else ('front', 'side')):
                scene.camera = bpy.data.objects['cam_' + tag]
                scene.render.filepath = os.path.join(RENDER_DIR, f'{act.name}_{fr:02d}_{tag}.png')
                bpy.ops.render.render(write_still=True)
    for o in [o for o in bpy.data.objects if o.type == 'CAMERA']:
        bpy.data.objects.remove(o)

# ------------------------------ export ------------------------------
arm.animation_data.action = None
for pb in P:
    pb.rotation_quaternion = I; pb.location = (0, 0, 0)
scene.frame_start, scene.frame_end = 0, 60
bpy.ops.export_scene.fbx(
    filepath=OUT, use_selection=False, object_types={'ARMATURE', 'MESH'},
    add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=True,
    bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True,
    bake_anim_simplify_factor=0.0, apply_unit_scale=True, use_armature_deform_only=False,
    path_mode='AUTO')
print('EXPORTED', OUT, [a.name for a in made])
