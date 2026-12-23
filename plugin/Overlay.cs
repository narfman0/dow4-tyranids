using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Assets.Code.Gameplay.Vehicles;
using Code.Gameplay.Weapons;
using UnityEngine;

namespace DoW4Tyranids
{
    internal enum Anim { Idle, Move, Melee, Fire, Die }

    /// <summary>A Tyranid model drawn over one donor puppet (the donor keeps running the game, hidden).</summary>
    internal sealed class Instance
    {
        public VehicleVisualPuppet Puppet;
        public IntPtr Ptr;
        public ModelSpec Spec;
        public TyrModel M;
        public IntPtr RootPtr;
        public Transform Root;
        public GameObject Holder;
        public Transform[] Joints;
        public SkinnedMeshRenderer Smr;
        public IntPtr SmrPtr;
        public readonly List<Renderer> Hidden = new List<Renderer>();
        public float NextScan;
        public Anim State = (Anim)(-1);
        public Clip Clip;
        public float T;
        public float BlendT = 1f;
        public float[] From, Pose;
        public bool[] ScaleSet;
        public float LastShot = -99f;
        public int Seed;
        public bool Shown = true;
        public string Id;
        public int Slot;
        public int Logged;
    }

    internal static class Overlay
    {
        const float Blend = 0.2f;
        static readonly Dictionary<IntPtr, Instance> Instances = new Dictionary<IntPtr, Instance>();
        static readonly HashSet<IntPtr> Seen = new HashSet<IntPtr>();
        static readonly HashSet<string> Censused = new HashSet<string>();
        static readonly List<IntPtr> Drop = new List<IntPtr>();
        static float _now;
        static int _seed = 12345;
        static float _nextPhoto = -1f;
        static int _photoN;

        public static int Count => Instances.Count;

        public static void Tick(VehicleSystem vs, float dt)
        {
            if (vs == null) return;
            _now += dt;
            Seen.Clear();
            // VehicleSystem.Interpolate walks _puppets (a TypedList, i.e. a List with null holes); _puppetsByEntityId stays empty
            Il2CppSystem.Collections.Generic.List<VehicleVisualPuppet> list = vs._puppets;
            if (list == null) return;
            int count = list.Count;
            for (int pi = 0; pi < count; pi++)
            {
                var p = list[pi];
                if (p == null) continue;
                int slot;
                string id;
                try
                {
                    slot = (int)p._visualBattleSlot;
                    id = p.Identifier;
                }
                catch
                {
                    continue;
                }

                Census(p, id, slot);
                var ptr = p.Pointer;
                if (!Plugin.IsTyranidSlot(slot))
                {
                    continue;
                }

                var spec = Mapping.For(id);
                if (spec == null) continue;
                Seen.Add(ptr);
                try
                {
                    Instances.TryGetValue(ptr, out var inst);
                    var model = p.Model;
                    if (model == null)
                    {
                        if (inst != null) Release(ptr);
                        continue;
                    }

                    var root = model.transform;
                    if (inst != null && (inst.RootPtr != root.Pointer || inst.Holder == null || inst.Spec != spec))
                    {
                        Release(ptr);
                        inst = null;
                    }

                    if (inst == null)
                    {
                        inst = Create(p, spec, root, id, slot);
                        if (inst == null) continue;
                        Instances[ptr] = inst;
                    }

                    Update(inst, dt);
                }
                catch (Exception e)
                {
                    Plugin.Note("overlay error on " + id + ": " + e);
                    Release(ptr);
                }
            }

            Drop.Clear();
            foreach (var k in Instances.Keys)
            {
                if (!Seen.Contains(k)) Drop.Add(k);
            }

            foreach (var k in Drop) Release(k);
            Photo();
        }

        static Instance Create(VehicleVisualPuppet p, ModelSpec spec, Transform root, string id, int slot)
        {
            var m = spec.Model;
            var inst = new Instance
            {
                Puppet = p, Ptr = p.Pointer, Spec = spec, M = m, Root = root, RootPtr = root.Pointer, Id = id, Slot = slot,
                Seed = _seed = _seed * 1103515245 + 12345,
            };
            var holder = new GameObject("tyr_overlay_" + spec.Name);
            holder.transform.SetParent(root, false);
            float s = m.Height > 0.01f ? spec.Height / m.Height : 1f;
            holder.transform.localPosition = Vector3.zero;
            holder.transform.localRotation = Quaternion.Euler(0f, spec.Yaw, 0f);
            holder.transform.localScale = new Vector3(s, s, s);
            inst.Holder = holder;
            int nj = m.JointCount;
            inst.Joints = new Transform[nj];
            for (int j = 0; j < nj; j++)
            {
                var go = new GameObject(m.JointNames[j]);
                var t = go.transform;
                t.SetParent(m.Parents[j] >= 0 ? inst.Joints[m.Parents[j]] : holder.transform, false);
                int o = j * 10;
                t.localPosition = new Vector3(m.Rest[o], m.Rest[o + 1], m.Rest[o + 2]);
                t.localRotation = new Quaternion(m.Rest[o + 3], m.Rest[o + 4], m.Rest[o + 5], m.Rest[o + 6]);
                t.localScale = new Vector3(m.Rest[o + 7], m.Rest[o + 8], m.Rest[o + 9]);
                inst.Joints[j] = t;
            }

            var skinGo = new GameObject("tyr_skin");
            skinGo.transform.SetParent(holder.transform, false);
            var smr = skinGo.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = m.Mesh;
            smr.sharedMaterials = m.Materials;
            smr.bones = inst.Joints;
            smr.rootBone = inst.Joints[0];
            smr.updateWhenOffscreen = true;
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            smr.receiveShadows = true;
            inst.Smr = smr;
            inst.SmrPtr = smr.Pointer;
            // copy layer and rendering layers from a donor renderer so lighting/outline passes treat it like the unit
            var rs = root.GetComponentsInChildren<Renderer>(true);
            foreach (var r in rs)
            {
                if (r.Pointer == smr.Pointer) continue;
                skinGo.layer = r.gameObject.layer;
                holder.layer = r.gameObject.layer;
                smr.renderingLayerMask = r.renderingLayerMask;
                break;
            }

            inst.Pose = new float[nj * 10];
            inst.From = new float[nj * 10];
            inst.ScaleSet = new bool[nj];
            Array.Copy(m.Rest, inst.Pose, inst.Pose.Length);
            HideDonor(inst);
            return inst;
        }

        static void HideDonor(Instance inst)
        {
            var rs = inst.Root.GetComponentsInChildren<Renderer>(true);
            foreach (var r in rs)
            {
                if (r == null || r.Pointer == inst.SmrPtr) continue;
                if (!r.forceRenderingOff)
                {
                    r.forceRenderingOff = true;
                    inst.Hidden.Add(r);
                }
            }
        }

        public static void Release(IntPtr ptr)
        {
            if (!Instances.TryGetValue(ptr, out var inst)) return;
            Instances.Remove(ptr);
            foreach (var r in inst.Hidden)
            {
                try
                {
                    if (r != null) r.forceRenderingOff = false;
                }
                catch
                {
                }
            }

            try
            {
                if (inst.Holder != null) UnityEngine.Object.Destroy(inst.Holder);
            }
            catch
            {
            }
        }

        public static void ReleaseAll()
        {
            var keys = new List<IntPtr>(Instances.Keys);
            foreach (var k in keys) Release(k);
        }

        static Anim Decide(Instance inst, VehicleVisualPuppet p)
        {
            bool dead = false;
            try
            {
                dead = p.DestructionInfo.State != DestructionState.None || p._health <= 0f;
            }
            catch
            {
            }

            if (dead) return Anim.Die;
            bool melee = p._inCoDi || p._isCharging;
            bool aiming = false;
            try
            {
                var ws = p._weapons;
                var vw = ws == null ? null : ws._visualWeapons;
                if (vw != null)
                {
                    foreach (var kv in vw)
                    {
                        var w = kv.Value;
                        if (w == null) continue;
                        var rw = w.TryCast<RangedVisualPuppetWeapon>();
                        if (rw != null)
                        {
                            var st = (int)rw._visualState;
                            if ((st & 2) != 0) inst.LastShot = _now;
                            if ((st & 1) != 0) aiming = true;
                            continue;
                        }

                        var mw = w.TryCast<MeleeVisualPuppetWeapon>();
                        if (mw != null && p._inCombat && (mw.AttackStarted || mw._targetEntityId > 0)) melee = true;
                    }
                }
            }
            catch
            {
            }

            if (melee) return Anim.Melee;
            if (p._isMoving) return Anim.Move;
            if (_now - inst.LastShot < 1.5f || aiming) return Anim.Fire;
            return Anim.Idle;
        }

        static string[] ClipsFor(ModelSpec s, Anim a)
        {
            switch (a)
            {
                case Anim.Move: return s.Move.Length > 0 ? s.Move : s.Idle;
                case Anim.Melee: return s.Melee.Length > 0 ? s.Melee : s.Idle;
                case Anim.Fire: return s.Fire.Length > 0 ? s.Fire : s.Idle;
                case Anim.Die: return s.Die.Length > 0 ? s.Die : s.Idle;
                default: return s.Idle;
            }
        }

        static Clip Pick(Instance inst, Anim a)
        {
            var names = ClipsFor(inst.Spec, a);
            if (names.Length == 0) return null;
            inst.Seed = inst.Seed * 1103515245 + 12345;
            var n = names[(int)((uint)inst.Seed >> 16) % names.Length];
            inst.M.Clips.TryGetValue(n, out var c);
            return c;
        }

        static void Update(Instance inst, float dt)
        {
            var p = inst.Puppet;
            bool vis = true;
            try
            {
                vis = p.IsVisible;
            }
            catch
            {
            }

            if (vis != inst.Shown)
            {
                inst.Holder.SetActive(vis);
                inst.Shown = vis;
            }

            if (!vis) return;
            if (_now >= inst.NextScan)
            {
                inst.NextScan = _now + 0.5f;
                HideDonor(inst);
            }

            var a = Decide(inst, p);
            if (a != inst.State)
            {
                if (inst.Logged < 12 && Plugin.CensusOn)
                {
                    inst.Logged++;
                    Plugin.Note($"state {inst.Id} slot {inst.Slot} #{inst.Ptr.ToInt64() & 0xffff:x}: {inst.State} -> {a} (moving {p._isMoving}, combat {p._inCombat}, codi {p._inCoDi}, charging {p._isCharging}, health {p._health:0.0}, speed {p._motionSpeed:0.0})");
                }

                Array.Copy(inst.Pose, inst.From, inst.Pose.Length);
                inst.BlendT = inst.State < 0 ? Blend : 0f;
                inst.State = a;
                inst.Clip = Pick(inst, a);
                inst.T = 0f;
            }

            var clip = inst.Clip;
            if (clip == null) return;
            float rate = 1f;
            if (a == Anim.Move && inst.Spec.MoveSpeed > 0.01f)
            {
                float sp = 0f;
                try
                {
                    sp = p._motionSpeed;
                }
                catch
                {
                }

                rate = sp > 0.1f ? Mathf.Clamp(sp / inst.Spec.MoveSpeed, 0.5f, 2.5f) : 1f;
            }

            inst.T += dt * rate;
            if (clip.Loop || a == Anim.Idle || a == Anim.Move || a == Anim.Fire)
            {
                if (clip.Length > 0 && inst.T > clip.Length)
                {
                    inst.T %= clip.Length;
                    if (a == Anim.Idle || a == Anim.Melee)
                    {
                        // vary idles and strikes between loops
                        var next = Pick(inst, a);
                        if (next != null && next != clip)
                        {
                            Array.Copy(inst.Pose, inst.From, inst.Pose.Length);
                            inst.BlendT = 0f;
                            inst.Clip = clip = next;
                            inst.T = 0f;
                        }
                    }
                }
            }
            else if (a == Anim.Melee && clip.Length > 0 && inst.T > clip.Length)
            {
                var next = Pick(inst, a) ?? clip;
                Array.Copy(inst.Pose, inst.From, inst.Pose.Length);
                inst.BlendT = 0f;
                inst.Clip = clip = next;
                inst.T = 0f;
            }

            Sample(inst, clip, inst.T);
            Apply(inst, dt);
        }

        static void Sample(Instance inst, Clip c, float t)
        {
            int nj = inst.M.JointCount;
            float f = t * c.Fps;
            int i0 = (int)Math.Floor(f);
            float w = f - i0;
            int last = c.Frames - 1;
            int i1;
            if (c.Loop)
            {
                i0 = ((i0 % c.Frames) + c.Frames) % c.Frames;
                i1 = (i0 + 1) % c.Frames;
            }
            else
            {
                if (i0 >= last)
                {
                    i0 = last;
                    w = 0f;
                }

                if (i0 < 0) i0 = 0;
                i1 = Math.Min(i0 + 1, last);
            }

            var d = c.Data;
            var pose = inst.Pose;
            int b0 = i0 * nj * 10, b1 = i1 * nj * 10;
            for (int j = 0; j < nj; j++)
            {
                int o = j * 10;
                int a0 = b0 + o, a1 = b1 + o;
                for (int k = 0; k < 3; k++) pose[o + k] = d[a0 + k] + (d[a1 + k] - d[a0 + k]) * w;
                for (int k = 7; k < 10; k++) pose[o + k] = d[a0 + k] + (d[a1 + k] - d[a0 + k]) * w;
                float x0 = d[a0 + 3], y0 = d[a0 + 4], z0 = d[a0 + 5], w0 = d[a0 + 6];
                float x1 = d[a1 + 3], y1 = d[a1 + 4], z1 = d[a1 + 5], w1 = d[a1 + 6];
                if (x0 * x1 + y0 * y1 + z0 * z1 + w0 * w1 < 0f)
                {
                    x1 = -x1; y1 = -y1; z1 = -z1; w1 = -w1;
                }

                float x = x0 + (x1 - x0) * w, y = y0 + (y1 - y0) * w, z = z0 + (z1 - z0) * w, ww = w0 + (w1 - w0) * w;
                float n = (float)Math.Sqrt(x * x + y * y + z * z + ww * ww);
                if (n < 1e-6f) n = 1f;
                pose[o + 3] = x / n; pose[o + 4] = y / n; pose[o + 5] = z / n; pose[o + 6] = ww / n;
            }
        }

        static void Apply(Instance inst, float dt)
        {
            int nj = inst.M.JointCount;
            var pose = inst.Pose;
            float bw = 1f;
            if (inst.BlendT < Blend)
            {
                inst.BlendT += dt;
                bw = Mathf.Clamp01(inst.BlendT / Blend);
            }

            var from = inst.From;
            for (int j = 0; j < nj; j++)
            {
                int o = j * 10;
                float px = pose[o], py = pose[o + 1], pz = pose[o + 2];
                float qx = pose[o + 3], qy = pose[o + 4], qz = pose[o + 5], qw = pose[o + 6];
                float sx = pose[o + 7], sy = pose[o + 8], sz = pose[o + 9];
                if (bw < 1f)
                {
                    px = from[o] + (px - from[o]) * bw;
                    py = from[o + 1] + (py - from[o + 1]) * bw;
                    pz = from[o + 2] + (pz - from[o + 2]) * bw;
                    float fx = from[o + 3], fy = from[o + 4], fz = from[o + 5], fw = from[o + 6];
                    if (fx * qx + fy * qy + fz * qz + fw * qw < 0f)
                    {
                        qx = -qx; qy = -qy; qz = -qz; qw = -qw;
                    }

                    qx = fx + (qx - fx) * bw; qy = fy + (qy - fy) * bw; qz = fz + (qz - fz) * bw; qw = fw + (qw - fw) * bw;
                    float n = (float)Math.Sqrt(qx * qx + qy * qy + qz * qz + qw * qw);
                    if (n > 1e-6f)
                    {
                        qx /= n; qy /= n; qz /= n; qw /= n;
                    }

                    sx = from[o + 7] + (sx - from[o + 7]) * bw;
                    sy = from[o + 8] + (sy - from[o + 8]) * bw;
                    sz = from[o + 9] + (sz - from[o + 9]) * bw;
                    pose[o] = px; pose[o + 1] = py; pose[o + 2] = pz;
                    pose[o + 3] = qx; pose[o + 4] = qy; pose[o + 5] = qz; pose[o + 6] = qw;
                    pose[o + 7] = sx; pose[o + 8] = sy; pose[o + 9] = sz;
                }

                var t = inst.Joints[j];
                t.SetLocalPositionAndRotation(new Vector3(px, py, pz), new Quaternion(qx, qy, qz, qw));
                bool unit = Math.Abs(sx - 1f) < 1e-4f && Math.Abs(sy - 1f) < 1e-4f && Math.Abs(sz - 1f) < 1e-4f;
                if (!unit || inst.ScaleSet[j])
                {
                    t.localScale = new Vector3(sx, sy, sz);
                    inst.ScaleSet[j] = !unit;
                }
            }
        }

        // ---------- diagnostics ----------

        static void Census(VehicleVisualPuppet p, string id, int slot)
        {
            if (!Plugin.CensusOn) return;
            var key = id + "|" + slot;
            if (Censused.Contains(key)) return;
            Censused.Add(key);
            try
            {
                var sb = new StringBuilder();
                sb.Append("census ").Append(id).Append(" slot ").Append(slot);
                var model = p.Model;
                if (model != null)
                {
                    var root = model.transform;
                    var rs = root.GetComponentsInChildren<Renderer>(true);
                    var b = new Bounds();
                    bool any = false;
                    foreach (var r in rs)
                    {
                        if (!any)
                        {
                            b = r.bounds;
                            any = true;
                        }
                        else b.Encapsulate(r.bounds);
                    }

                    sb.Append($" root '{root.name}' scale {root.lossyScale.x:0.00} renderers {rs.Length} size {b.size.x:0.00}x{b.size.y:0.00}x{b.size.z:0.00} lod {model.LODLevel}");
                    sb.Append(" forward ").Append(root.forward.ToString("F2"));
                }
                else sb.Append(" (no model)");

                sb.Append(" tyranid-slot ").Append(Plugin.IsTyranidSlot(slot) ? "yes" : "no");
                sb.Append(" mapped ").Append(Mapping.For(id) != null ? Mapping.For(id).Name : "-");
                Plugin.Note(sb.ToString());
            }
            catch (Exception e)
            {
                Plugin.Note("census " + id + " failed: " + e.Message);
            }
        }

        static GameObject _camGo;
        static Camera _cam;
        static RenderTexture _rt;

        /// <summary>Close-up pictures of overlays for checking (config PhotoEvery seconds, 0 = off).</summary>
        static void Photo()
        {
            if (Plugin.PhotoEvery <= 0f) return;
            if (_nextPhoto < 0f) _nextPhoto = _now + Plugin.PhotoFirst;
            if (_now < _nextPhoto || _photoN >= Plugin.PhotoMax) return;
            _nextPhoto = _now + Plugin.PhotoEvery;
            Instance best = null;
            int k = 0;
            foreach (var inst in Instances.Values)
            {
                if (!inst.Shown || inst.Holder == null) continue;
                // rotate through models and states so each picture shows something new
                if (best == null || ((k + _photoN) % 3 == 0)) best = inst;
                k++;
            }

            if (best == null) return;
            try
            {
                if (_cam == null)
                {
                    _camGo = new GameObject("tyr_photo_cam");
                    UnityEngine.Object.DontDestroyOnLoad(_camGo);
                    _cam = _camGo.AddComponent<Camera>();
                    _cam.enabled = false;
                    _cam.fieldOfView = 30f;
                    _cam.nearClipPlane = 0.1f;
                    _cam.farClipPlane = 600f;
                    _rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
                    _rt.Create();
                    _cam.targetTexture = _rt;
                }

                var target = best.Root.position;
                float h = Math.Max(best.Spec.Height, 1f);
                var fwd = best.Root.forward;
                var side = best.Root.right;
                var dir = (fwd * 0.8f + side * 0.6f).normalized;
                if ((_photoN & 1) == 1) dir = (side * 1f - fwd * 0.2f).normalized; // side view every other shot
                float dist = 4.5f * h + 3f;
                _camGo.transform.position = target + dir * dist + Vector3.up * (1.6f * h + 1.5f);
                _camGo.transform.LookAt(target + Vector3.up * (0.45f * h));
                _cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = _rt;
                var tex = new Texture2D(_rt.width, _rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, _rt.width, _rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                var png = ImageConversion.EncodeToPNG(tex);
                UnityEngine.Object.Destroy(tex);
                _photoN++;
                var file = Path.Combine(Plugin.DebugDir, $"photo_{_photoN:00}_{best.Spec.Name}_{best.State}.png");
                File.WriteAllBytes(file, png);
                Plugin.Note($"photo {file} ({best.Id}, slot {best.Slot}, state {best.State}, at {target}, {Instances.Count} overlays)");
            }
            catch (Exception e)
            {
                Plugin.Note("photo failed: " + e);
                Plugin.PhotoEvery = 0f;
            }
        }
    }
}
