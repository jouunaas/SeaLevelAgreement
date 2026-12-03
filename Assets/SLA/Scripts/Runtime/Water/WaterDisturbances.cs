using System.Collections.Generic;
using UnityEngine;

// Ported from Thalassophobia (Water/WaterDisturbances.cs lines 1-102, 2026-12-02): WaterFX removed.
namespace SLA.Water
{
    /// <summary>
    /// Things breaking the surface (ThalWater.hlsl ThalDisturb): a body under/at the surface lifts a mound of water
    /// with a white rim (Body, moved every frame by its owner), and impacts send out rings (Ring, fire and forget).
    /// The same function runs on the CPU (HeightAt) so floating divers and items ride the bulges and rings too.
    /// Cosmetic and local: every peer makes its own from the creatures/boat/divers it sees.
    /// </summary>
    public static class WaterDisturbances
    {
        public const int Max = 64;   // matches THAL_DISTURB_MAX in ThalWater.hlsl
        const int Keep = 160;        // tracked; the Max nearest the camera are drawn
        sealed class D { public Vector2 Pos; public float Radius, Lift, Speed, Foam, Life, Born; public bool Body; public object Owner; }
        static readonly List<D> _list = new List<D>();
        static readonly Vector4[] _a = new Vector4[Max], _b = new Vector4[Max];
        static readonly int AId = Shader.PropertyToID("_ThalDisturbA"), BId = Shader.PropertyToID("_ThalDisturbB"), NId = Shader.PropertyToID("_ThalDisturbCount");
        static int _frame = -1;

        /// <summary>An expanding ring (impact, surfacing, a stroke of a tail).</summary>
        public static void Ring(Vector3 at, float width, float lift, float speed, float foam, float life)
        {
            if (_list.Count >= Keep) _list.RemoveAt(FirstRing());
            _list.Add(new D { Pos = new Vector2(at.x, at.z), Radius = width, Lift = lift, Speed = Mathf.Max(0.1f, speed), Foam = foam, Life = life, Born = Time.time });
        }

        /// <summary>A body at the surface this frame (call every frame while it is there; it fades out ~0.5 s after the last call).</summary>
        public static void Body(object owner, Vector3 at, float radius, float lift, float foam)
        {
            foreach (var d in _list)
                if (d.Body && ReferenceEquals(d.Owner, owner)) { d.Pos = new Vector2(at.x, at.z); d.Radius = radius; d.Lift = lift; d.Foam = foam; d.Born = Time.time; return; }
            if (_list.Count >= Keep) _list.RemoveAt(FirstRing());
            _list.Add(new D { Body = true, Owner = owner, Pos = new Vector2(at.x, at.z), Radius = radius, Lift = lift, Foam = foam, Life = 0.5f, Born = Time.time });
        }

        static int FirstRing()
        {
            for (int i = 0; i < _list.Count; i++) if (!_list[i].Body) return i;
            return 0;
        }

        /// <summary>Upload once per frame (Ocean calls it).</summary>
        public static void Upload()
        {
            if (_frame == Time.frameCount) return;
            _frame = Time.frameCount;
            float now = Time.time;
            _list.RemoveAll(d => now - d.Born > d.Life);
            // The Max nearest the camera (rings far out at sea can't be seen anyway).
            var cam = Camera.main;
            if (_list.Count > Max && cam != null)
            {
                var c = new Vector2(cam.transform.position.x, cam.transform.position.z);
                _list.Sort((x, y) => (x.Pos - c).sqrMagnitude.CompareTo((y.Pos - c).sqrMagnitude));
            }
            int n = Mathf.Min(_list.Count, Max);
            for (int i = 0; i < n; i++)
            {
                var d = _list[i];
                _a[i] = new Vector4(d.Pos.x, d.Pos.y, d.Radius, d.Lift);
                _b[i] = new Vector4(now - d.Born, d.Body ? 0f : d.Speed, d.Foam, d.Life);
            }
            Shader.SetGlobalVectorArray(AId, _a);
            Shader.SetGlobalVectorArray(BId, _b);
            Shader.SetGlobalInt(NId, n);
        }

        /// <summary>CPU copy of ThalDisturb (height only).</summary>
        public static float Height(float x, float z)
        {
            if (_list.Count == 0) return 0f;
            float h = 0f, now = Time.time;
            foreach (var d in _list)
            {
                float age = now - d.Born;
                float fade = Mathf.Clamp01(1f - age / Mathf.Max(d.Life, 0.01f));
                float dx = x - d.Pos.x, dz = z - d.Pos.y, r2 = dx * dx + dz * dz;
                if (d.Body) { h += d.Lift * Mathf.Exp(-r2 / (d.Radius * d.Radius)) * fade; continue; }
                float front = d.Speed * age, w = Mathf.Max(d.Radius, 0.4f), xr = Mathf.Sqrt(r2) - front;
                if (Mathf.Abs(xr) > w * 3f) continue;
                h += d.Lift * Mathf.Cos(xr * Mathf.PI / w) * Mathf.Exp(-xr * xr / (w * w)) * fade / Mathf.Sqrt(1f + front / w);
            }
            return h;
        }

        public static void Clear() { _list.Clear(); _frame = -1; }

        /// <summary>Disturbances alive within r of p (tests).</summary>
        public static int CountNear(Vector3 p, float r)
        {
            int n = 0; var c = new Vector2(p.x, p.z);
            foreach (var d in _list) if ((d.Pos - c).sqrMagnitude < r * r) n++;
            return n;
        }
    }
}
