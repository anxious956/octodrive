// The OctoDrive car: an original procedural executive sedan (long bonnet, separate boot, big
// grille, chrome details), 4.95 m long and 1.88 m wide,
// facing +Z with its wheels on y = 0. The body is a deformed superellipsoid: rounded-rectangle
// sections whose height and width follow smooth side and plan profiles, closed at both ends.
// Lights, door gaps and trim are thin strips laid onto that surface, so nothing is "stuck on".
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OctoDrive
{
    public static class CarModel
    {
        public const float L = 2.475f, W = 0.915f;
        public const float FRONT_AXLE = 1.60f, REAR_AXLE = -1.36f, WHEEL_R = 0.355f, ARCH_R = 0.425f, TRACK = 0.80f;
        /// <summary>Layer for real cars, so the reflection camera can leave them out.</summary>
        public const int LAYER = 3;

        // Side profile (z, y), nose to tail: an upright nose, long bonnet, beltline rising to a flat boot lid.
        static readonly float[] TopKnots = { 2.475f, 0.68f, 2.30f, 0.775f, 1.85f, 0.825f, 1.0f, 0.865f, 0.55f, 0.89f, 0.0f, 0.92f, -1.0f, 0.95f, -1.6f, 0.975f, -2.25f, 0.995f, -2.475f, 0.95f };
        static readonly float[] BottomKnots = { 2.475f, 0.30f, 2.15f, 0.21f, 1.0f, 0.185f, -1.0f, 0.185f, -2.1f, 0.23f, -2.475f, 0.33f };
        // Greenhouse: windscreen far back, a high roof, a short rear window down onto the boot.
        static readonly float[] RoofKnots = { 0.55f, 0.885f, 0.15f, 1.20f, -0.25f, 1.425f, -0.75f, 1.465f, -1.15f, 1.425f, -1.45f, 1.22f, -1.66f, 0.975f };
        const float GLASS_FRONT = 0.55f, GLASS_BACK = -1.66f;

        /// <summary>Smooth cubic through (z, value) knots with z descending (no flat spots at the knots).</summary>
        static float Spline(float z, float[] k)
        {
            int n = k.Length / 2;
            if (z >= k[0]) return k[1];
            if (z <= k[2 * n - 2]) return k[2 * n - 1];
            int i = 0;
            while (i < n - 2 && z < k[2 * i + 2]) i++;
            float z0 = k[2 * i], z1 = k[2 * i + 2], p0 = k[2 * i + 1], p1 = k[2 * i + 3];
            float m0 = Slope(k, i, n), m1 = Slope(k, i + 1, n);
            float h = z1 - z0, t = (z - z0) / h, t2 = t * t, t3 = t2 * t;
            return (2 * t3 - 3 * t2 + 1) * p0 + (t3 - 2 * t2 + t) * h * m0 + (-2 * t3 + 3 * t2) * p1 + (t3 - t2) * h * m1;
        }

        static float Slope(float[] k, int i, int n)
        {
            int a = Mathf.Max(0, i - 1), b = Mathf.Min(n - 1, i + 1);
            if (i == 0 || i == n - 1) return 0f; // ends meet the caps level
            float d0 = (k[2 * i + 1] - k[2 * a + 1]) / (k[2 * i] - k[2 * a]);
            float d1 = (k[2 * b + 1] - k[2 * i + 1]) / (k[2 * b] - k[2 * i]);
            return d0 * d1 <= 0f ? 0f : (d0 + d1) / 2; // no overshoot at a peak
        }

        static float Top(float z) => Spline(z, TopKnots);
        static float Bottom(float z) => Spline(z, BottomKnots);
        static float Gauss(float d, float r) => Mathf.Exp(-(d * d) / (r * r));

        /// <summary>Half width at this station; s is the height on the section (-1 bottom, 1 top).</summary>
        static float Width(float z, float s)
        {
            // Hips over the wheels, a slight waist between them; the shoulders stay narrower.
            float flare = 0.020f * Gauss(z - FRONT_AXLE, 0.6f) + 0.030f * Gauss(z - REAR_AXLE, 0.7f) - 0.008f * Gauss(z + 0.1f, 0.7f);
            float low = 1f - Mathf.SmoothStep(0.2f, 0.85f, s);
            return W * (1f + flare * low) * (1f - 0.075f * Mathf.Pow(Mathf.Max(0f, s), 1.6f)); // tumblehome
        }

        // Section exponents: boxy sides, crowned top, tight lower edge.
        const float EX = 0.30f, EY_UP = 0.44f, EY_DOWN = 0.22f;
        // End rounding: front is rounder in plan; the tail is a cut-off (Kamm) tail.
        static void Ends(float u, out float sx, out float sy)
        {
            bool front = u > 0;
            float ez = front ? 0.20f : 0.15f, exz = front ? 0.45f : 0.38f, eyz = front ? 0.22f : 0.20f;
            float sin = Mathf.Pow(Mathf.Abs(u), 1f / ez);
            float cos = Mathf.Sqrt(Mathf.Max(0f, 1f - sin * sin));
            sx = Mathf.Pow(cos, exz); sy = Mathf.Pow(cos, eyz);
        }

        /// <summary>Negative inside the body (ignoring the wheel arches), positive outside.</summary>
        static float Inside(Vector3 p)
        {
            float u = p.z / L;
            if (Mathf.Abs(u) >= 1f) return 1f;
            Ends(u, out float sx, out float sy);
            float top = Top(p.z), bottom = Bottom(p.z), mid = (top + bottom) / 2, half = (top - bottom) / 2 * sy;
            if (half < 1e-4f) return 1f;
            float yn = (p.y - mid) / half;
            if (Mathf.Abs(yn) >= 1f) return 1f;
            float s = Mathf.Sign(yn) * Mathf.Pow(Mathf.Abs(yn), 1f / (yn > 0 ? EY_UP : EY_DOWN));
            float w = Width(p.z, s) * sx;
            if (w < 1e-4f) return 1f;
            float xn = Mathf.Abs(p.x) / w;
            return Mathf.Pow(xn, 2f / EX) + Mathf.Pow(Mathf.Abs(s), 2f) - 1f;
        }

        /// <summary>Walks from `from` along `dir` to the body surface; the point returned sits just outside it.</summary>
        static bool Hit(Vector3 from, Vector3 dir, out Vector3 point, out Vector3 normal, float lift = 0.004f)
        {
            point = from; normal = -dir;
            float step = 0.01f, t = 0f;
            while (t < 6f && Inside(from + dir * t) > 0f) t += step;
            if (t >= 6f) return false;
            float a = t - step, b = t;
            for (int i = 0; i < 24; i++) { float m = (a + b) / 2; if (Inside(from + dir * m) > 0f) a = m; else b = m; }
            var p = from + dir * a;
            const float e = 0.004f;
            var g = new Vector3(Inside(p + Vector3.right * e) - Inside(p - Vector3.right * e),
                                Inside(p + Vector3.up * e) - Inside(p - Vector3.up * e),
                                Inside(p + Vector3.forward * e) - Inside(p - Vector3.forward * e));
            normal = g.sqrMagnitude > 1e-12f ? g.normalized : -dir;
            if (Vector3.Dot(normal, dir) > 0f) normal = -dir;
            point = p + normal * lift;
            return true;
        }

        static float ArchTop(float z, out float strength)
        {
            strength = 0f;
            float best = 0f;
            foreach (float az in new[] { FRONT_AXLE, REAR_AXLE })
            {
                float d = Mathf.Abs(z - az);
                if (d < ARCH_R) { best = Mathf.Max(best, WHEEL_R + 0.02f + Mathf.Sqrt(ARCH_R * ARCH_R - d * d)); strength = 1f; }
            }
            return best;
        }

        static Mesh bodyMesh, glassMesh, tyreMesh, rimMesh, linerMesh;
        static Mesh[] stripMeshes; // headlights, taillight bar, dark trim, chrome

        static Mesh BuildBody()
        {
            const int STATIONS = 170, RING = 72;
            var verts = new List<Vector3>(); var tris = new List<int>();
            for (int k = 0; k <= STATIONS; k++)
            {
                float v = -1f + 2f * k / STATIONS;
                float u = Mathf.Sin(Mathf.PI / 2 * v);       // dense near nose and tail
                float z = u * L;
                Ends(u, out float sx, out float sy);
                float top = Top(z), bottom = Bottom(z), mid = (top + bottom) / 2, half = (top - bottom) / 2;
                float arch = ArchTop(z, out float archOn);
                for (int r = 0; r < RING; r++)
                {
                    float a = 2 * Mathf.PI * r / RING;
                    float c = Mathf.Cos(a), s = Mathf.Sin(a);
                    float x = Width(z, s) * sx * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), EX);
                    float y = mid + half * sy * Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), s > 0 ? EY_UP : EY_DOWN);
                    // Wheel arches: lift the outer lower body round each wheel.
                    if (archOn > 0f && y < arch)
                    {
                        float outer = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.52f * W, 0.68f * W, Mathf.Abs(x)));
                        y = Mathf.Lerp(y, arch, outer);
                    }
                    verts.Add(new Vector3(x, y, z));
                }
                if (k > 0)
                    for (int r = 0; r < RING; r++)
                    {
                        int a0 = (k - 1) * RING + r, a1 = (k - 1) * RING + (r + 1) % RING, b0 = k * RING + r, b1 = k * RING + (r + 1) % RING;
                        tris.AddRange(new[] { a0, a1, b1, a0, b1, b0 });
                    }
            }
            var mesh = new Mesh { name = "Car body", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Greenhouse: glass (submesh 0), painted pillars and roof (1), gloss-black B-pillar (2),
        /// and a chrome line round the side windows (3).</summary>
        static Mesh BuildGlass()
        {
            const int STATIONS = 90;
            float[] crown = { 0.85f, 0.6f, 0.3f, 0f, -0.3f, -0.6f, -0.85f };
            int RING = 8 + crown.Length;
            var verts = new List<Vector3>();
            var glass = new List<int>(); var paint = new List<int>(); var black = new List<int>(); var chrome = new List<int>();
            for (int k = 0; k <= STATIONS; k++)
            {
                float z = Mathf.Lerp(GLASS_FRONT, GLASS_BACK, k / (float)STATIONS);
                float wb = 0.80f * W * (1f - 0.07f * Mathf.InverseLerp(0.1f, GLASS_FRONT, z));
                Hit(new Vector3(wb, 2.5f, z), Vector3.down, out var baseP, out _, -0.015f);
                float baseY = baseP.y;
                float roof = Mathf.Max(Spline(z, RoofKnots), baseY + 0.005f);
                float wt = wb * 0.80f;
                float crownDrop = Mathf.Min(0.06f, (roof - baseY) * 0.3f);
                float topY = roof - crownDrop;
                float lineY = Mathf.Min(baseY + 0.03f, topY);
                var right = new[]
                {
                    new Vector3(wb, baseY, z),
                    new Vector3(Mathf.Lerp(wb, wt, 0.06f), lineY, z),
                    new Vector3(Mathf.Lerp(wb, wt, 0.5f), Mathf.Lerp(lineY, topY, 0.5f), z),
                    new Vector3(wt, topY, z),
                };
                verts.AddRange(right);
                foreach (float cv in crown) verts.Add(new Vector3(wt * cv * 0.97f, roof - crownDrop * Mathf.Pow(Mathf.Abs(cv), 2.5f), z));
                for (int i = 3; i >= 0; i--) verts.Add(new Vector3(-right[i].x, right[i].y, z));
                if (k == 0) continue;
                float zm = z - (GLASS_BACK - GLASS_FRONT) / STATIONS * 0.5f;
                bool window = zm < 0.42f && zm > -1.24f;
                bool bPillar = zm < -0.25f && zm > -0.40f;
                for (int r = 0; r < RING - 1; r++)
                {
                    int a0 = (k - 1) * RING + r, a1 = a0 + 1, b0 = k * RING + r, b1 = b0 + 1;
                    int side = r <= 2 ? r : (r >= RING - 4 ? RING - 2 - r : -1); // 0 chrome line, 1-2 side glass, -1 roof
                    bool edge = r == 3 || r == RING - 5;
                    List<int> to;
                    if (edge) to = paint;                                  // A-pillars and roof rails
                    else if (side == 0) to = window ? chrome : paint;
                    else if (side > 0) to = !window ? paint : bPillar ? black : glass;
                    else to = (zm < 0.12f && zm > -1.16f) ? paint : glass;  // painted roof between screens
                    to.AddRange(new[] { a0, b1, a1, a0, b0, b1 });
                }
            }
            var mesh = new Mesh { name = "Car glass", subMeshCount = 4 };
            mesh.SetVertices(verts);
            mesh.SetTriangles(glass, 0); mesh.SetTriangles(paint, 1); mesh.SetTriangles(black, 2); mesh.SetTriangles(chrome, 3);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A strip laid on the body between two rows of start points, each walked along `dir` to the paint.</summary>
        static void Strip(List<Vector3> verts, List<int> tris, Vector3[] rowA, Vector3[] rowB, Vector3 dir)
        {
            int n = rowA.Length;
            var pa = new Vector3[n]; var pb = new Vector3[n]; var ok = new bool[n]; var nrm = new Vector3[n];
            for (int i = 0; i < n; i++)
                ok[i] = Hit(rowA[i], dir, out pa[i], out nrm[i]) & Hit(rowB[i], dir, out pb[i], out _);
            for (int i = 0; i < n - 1; i++)
            {
                if (!ok[i] || !ok[i + 1]) continue;
                int s = verts.Count;
                verts.Add(pa[i]); verts.Add(pb[i]); verts.Add(pa[i + 1]); verts.Add(pb[i + 1]);
                var face = Vector3.Cross(pb[i] - pa[i], pa[i + 1] - pa[i]);
                if (Vector3.Dot(face, nrm[i]) >= 0f) tris.AddRange(new[] { s, s + 1, s + 2, s + 2, s + 1, s + 3 });
                else tris.AddRange(new[] { s, s + 2, s + 1, s + 2, s + 3, s + 1 });
            }
        }

        delegate Vector3 Along(float t, float across);

        static void Band(List<Vector3> v, List<int> t, int steps, Vector3 dir, Along at)
        {
            var a = new Vector3[steps + 1]; var b = new Vector3[steps + 1];
            for (int i = 0; i <= steps; i++) { float f = i / (float)steps; a[i] = at(f, -1f); b[i] = at(f, 1f); }
            Strip(v, t, a, b, dir);
        }

        static Mesh Finish(string name, List<Vector3> v, List<int> t)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static void BuildStrips()
        {
            var hv = new List<Vector3>(); var ht = new List<int>();   // headlights
            var tv = new List<Vector3>(); var tt = new List<int>();   // tail light bar
            var dv = new List<Vector3>(); var dt = new List<int>();   // dark trim
            var cv = new List<Vector3>(); var ct = new List<int>();   // chrome
            var back = Vector3.back; var fwd = Vector3.forward;
            foreach (float sx in new[] { -1f, 1f })
            {
                // Wide, sharp headlights either side of the grille, a little lower at the inner end.
                Band(hv, ht, 14, back, (f, a) => new Vector3(sx * Mathf.Lerp(0.43f, 0.80f, f), 0.655f + 0.022f * f + a * (0.020f + 0.012f * f), 3f));
                // Big side intakes in the bumper, and a sharp lower lip.
                Band(dv, dt, 10, back, (f, a) => new Vector3(sx * Mathf.Lerp(0.50f, 0.80f, f), 0.355f + 0.02f * f + a * (0.065f - 0.02f * f), 3f));
                // Rear lights: one each side, wrapping round onto the flanks.
                Band(tv, tt, 14, fwd, (f, a) => new Vector3(sx * Mathf.Lerp(0.40f, 0.84f, f), 0.865f + a * (0.028f + 0.008f * f), -3f));
                // Side: door gaps, flush handles, a dark sill between the wheels.
                var inward = new Vector3(-sx, 0, 0);
                foreach (float gz in new[] { 0.70f, -0.32f })
                    Band(dv, dt, 8, inward, (f, a) => new Vector3(sx * 2.5f, Mathf.Lerp(0.38f, 0.885f, f), gz + a * 0.0035f));
                Band(dv, dt, 4, inward, (f, a) => new Vector3(sx * 2.5f, Mathf.Lerp(0.80f, 0.89f, f), -1.26f + a * 0.0035f));
                foreach (float hz in new[] { 0.28f, -0.74f })
                    Band(cv, ct, 4, inward, (f, a) => new Vector3(sx * 2.5f, 0.825f + a * 0.012f, hz - 0.17f * f));
                Band(dv, dt, 24, inward, (f, a) => new Vector3(sx * 2.5f, 0.285f + a * 0.045f, Mathf.Lerp(1.15f, -0.92f, f)));
                // Chrome strip along the lower doors.
                Band(cv, ct, 24, inward, (f, a) => new Vector3(sx * 2.5f, 0.345f + a * 0.007f, Mathf.Lerp(1.12f, -0.90f, f)));
            }
            // Front: a large gloss-black grille in a chrome frame, with vertical chrome slats.
            Band(dv, dt, 16, back, (f, a) => new Vector3(Mathf.Lerp(-0.36f, 0.36f, f), 0.53f + a * 0.115f, 3f));
            Band(cv, ct, 16, back, (f, a) => new Vector3(Mathf.Lerp(-0.37f, 0.37f, f), 0.650f + a * 0.007f, 3f));
            Band(cv, ct, 16, back, (f, a) => new Vector3(Mathf.Lerp(-0.37f, 0.37f, f), 0.410f + a * 0.007f, 3f));
            foreach (float gx in new[] { -0.37f, 0.37f })
                Band(cv, ct, 6, back, (f, a) => new Vector3(gx + a * 0.007f, Mathf.Lerp(0.41f, 0.65f, f), 3f));
            for (int i = 0; i < 11; i++)
            {
                float gx = Mathf.Lerp(-0.30f, 0.30f, i / 10f);
                Band(cv, ct, 4, back, (f, a) => new Vector3(gx + a * 0.005f, Mathf.Lerp(0.43f, 0.63f, f), 2.99f));
            }
            Band(dv, dt, 16, back, (f, a) => new Vector3(Mathf.Lerp(-0.42f, 0.42f, f), 0.31f + a * 0.035f, 3f)); // lower intake
            // Rear: a chrome line joins the lights across the boot; a diffuser with room for four tailpipes.
            Band(cv, ct, 16, fwd, (f, a) => new Vector3(Mathf.Lerp(-0.40f, 0.40f, f), 0.865f + a * 0.006f, -3f));
            Band(dv, dt, 16, fwd, (f, a) => new Vector3(Mathf.Lerp(-0.72f, 0.72f, f), 0.36f + a * 0.06f, -3f));
            stripMeshes = new[] { Finish("Headlights", hv, ht), Finish("Tail lights", tv, tt), Finish("Trim", dv, dt), Finish("Chrome", cv, ct) };
        }

        static void Lathe(List<Vector3> verts, List<int> tris, Vector2[] profile, int seg)
        {
            int start = verts.Count;
            for (int k = 0; k <= seg; k++)
            {
                float a = 2 * Mathf.PI * k / seg;
                foreach (var p in profile) verts.Add(new Vector3(p.y, Mathf.Cos(a) * p.x, Mathf.Sin(a) * p.x));
                if (k == 0) continue;
                int n = profile.Length, b0 = start + (k - 1) * n, b1 = start + k * n;
                for (int i = 0; i < n - 1; i++) tris.AddRange(new[] { b0 + i, b1 + i, b0 + i + 1, b0 + i + 1, b1 + i, b1 + i + 1 });
            }
        }

        static void BuildWheels()
        {
            var v = new List<Vector3>(); var t = new List<int>();
            Lathe(v, t, new[] {
                new Vector2(0.26f, 0.105f), new Vector2(0.318f, 0.117f), new Vector2(0.343f, 0.106f), new Vector2(0.353f, 0.078f),
                new Vector2(0.356f, 0f), new Vector2(0.353f, -0.078f), new Vector2(0.343f, -0.106f), new Vector2(0.318f, -0.117f), new Vector2(0.26f, -0.105f) }, 48);
            tyreMesh = Finish("Tyre", v, t);

            // 20-inch style rim: a lipped dish and ten slim twisted spokes round a centre cap.
            v = new List<Vector3>(); t = new List<int>();
            Lathe(v, t, new[] { new Vector2(0.262f, -0.09f), new Vector2(0.262f, 0.09f), new Vector2(0.253f, 0.106f), new Vector2(0.234f, 0.098f),
                                new Vector2(0.22f, 0.045f), new Vector2(0.075f, 0.035f), new Vector2(0.055f, 0.06f), new Vector2(0f, 0.062f) }, 48);
            var parts = new List<CombineInstance> { new CombineInstance { mesh = Finish("Dish", v, t), transform = Matrix4x4.identity } };
            for (int k = 0; k < 10; k++)
            {
                // Five twin spokes: pairs that spread apart towards the rim.
                var rot = Quaternion.Euler((k / 2) * 72f + (k % 2 == 0 ? -6f : 6f), 0, 0);
                parts.Add(new CombineInstance { mesh = Look.Cube, transform = Matrix4x4.TRS(rot * new Vector3(0.078f, 0.145f, 0f), rot * Quaternion.Euler(0, 0, -14f), new Vector3(0.03f, 0.16f, 0.026f)) });
            }
            rimMesh = new Mesh { name = "Rim" };
            rimMesh.CombineMeshes(parts.ToArray(), true, true);
            rimMesh.RecalculateBounds();

            // Dark liner inside each wheel arch, so no paint shows round the tyre.
            v = new List<Vector3>(); t = new List<int>();
            const int SEG = 24;
            float r0 = ARCH_R - 0.004f, x0 = 0.50f * W, x1 = 1.04f * W;
            for (int k = 0; k <= SEG; k++)
            {
                float a = Mathf.PI * k / SEG;
                var p = new Vector3(0, Mathf.Sin(a) * r0, Mathf.Cos(a) * r0);
                v.Add(new Vector3(x0, p.y, p.z)); v.Add(new Vector3(x1, p.y, p.z));
                if (k == 0) continue;
                int s = v.Count - 4;
                t.AddRange(new[] { s, s + 1, s + 2, s + 2, s + 1, s + 3 });
            }
            linerMesh = Finish("Arch liner", v, t);
            // Faces must point at the wheel (towards the axis); flip if they point away.
            var n = linerMesh.normals;
            if (n.Length > 0 && Vector3.Dot(n[SEG], new Vector3(0, -v[SEG].y, -v[SEG].z)) < 0f)
            {
                for (int i = 0; i < t.Count; i += 3) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
                linerMesh = Finish("Arch liner", v, t);
            }
        }

        public static GameObject Build(string name, Color paint, bool viz, out List<Renderer> brakeLights)
        {
            brakeLights = new List<Renderer>();
            if (bodyMesh == null) { bodyMesh = BuildBody(); glassMesh = BuildGlass(); BuildStrips(); BuildWheels(); }
            var root = new GameObject(name);
            Material body, glass, black, tyre, rim, head, tail, chrome, caliper;
            if (viz)
            {
                body = Look.Get(paint.r > 0.9f ? "VizEgo" : "VizCar");
                glass = black = tyre = rim = chrome = caliper = Look.Get("VizGround"); head = tail = body;
            }
            else
            {
                body = ClearCoat(paint);
                glass = Look.Get("Glass"); black = Look.Get("Gloss black"); tyre = Look.Get("Tyre"); rim = Look.Get("Rim");
                head = Look.Get("Headlight"); tail = Look.Get("Taillight"); chrome = Look.Get("Chrome");
                caliper = Look.Get(name == "Ego" ? "Caliper" : "Gloss black"); // red calipers on every car looked fake
            }
            Look.Part(root, bodyMesh, body, Vector3.zero, Vector3.one);
            var g = Look.Part(root, glassMesh, glass, Vector3.zero, Vector3.one);
            g.GetComponent<MeshRenderer>().sharedMaterials = new[] { glass, body, black, chrome };
            if (!viz)
            {
                Look.Part(root, stripMeshes[0], head, Vector3.zero, Vector3.one).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                var tailGo = Look.Part(root, stripMeshes[1], tail, Vector3.zero, Vector3.one);
                tailGo.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                brakeLights.Add(tailGo.GetComponent<Renderer>());
                Look.Part(root, stripMeshes[2], black, Vector3.zero, Vector3.one).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                Look.Part(root, stripMeshes[3], chrome, Vector3.zero, Vector3.one).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }

            foreach (float sx in new[] { -1f, 1f })
            {
                foreach (float az in new[] { FRONT_AXLE, REAR_AXLE })
                {
                    if (!viz)
                    {
                        var liner = Look.Part(root, linerMesh, tyre, new Vector3(0, WHEEL_R + 0.02f, az), new Vector3(sx, 1, 1));
                        liner.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                    }
                    var wheel = new GameObject("Wheel");
                    wheel.transform.SetParent(root.transform, false);
                    wheel.transform.localPosition = new Vector3(sx * TRACK, WHEEL_R, az);
                    wheel.transform.localRotation = Quaternion.Euler(0, sx > 0 ? 0 : 180, 0); // rim faces outwards
                    Look.Part(wheel, tyreMesh, tyre, Vector3.zero, Vector3.one);
                    Look.Part(wheel, rimMesh, rim, Vector3.zero, Vector3.one);
                    Look.Part(wheel, Look.Cube, caliper, new Vector3(0.025f, 0.13f, -0.08f), new Vector3(0.055f, 0.11f, 0.17f)).transform.localRotation = Quaternion.Euler(-28, 0, 0);
                }
                // Mirror: a small body-coloured pod on a black arm, at the foot of the A-pillar.
                if (!Hit(new Vector3(sx * 2.5f, 0.86f, 0.40f), new Vector3(-sx, 0, 0), out var foot, out _)) continue;
                Look.Part(root, Look.Cube, black, foot + new Vector3(sx * 0.03f, 0.07f, 0f), new Vector3(0.08f, 0.02f, 0.05f));
                var pod = Look.Part(root, Look.Sphere, body, foot + new Vector3(sx * 0.10f, 0.10f, -0.01f), new Vector3(0.11f, 0.085f, 0.17f));
                pod.transform.localRotation = Quaternion.Euler(0, sx * 12f, 0);
            }
            if (!viz)
            {
                // Four tailpipes in the diffuser.
                foreach (float px in new[] { -0.62f, -0.48f, 0.48f, 0.62f })
                    if (Hit(new Vector3(px, 0.36f, -3f), Vector3.forward, out var pipe, out _))
                    {
                        var tip = Look.Part(root, Look.Cylinder, chrome, pipe + new Vector3(0, 0, 0.02f), new Vector3(0.085f, 0.04f, 0.06f));
                        tip.transform.localRotation = Quaternion.Euler(90, 0, 0);
                        var hole = Look.Part(root, Look.Cylinder, black, pipe + new Vector3(0, 0, -0.005f), new Vector3(0.068f, 0.04f, 0.046f));
                        hole.transform.localRotation = Quaternion.Euler(90, 0, 0);
                    }
                if (name != "Ego") ContactShadow(root);
                foreach (var t in root.GetComponentsInChildren<Transform>()) t.gameObject.layer = LAYER;
            }
            return root;
        }

        static Material contactMat;
        /// <summary>A soft dark patch on the road under a car. In shade there is no sun shadow, and the thin
        /// ambient occlusion alone left the cars floating.</summary>
        public static GameObject ContactShadow(GameObject car)
        {
            if (contactMat == null)
            {
                const int W = 32, L = 64;
                var tex = new Texture2D(W, L, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Contact shadow" };
                var px = new Color32[W * L];
                for (int j = 0; j < L; j++)
                    for (int i = 0; i < W; i++)
                    {
                        // Distance outside a rounded rectangle, faded over the outer part.
                        float u = Mathf.Abs((i + 0.5f) / W * 2f - 1f), v = Mathf.Abs((j + 0.5f) / L * 2f - 1f);
                        float du = Mathf.Max(0f, u - 0.55f) / 0.45f, dv = Mathf.Max(0f, v - 0.78f) / 0.22f;
                        float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Sqrt(du * du + dv * dv));
                        px[j * W + i] = new Color32(0, 0, 0, (byte)(a * 255f));
                    }
                tex.SetPixels32(px); tex.Apply();
                contactMat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Contact shadow" };
                contactMat.SetFloat("_Surface", 1f); contactMat.SetFloat("_Blend", 0f);
                contactMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                contactMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                contactMat.SetFloat("_ZWrite", 0f);
                contactMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                contactMat.SetTexture("_BaseMap", tex);
                contactMat.SetColor("_BaseColor", new Color(0f, 0f, 0f, 0.9f));
                contactMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 100;
            }
            var go = new GameObject("Contact shadow", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(car.transform, false);
            go.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(2.0f, 4.6f, 1f); // inside the wheels, where the car sits
            go.GetComponent<MeshFilter>().sharedMesh = Look.Quad;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = contactMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        // ------------------------------------------------------------ a downloaded, detailed car model

        /// <summary>Builds a car from a detailed model (scaled to real size, centred, facing +Z), giving
        /// each part a proper material by the name the modeller used. Returns the tail-light renderers.</summary>
        /// <summary>Car paint: a metallic base under a glossy clear coat, so it mirrors the sky like the E63.
        /// Pure white paint is never quite 1: it read as flat plastic.</summary>
        public static Material ClearCoat(Color paint)
        {
            float top = Mathf.Max(paint.r, Mathf.Max(paint.g, paint.b));
            if (top > 0.78f) paint *= 0.78f / top;
            // Dark paint showed one flat grey in shade: glossier and less metallic, so the clear coat mirrors
            // the sky and the walls instead of darkening with the base colour.
            bool dark = top < 0.3f;
            // The base layer rougher (the clear coat still gives the sharp reflections): at 0.78-0.88 a car's back
            // facing our headlights turned into one burnt-out slab of its own colour at night.
            float smooth = dark ? 0.6f : Silver(paint) ? 0.5f : 0.52f, metal = dark ? 0.2f : top > 0.7f ? 0.08f : Silver(paint) ? 0.6f : 0.45f; // white: solid paint (PaintMetal)
            var body = Look.Solid("Paint", paint, smooth, metal);
            var complex = Shader.Find("Universal Render Pipeline/Complex Lit");
            if (complex != null)
            {
                body.shader = complex;
                body.SetColor("_BaseColor", paint); body.SetFloat("_Smoothness", smooth); body.SetFloat("_Metallic", metal);
                body.SetFloat("_ClearCoat", 1f); body.EnableKeyword("_CLEARCOAT");
                body.SetFloat("_ClearCoatMask", 1f); body.SetFloat("_ClearCoatSmoothness", dark ? 0.97f : 0.95f);
            }
            return body;
        }

        /// <summary>The silhouettes made from the one body: saloon, short hatchback, and a crossover (not used:
        /// it still read as a raised saloon).
        /// Stretching the saloon 1.24 times upwards made a balloon, not an SUV; the crossover is only a little
        /// taller, sits higher off the ground on bigger wheels.</summary>
        public static readonly Vector3[] Silhouettes = { Vector3.one, new Vector3(0.98f, 1.00f, 0.92f), new Vector3(1.04f, 1.10f, 1.05f) };
        static readonly float[] Lift = { 0f, 0f, 0.11f };
        static readonly float[] WheelSize = { 1f, 0.94f, 1.10f };

        /// <summary>Gives a built car one of the silhouettes, keeping its wheels round (an uneven scale made them
        /// ovals) and on the ground, and lifting the body clear of them by the silhouette's ride height.</summary>
        public static void Shape(GameObject car, int kind)
        {
            var scale = Silhouettes[kind];
            car.transform.localScale = scale;
            if (kind == 0) return;
            float c = WheelSize[kind], lift = Lift[kind];
            foreach (Transform t in car.transform)
            {
                var p = t.localPosition;
                if (t.name == "Wheel")
                {
                    t.localScale = new Vector3(c / scale.x, c / scale.y, c / scale.z);
                    p.y = WHEEL_R * c / scale.y;
                }
                else p.y += lift / scale.y;
                t.localPosition = p;
            }
        }

        /// <summary>How metallic a paint is: white is mostly a solid paint (metallic white read as silver, so
        /// every car looked silver), the rest metallic.</summary>
        // The detailed model's normals ripple: a smooth metallic base mirrored them as liquid chrome (first seen on
        // silver, then on blue). So every metallic paint has a rough base and a thin coat; white is solid paint
        // and keeps its gloss; black is mostly coat, a little thinner.
        static bool White(Color c) => c.grayscale > 0.7f;
        static bool Black(Color c) => Mathf.Max(c.r, Mathf.Max(c.g, c.b)) < 0.15f;
        public static float PaintMetal(Color paint) => White(paint) || Look.Taxi(paint) ? 0.08f : Black(paint) ? 0.3f : 0.5f; // taxi yellow is a flat solid paint

        /// <summary>Silver and mid grey: metallic flake paint. Smooth metal on top made it a liquid mirror,
        /// so its base is rough (scattered flake glints) and the gloss comes from the clear coat alone.</summary>
        public static bool Silver(Color c)
        {
            Color.RGBToHSV(c, out _, out float s, out float v);
            return s < 0.12f && c.grayscale > 0.3f && c.grayscale <= 0.7f && v > 0.3f;
        }

        public static float PaintSmooth(Color paint, float gloss) => White(paint) ? gloss : Look.Taxi(paint) ? gloss - 0.12f : Silver(paint) ? 0.3f : 0.4f; // a taxi's paint is dulled by hundreds of kilometres a day // silver shows the ripples most
        public static float CoatSmooth(Color paint) => White(paint) ? 0.96f : Look.Taxi(paint) ? 0.84f : Black(paint) ? 0.86f : 0.72f;
        /// <summary>A thinner coat on silver: at full strength the doors seen side-on mirrored the street in
        /// rippling bands, like liquid chrome.</summary>
        public static float CoatMask(Color paint) => White(paint) ? 1f : Look.Taxi(paint) ? 0.7f : Black(paint) ? 0.6f : 0.35f;

        /// <summary>Gives a detailed car's own paint material another colour.</summary>
        public static void Repaint(Material body, Color paint)
        {
            body.SetColor("_BaseColor", paint);
            body.SetFloat("_Metallic", PaintMetal(paint));
            body.SetFloat("_Smoothness", PaintSmooth(paint, 0.52f));
            if (body.HasProperty("_ClearCoatSmoothness")) body.SetFloat("_ClearCoatSmoothness", CoatSmooth(paint));
            if (body.HasProperty("_ClearCoatMask")) body.SetFloat("_ClearCoatMask", CoatMask(paint));
        }

        public static GameObject FromModel(GameObject model, float scale, Color paint, out List<Renderer> brakeLights, string name = "Ego", string plate = "EsmerSugar")
        {
            brakeLights = new List<Renderer>();
            var root = new GameObject(name);
            var inst = Object.Instantiate(model, root.transform);
            inst.name = model.name;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one * scale;
            inst.transform.localPosition = Vector3.zero;
            Bounds b = default; bool first = true;
            foreach (var r in inst.GetComponentsInChildren<Renderer>())
                if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
            inst.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
            TurnPanelsOut(inst, root.transform.position + Vector3.up * (b.size.y * 0.45f));

            // Metallic base under a clear coat, as on a real car: the coat gives the sharp reflections.
            float baseSmooth = name == "Ego" ? 0.72f : 0.52f; // traffic: see ClearCoat
            var body = Look.Solid("Paint", paint, baseSmooth, PaintMetal(paint));
            var complex = Shader.Find("Universal Render Pipeline/Complex Lit");
            if (complex != null)
            {
                body.shader = complex;
                body.SetColor("_BaseColor", paint); body.SetFloat("_Smoothness", PaintSmooth(paint, baseSmooth)); body.SetFloat("_Metallic", PaintMetal(paint));
                body.SetFloat("_ClearCoat", 1f); body.EnableKeyword("_CLEARCOAT");
                body.SetFloat("_ClearCoatMask", CoatMask(paint)); body.SetFloat("_ClearCoatSmoothness", CoatSmooth(paint));
            }
            var map = new Dictionary<string, Material>
            {
                { "carcolour", body },
                { "chrome", Look.Get("Chrome") },
                { "mirror", Look.Get("Chrome") },
                { "glass", Tinted("Window glass", new Color(0.015f, 0.02f, 0.025f, 0.72f)) },
                { "fronthdglass", Tinted("Lamp glass", new Color(0.9f, 0.92f, 0.95f, 0.12f)) },
                { "led", Look.Get("Headlight") },
                { "backlightred", Look.Get("Taillight") },
                { "backlight", Look.Get("Taillight") },
                { "backrhlight", Tinted("Tail lens", new Color(0.45f, 0.02f, 0.02f, 0.45f)) },
                { "backwhitelight", Look.Solid("Reverse lamp", new Color(0.55f, 0.55f, 0.56f), 0.92f) },
                { "tire", Look.Get("Tyre") },
                { "rim", Look.Solid("Wheel", new Color(0.13f, 0.135f, 0.14f), 0.72f, 0.9f) },
                { "brake", Look.Get(name == "Ego" ? "Caliper" : "Gloss black") }, // red calipers on every car looked fake
                { "brakedisk", Look.Solid("Brake disc", new Color(0.32f, 0.32f, 0.33f), 0.55f, 0.9f) },
                { "gray", Look.Solid("Dark grey", new Color(0.07f, 0.07f, 0.075f), 0.55f) },
            };
            var plastic = Look.Solid("Black plastic", new Color(0.018f, 0.018f, 0.02f), 0.62f);
            var tail = Look.Get("Taillight");
            var keys = new Dictionary<Renderer, string>();
            foreach (var r in inst.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                bool lamp = false;
                keys[r] = "";
                for (int i = 0; i < mats.Length; i++)
                {
                    string key = mats[i] == null ? "" : mats[i].name.Replace(" ", "").Replace("_", "").Replace("(Instance)", "").ToLowerInvariant();
                    keys[r] += key + ";";
                    mats[i] = map.TryGetValue(key, out var m) ? m : plastic;
                    if (mats[i] == tail) lamp = true;
                }
                r.sharedMaterials = mats;
                if (lamp) brakeLights.Add(r);
                // A few thin parts are single surfaces seen from both sides.
                foreach (var mm in mats) mm.SetFloat("_Cull", 0f);
                // The detailed parts cast no shadows: a light stand-in body does that (below), which
                // keeps the shadow pass from drawing millions of triangles again.
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            Look.Get("BrakeOn").SetFloat("_Cull", 0f); // swapped in for the tail lights when braking
            RigWheels(root, keys);
            AddContactShadow(root, b.size.z * 1.06f, b.size.x * 1.08f);
            if (bodyMesh == null) { bodyMesh = BuildBody(); glassMesh = BuildGlass(); BuildStrips(); BuildWheels(); }
            foreach (var m in new[] { bodyMesh, glassMesh })
            {
                var shade = Look.Part(root, m, body, Vector3.zero, new Vector3(0.98f, 0.98f, 1f));
                shade.name = "Shadow caster";
                shade.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                shade.GetComponent<Renderer>().sharedMaterials = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Repeat(body, m.subMeshCount));
            }
            AddPlates(root, inst, plate);
            foreach (var t in root.GetComponentsInChildren<Transform>()) t.gameObject.layer = LAYER;
            return root;
        }

        /// <summary>Puts a number plate over each plate-sized blank on the model (EU size, 52 x 11 cm),
        /// white with a blue "TR" band and black lettering.</summary>
        static void AddPlates(GameObject root, GameObject car, string text)
        {
            Renderer front = null, back = null;
            foreach (var r in car.GetComponentsInChildren<Renderer>())
            {
                var sz = r.bounds.size; var c = r.bounds.center;
                bool plate = sz.x > 0.42f && sz.x < 0.62f && sz.y > 0.08f && sz.y < 0.16f && sz.z < 0.12f && Mathf.Abs(c.x) < 0.05f;
                if (!plate) continue;
                if (c.z < 0f && (back == null || c.z < back.bounds.center.z)) back = r;
                if (c.z > 0f && (front == null || c.z > front.bounds.center.z)) front = r;
            }
            if (back != null) Plate(root, text, new Vector3(0f, back.bounds.center.y, back.bounds.min.z - 0.006f), 180f);
            if (front != null) Plate(root, text, new Vector3(0f, front.bounds.center.y, front.bounds.max.z + 0.006f), 0f);
            if (back == null) Debug.LogWarning("OctoDrive: no plate blank found on the car model");
        }

        static Font plateFont;
        static readonly Dictionary<string, Material> plateMats = new Dictionary<string, Material>();
        public static void ForgetPlates() { plateMats.Clear(); PlateMaterial = null; }

        /// <summary>The number plates' material; its glow (the plate lamp) is turned on with the headlights.</summary>
        public static Material PlateMaterial;

        static void Plate(GameObject root, string text, Vector3 at, float yaw)
        {
            var plate = new GameObject("Plate");
            plate.transform.SetParent(root.transform, false);
            plate.transform.localPosition = at;
            plate.transform.localRotation = Quaternion.Euler(0f, yaw, 0f); // +Z of the plate points out of the car
            if (!plateMats.TryGetValue(text, out var mat))
            {
                // The plate is drawn once into a texture: one lit, depth-tested quad, so it takes light and
                // shadow like the car and can never show through the body. One material per plate text.
                var tex = PlateTexture(text);
                mat = Look.Solid("Number plate", Color.white, 0.45f);
                tex.mipMapBias = -0.8f; // stays legible when small
                mat.SetTexture("_BaseMap", tex);
                mat.EnableKeyword("_EMISSION");
                mat.SetTexture("_EmissionMap", tex);
                mat.SetColor("_EmissionColor", Color.black);
                plateMats[text] = mat;
                if (PlateMaterial == null) PlateMaterial = mat; // the ego's (built first), lit with its headlights
            }
            // Quads face -Z, so turn it round to face out.
            var board = Look.Part(plate, Look.Quad, mat, Vector3.zero, new Vector3(0.52f, 0.11f, 1f));
            board.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            board.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>The ego's own plate is Azerbaijan-style (the flag and AZ at the left); every other car has a
        /// Turkish one: a blue band with TR at the left, "34 ABC 123" in black (critic, round 59).</summary>
        public const string EgoPlate = "EsmerSugar";
        static Texture2D PlateTexture(string text)
        {
            var ink = new Color(0.04f, 0.04f, 0.05f);
            bool az = text == EgoPlate;
            return Labels.Render("Number plate", 0.52f, 0.11f, 2048, ink, s =>
            {
                s.Rect(0f, 0f, 0.508f, 0.098f, new Color(0.95f, 0.95f, 0.93f));
                if (az)
                {
                    s.Rect(-0.226f, 0.016f, 0.046f, 0.023f, Color.white, AzerbaijanFlag());
                    s.Text("AZ", -0.226f, -0.022f, 0.019f, ink);
                }
                else
                {
                    s.Rect(-0.231f, 0f, 0.046f, 0.098f, new Color(0.0f, 0.22f, 0.62f));
                    s.Text("TR", -0.231f, -0.027f, 0.02f, Color.white);
                }
                s.Text(text, 0.022f, -0.002f, az ? 0.047f : 0.055f, ink);
            });
        }

        static Texture2D blobTex;

        /// <summary>A soft dark patch on the road under the car: the contact shadow sky light makes.</summary>
        static void AddContactShadow(GameObject root, float length, float width)
        {
            if (blobTex == null)
            {
                const int BW = 64, BH = 128;
                blobTex = new Texture2D(BW, BH, TextureFormat.RGBA32, true) { name = "Contact shadow", wrapMode = TextureWrapMode.Clamp };
                var px = new Color[BW * BH];
                for (int y = 0; y < BH; y++)
                    for (int x = 0; x < BW; x++)
                    {
                        // Distance outside a rounded rectangle, in units of the fade width.
                        float u = Mathf.Abs((x + 0.5f) / BW * 2f - 1f), v = Mathf.Abs((y + 0.5f) / BH * 2f - 1f);
                        float dx = Mathf.Max(0f, u - 0.62f) / 0.38f, dy = Mathf.Max(0f, v - 0.80f) / 0.20f;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = 1f - Mathf.SmoothStep(0f, 1f, d);
                        px[y * BW + x] = new Color(0f, 0f, 0f, a * a * 0.9f); // darker under the car: it floated in shade (critic, round 52)
                    }
                blobTex.SetPixels(px); blobTex.Apply(true);
            }
            var m = Tinted("Contact shadow", Color.white);
            m.SetTexture("_BaseMap", blobTex);
            m.SetFloat("_Smoothness", 0f);
            var q = Look.Part(root, Look.Quad, m, new Vector3(0f, 0.012f, 0f), new Vector3(width, length, 1f));
            q.name = "Contact shadow";
            q.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var r = q.GetComponent<Renderer>();
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        }

        static Texture2D azFlag;

        /// <summary>The flag of Azerbaijan: blue, red and green bands, a white crescent and eight-pointed star.</summary>
        static Texture2D AzerbaijanFlag()
        {
            if (azFlag != null) return azFlag;
            const int W2 = 256, H2 = 128;
            var tex = new Texture2D(W2, H2, TextureFormat.RGBA32, true) { name = "Azerbaijan flag", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            Color blue = new Color(0f, 0.71f, 0.89f), red = new Color(0.94f, 0.20f, 0.25f), green = new Color(0.31f, 0.62f, 0.18f);
            var px = new Color[W2 * H2];
            for (int y = 0; y < H2; y++)
                for (int x = 0; x < W2; x++)
                {
                    // u across 0..2, v up 0..1 (flag is 1:2); four samples a pixel for smooth edges.
                    Color sum = Color.clear;
                    for (int s = 0; s < 4; s++)
                    {
                        float u = (x + 0.25f + 0.5f * (s & 1)) / H2, v = (y + 0.25f + 0.5f * (s >> 1)) / H2;
                        Color c = v > 2f / 3f ? blue : v > 1f / 3f ? red : green;
                        float dx = u - 0.95f, dy = v - 0.5f;
                        bool crescent = dx * dx + dy * dy < 0.15f * 0.15f && (u - 0.985f) * (u - 0.985f) + dy * dy > 0.125f * 0.125f;
                        float sx = u - 1.13f, r = Mathf.Sqrt(sx * sx + dy * dy);
                        float a = Mathf.Repeat(Mathf.Atan2(dy, sx) + Mathf.PI / 2, Mathf.PI / 4) / (Mathf.PI / 4); // 0..1 across one point
                        float edge = Mathf.Lerp(0.072f, 0.034f, Mathf.Abs(a - 0.5f) * 2f);
                        if (crescent || r < edge) c = Color.white;
                        sum += c;
                    }
                    px[y * W2 + x] = sum / 4f;
                }
            tex.SetPixels(px); tex.Apply(true);
            return azFlag = tex;
        }

        /// <summary>Gathers each wheel's tyre, rim, disc and nuts under pivots, so they can turn and steer.</summary>
        static void RigWheels(GameObject root, Dictionary<Renderer, string> keys)
        {
            var rig = root.AddComponent<WheelRig>();
            foreach (var kv in keys)
            {
                if (!kv.Value.Contains("tire")) continue;
                var tb = kv.Key.bounds;
                float radius = tb.extents.y;
                var steer = new GameObject("Wheel steer").transform;
                steer.SetParent(root.transform, false);
                steer.position = tb.center;
                var spin = new GameObject("Wheel spin").transform;
                spin.SetParent(steer, false);
                foreach (var other in keys)
                {
                    var ob = other.Key.bounds;
                    var d = ob.center - tb.center;
                    bool near = Mathf.Abs(d.x) < tb.extents.x + 0.03f && new Vector2(d.y, d.z).magnitude < radius * 0.9f;
                    if (!near || ob.size.magnitude > tb.size.magnitude * 1.05f) continue;
                    // Calipers stay still and only steer; everything else turns with the wheel.
                    bool caliper = other.Value.Contains("brake;") && !other.Value.Contains("brakedisk");
                    other.Key.transform.SetParent(caliper ? steer : spin, true);
                }
                rig.Add(steer, spin, radius, tb.center.z > 0f);
            }
        }

        /// <summary>Many panels of the downloaded model face into the car; flip every part whose faces
        /// mostly point inwards, so it is lit from the outside.</summary>
        // One turned-out copy per mesh (null: the mesh is fine as it is), shared by every car built from the
        // model: a copy per car put the model in graphics memory once a traffic car, and the card ran out.
        static readonly Dictionary<Mesh, Mesh> turnedOut = new Dictionary<Mesh, Mesh>();

        static void TurnPanelsOut(GameObject car, Vector3 centre)
        {
            foreach (var mf in car.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                if (turnedOut.TryGetValue(mesh, out var known)) { if (known != null) mf.sharedMesh = known; continue; }
                turnedOut[mesh] = null;
                if (!mesh.isReadable) continue;
                var v = mesh.vertices; var tr = mf.transform;
                long inward = 0, total = 0;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    var t = mesh.GetTriangles(sub);
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 a = tr.TransformPoint(v[t[i]]), bb = tr.TransformPoint(v[t[i + 1]]), c = tr.TransformPoint(v[t[i + 2]]);
                        if (Vector3.Dot(Vector3.Cross(bb - a, c - a), (a + bb + c) / 3 - centre) < 0) inward++;
                        total++;
                    }
                }
                if (total == 0 || inward < total * 0.6f) continue;
                var flipped = Object.Instantiate(mesh);
                flipped.name = mesh.name + " (turned out)";
                for (int sub = 0; sub < flipped.subMeshCount; sub++)
                {
                    var t = flipped.GetTriangles(sub);
                    for (int i = 0; i < t.Length; i += 3) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
                    flipped.SetTriangles(t, sub, false);
                }
                var n = flipped.normals;
                for (int i = 0; i < n.Length; i++) n[i] = -n[i];
                flipped.normals = n;
                var tan = flipped.tangents;
                for (int i = 0; i < tan.Length; i++) tan[i] = new Vector4(-tan[i].x, -tan[i].y, -tan[i].z, tan[i].w);
                if (tan.Length > 0) flipped.tangents = tan;
                flipped.UploadMeshData(false);
                turnedOut[mesh] = flipped;
                mf.sharedMesh = flipped;
            }
        }

        static readonly Dictionary<string, Material> tinted = new Dictionary<string, Material>();

        /// <summary>See-through glass (URP Lit, transparent, alpha blended).</summary>
        static Material Tinted(string name, Color c)
        {
            if (tinted.TryGetValue(name, out var m) && m != null) return m;
            m = Look.Solid(name, c, 0.97f);
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            return tinted[name] = m;
        }
    }
}
