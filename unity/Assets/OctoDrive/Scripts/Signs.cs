// Turkish (Vienna convention) road signs as cut-out faces: speed limits (a red ring round black figures), DUR
// (a red octagon), YOL VER (a red-bordered triangle point down), the main road (a yellow diamond), a school
// crossing (a red-bordered triangle with two children) and no parking (a blue disc in a red ring, one red bar).
// Each face is drawn once into a texture, its outside cut away with alpha; the back is the same shape in grey.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace OctoDrive
{
    public static class TrafficSigns
    {
        const int N = 256;
        static readonly Color32 Red = new Color32(200, 20, 25, 255), White = new Color32(245, 245, 240, 255),
            Ink = new Color32(15, 15, 15, 255), Clear = new Color32(0, 0, 0, 0), Blue = new Color32(20, 80, 170, 255),
            Yellow = new Color32(245, 190, 20, 255);

        static readonly Dictionary<string, Material> faces = new Dictionary<string, Material>(), backs = new Dictionary<string, Material>();

        /// <summary>A face from `paint` (p from -0.5 to 0.5 each way, y up; the colour under it from `under`,
        /// a picture with text when there is some).</summary>
        static Material Make(string name, Func<Vector2, Color32, Color32> paint, Texture2D under = null)
        {
            if (faces.TryGetValue(name, out var m)) return m;
            var src = under != null ? under.GetPixels32() : null;
            int w = under != null ? under.width : N, h = under != null ? under.height : N;
            var px = new Color32[w * h];
            var back = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2((x + 0.5f) / w - 0.5f, (y + 0.5f) / h - 0.5f);
                    var c = paint(p, src != null ? src[y * w + x] : White);
                    px[y * w + x] = c;
                    back[y * w + x] = c.a > 0 ? new Color32(140, 142, 146, 255) : Clear;
                }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 };
            tex.SetPixels32(px); tex.Apply(true);
            var btex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name + " back", wrapMode = TextureWrapMode.Clamp };
            btex.SetPixels32(back); btex.Apply(true);
            m = Cut(Look.Solid(name, Color.white, 0.35f), tex);
            faces[name] = m;
            backs[name] = Cut(Look.Solid(name + " back", Color.white, 0.4f, 0.5f), btex);
            if (under != null) UnityEngine.Object.Destroy(under);
            return m;
        }

        static Material Cut(Material m, Texture2D tex)
        {
            m.SetTexture("_BaseMap", tex);
            m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.5f); m.EnableKeyword("_ALPHATEST_ON");
            return m;
        }

        static float glow = -1f;
        /// <summary>Night: the faces shine back the headlights and street lamps (retroreflective sheeting), drawn
        /// as a soft glow of their own colours; 0 by day.</summary>
        public static void Glow(float k)
        {
            if (Mathf.Abs(k - glow) < 1e-3f) return;
            glow = k;
            foreach (var m in faces.Values)
            {
                if (k > 0f)
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetTexture("_EmissionMap", m.GetTexture("_BaseMap"));
                    m.SetColor("_EmissionColor", Color.white * k);
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
                else { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); }
            }
        }

        /// <summary>The grey back of a face made here.</summary>
        public static Material Back(Material face) => backs[face.name];
        /// <summary>Height over width of a face (1 but for plates).</summary>
        public static float Aspect(Material face)
        {
            var t = face.GetTexture("_BaseMap");
            return t != null ? (float)t.height / t.width : 1f;
        }

        /// <summary>The plate under a no-parking sign: a double arrow and "15 m" in black on white, a black edge
        /// (the zone runs 15 m either way).</summary>
        public static Material ParkPlate => Make("Park 15 m", (p, c) =>
        {
            if (Mathf.Abs(p.x) > 0.49f || Mathf.Abs(p.y) > 0.47f) return Clear;
            if (Mathf.Abs(p.x) > 0.475f || Mathf.Abs(p.y) > 0.43f) return Ink;
            bool shaft = Mathf.Abs(p.y) < 0.055f && p.x > -0.40f && p.x < -0.08f;
            bool left = p.x > -0.44f && p.x < -0.36f && Mathf.Abs(p.y) < (p.x + 0.44f) / 0.08f * 0.24f;
            bool right = p.x < -0.04f && p.x > -0.12f && Mathf.Abs(p.y) < (-0.04f - p.x) / 0.08f * 0.24f;
            return shaft || left || right ? Ink : c;
        }, faces.ContainsKey("Park 15 m") ? null : Labels.Render("Park plate words", 2.4f, 1f, 512, Color.white, st => st.Text("15 m", 0.52f, 0f, 0.46f, Color.black)));

        static Texture2D Words(string name, string text, float height, Color ink, Color ground) =>
            Labels.Render(name + " words", 1f, 1f, N, ground, st => st.Text(text, 0f, 0f, height, ink));

        /// <summary>A speed limit: black figures in a white disc with a red ring.</summary>
        public static Material Limit(int kmh) => Make("Limit " + kmh, (p, c) =>
        {
            float r = p.magnitude;
            return r > 0.49f ? Clear : r > 0.4f ? Red : c;
        }, faces.ContainsKey("Limit " + kmh) ? null : Words("Limit " + kmh, kmh.ToString(), 0.38f, Color.black, Color.white));

        /// <summary>DUR: white letters on a red octagon with a thin white rim.</summary>
        public static Material Dur => Make("DUR", (p, c) =>
        {
            float o = Mathf.Max(Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)), (Mathf.Abs(p.x) + Mathf.Abs(p.y)) * 0.7071f);
            return o > 0.48f ? Clear : o > 0.45f ? White : c;
        }, faces.ContainsKey("DUR") ? null : Words("DUR", "DUR", 0.25f, Color.white, new Color(0.78f, 0.08f, 0.1f)));

        static float Edge(Vector2 p, Vector2 u, Vector2 v) { var d = (v - u).normalized; return (p.x - u.x) * d.y - (p.y - u.y) * d.x; }
        static float Seg(Vector2 p, Vector2 u, Vector2 v) { var d = v - u; float t = Mathf.Clamp01(Vector2.Dot(p - u, d) / d.sqrMagnitude); return (p - (u + d * t)).magnitude; }
        /// <summary>How far inside a triangle (clockwise corners), negative outside.</summary>
        static float Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c) => Mathf.Min(Edge(p, a, b), Mathf.Min(Edge(p, b, c), Edge(p, c, a)));

        /// <summary>YOL VER: a white triangle point down in a broad red border.</summary>
        public static Material YolVer => Make("YOL VER", (p, c) =>
        {
            float i = Inside(p, new Vector2(0f, -0.46f), new Vector2(-0.48f, 0.38f), new Vector2(0.48f, 0.38f));
            return i < 0f ? Clear : i < 0.085f ? Red : White;
        });

        /// <summary>The main road: a yellow diamond with a white rim and a thin dark edge.</summary>
        public static Material MainRoad => Make("Ana yol", (p, c) =>
        {
            float d = (Mathf.Abs(p.x) + Mathf.Abs(p.y)) * 0.7071f;
            return d > 0.35f ? Clear : d > 0.335f ? Ink : d > 0.27f ? White : Yellow;
        });

        /// <summary>School crossing: a red-bordered triangle with two children walking, the elder ahead.</summary>
        public static Material School => Make("Okul geçidi", (p, c) =>
        {
            float i = Inside(p, new Vector2(0f, 0.46f), new Vector2(0.48f, -0.36f), new Vector2(-0.48f, -0.36f));
            if (i < 0f) return Clear;
            if (i < 0.075f) return Red;
            bool Child(Vector2 at, float s, float lean, bool satchel)
            {
                Vector2 q = (p - at) / s;
                return (q - new Vector2(0.02f + lean, 0.5f)).magnitude < 0.11f                                   // head
                    || Seg(q, new Vector2(lean, 0.36f), new Vector2(0f, 0.05f)) < 0.08f                         // body
                    || Seg(q, new Vector2(0f, 0.05f), new Vector2(-0.13f, -0.34f)) < 0.055f                     // back leg
                    || Seg(q, new Vector2(0f, 0.05f), new Vector2(0.15f, -0.34f)) < 0.055f                      // front leg
                    || Seg(q, new Vector2(lean, 0.3f), new Vector2(0.2f, 0.1f)) < 0.045f                        // arm, ahead
                    || satchel && q.x > -0.25f && q.x < -0.07f && q.y > 0.1f && q.y < 0.36f;                    // satchel
            }
            // The Turkish sign: a small child in front, an older one behind with a satchel, holding its hand.
            bool hands = Seg(p, new Vector2(-0.04f, -0.05f), new Vector2(0.07f, -0.08f)) < 0.014f;
            return Child(new Vector2(0.14f, -0.15f), 0.27f, 0.03f, false) || Child(new Vector2(-0.10f, -0.06f), 0.42f, 0.04f, true) || hands ? Ink : White;
        });

        /// <summary>Pedestrian crossing (Turkish "Yaya geçidi"): a blue square with a white edge, in it a white
        /// triangle point up, and in that a black figure walking over zebra stripes.</summary>
        public static Material Crossing => Make("Yaya geçidi", (p, c) =>
        {
            float ax = Mathf.Abs(p.x), ay = Mathf.Abs(p.y);
            if (ax > 0.49f || ay > 0.49f) return Clear;
            if (ax > 0.45f || ay > 0.45f) return White;
            float i = Inside(p, new Vector2(0f, 0.39f), new Vector2(0.4f, -0.33f), new Vector2(-0.4f, -0.33f));
            if (i < 0f) return Blue;
            // Zebra stripes along the bottom of the triangle.
            if (p.y < -0.2f && p.y > -0.28f && Mathf.Repeat(p.x + 0.5f, 0.09f) < 0.05f && ax < 0.3f) return Ink;
            Vector2 q = (p - new Vector2(0f, -0.2f)) / 0.42f; // the walker, feet on the stripes
            bool walker = (q - new Vector2(0.03f, 0.88f)).magnitude < 0.1f                                   // head
                || Seg(q, new Vector2(0.02f, 0.74f), new Vector2(-0.01f, 0.38f)) < 0.075f                     // body
                || Seg(q, new Vector2(-0.01f, 0.38f), new Vector2(-0.2f, 0.02f)) < 0.05f                      // back leg
                || Seg(q, new Vector2(-0.01f, 0.38f), new Vector2(0.2f, 0.02f)) < 0.05f                       // front leg
                || Seg(q, new Vector2(0.02f, 0.68f), new Vector2(0.2f, 0.46f)) < 0.04f                        // arm ahead
                || Seg(q, new Vector2(0.02f, 0.68f), new Vector2(-0.16f, 0.48f)) < 0.04f;                     // arm behind
            return walker ? Ink : White;
        });

        /// <summary>Three arrows chasing each other round a ring (anticlockwise, as the traffic goes round an island
        /// where it keeps right), between radii r0 and r1.</summary>
        static bool RingArrows(Vector2 p, float r0, float r1)
        {
            float r = p.magnitude, a = Mathf.Repeat(Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg + 30f, 120f);
            float rm = (r0 + r1) / 2f, w = (r1 - r0) / 2f;
            if (a > 8f && a < 84f) return Mathf.Abs(r - rm) < w;
            if (a >= 84f && a < 116f) return Mathf.Abs(r - rm) < (w + 0.075f) * (1f - (a - 84f) / 32f);
            return false;
        }

        /// <summary>Roundabout (Turkish "Ada etrafında dönünüz"): three white arrows round a blue disc with a white rim.</summary>
        public static Material Roundabout => Make("Göbek", (p, c) =>
        {
            float r = p.magnitude;
            if (r > 0.49f) return Clear;
            if (r > 0.455f) return White;
            return RingArrows(p, 0.17f, 0.27f) ? White : Blue;
        });

        /// <summary>Roundabout ahead: a red-bordered triangle with three black arrows going round in it.</summary>
        public static Material RoundaboutAhead => Make("Dönel kavşak", (p, c) =>
        {
            float i = Inside(p, new Vector2(0f, 0.46f), new Vector2(0.48f, -0.36f), new Vector2(-0.48f, -0.36f));
            if (i < 0f) return Clear;
            if (i < 0.075f) return Red;
            return RingArrows((p - new Vector2(0f, -0.06f)) / 0.62f, 0.15f, 0.27f) ? Ink : White;
        });

        /// <summary>No parking: a blue disc in a red ring with one red bar from top left to bottom right.</summary>
        public static Material NoParking => Make("Park yasak", (p, c) =>
        {
            float r = p.magnitude;
            if (r > 0.49f) return Clear;
            if (r > 0.4f) return Red;
            return Mathf.Abs(p.x + p.y) * 0.7071f < 0.05f ? Red : Blue;
        });
    }
}
