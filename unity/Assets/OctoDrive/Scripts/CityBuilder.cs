// Builds the city from the same layout as the web simulator (src/city.ts): a 6 x 6 grid of
// two-lane roads, blocks of buildings and parks, and a traffic light on every approach.
// Static parts are merged into a few large meshes per material, so the city draws quickly.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static OctoDrive.World;

namespace OctoDrive
{
    public class CityBuilder
    {
        /// <summary>The lamps of one approach, so they can be switched as its light changes.</summary>
        public class SignalLamps
        {
            public int i, j; public Axis axis;
            public Renderer red, yellow, green;
            public Light last = (Light)(-1);
        }

        public readonly List<SignalLamps> signals = new List<SignalLamps>();
        public readonly List<Material> facades = new List<Material>();
        public readonly List<Light2Pos> streetLamps = new List<Light2Pos>();
        /// <summary>Solid footprints (simulator x, z), for crashes.</summary>
        public readonly List<Rect> obstacles = new List<Rect>();
        void Solid(float cx, float cz, float w, float d) => obstacles.Add(new Rect(cx - w / 2, cz - d / 2, w, d));
        public struct Light2Pos { public Vector3 pos; }

        readonly Dictionary<Material, List<CombineInstance>> batches = new Dictionary<Material, List<CombineInstance>>();
        Rng rnd = new Rng(20261208);

        // Models from the Asset Store packs, when they are in the project (set by the editor setup).
        public GameObject[] buildingPrefabs = new GameObject[0];
        public GameObject[] treePrefabs = new GameObject[0];
        readonly Dictionary<GameObject, Bounds> sizes = new Dictionary<GameObject, Bounds>();
        Transform models;
        /// <summary>Materials of the building models that have a night-glow texture.</summary>
        public readonly HashSet<Material> modelGlow = new HashSet<Material>();
        readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();

        Bounds SizeOf(GameObject prefab)
        {
            if (sizes.TryGetValue(prefab, out var b)) return b;
            var go = Object.Instantiate(prefab);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            bool first = true;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer) continue;
                if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
            }
            Object.DestroyImmediate(go);
            return sizes[prefab] = b;
        }

        /// <summary>Puts a model with its footprint centred on (x, z) in simulator coordinates.</summary>
        GameObject Place(GameObject prefab, float x, float z, float yaw, float scale, float y = 0.17f)
        {
            var b = SizeOf(prefab);
            var rot = Quaternion.Euler(0, yaw, 0);
            var centre = new Vector3(b.center.x, 0f, b.center.z) * scale;
            var go = Object.Instantiate(prefab, models);
            go.transform.SetPositionAndRotation(ToUnity(x, y - b.min.y * scale, z) - rot * centre, rot);
            go.transform.localScale = Vector3.one * scale;
            return go;
        }

        /// <summary>Tries to fill a block with one office model; false if none fits.</summary>
        bool PlaceOffice(float cx, float cz)
        {
            if (buildingPrefabs.Length == 0) return false;
            var prefab = buildingPrefabs[Mathf.FloorToInt(rnd.Next() * buildingPrefabs.Length)];
            var size = SizeOf(prefab).size;
            float room = BLOCK - 5f;
            bool turn = rnd.Next() < 0.5f && size.z <= room && size.x <= room;
            float yaw = (turn ? 90f : 0f) + (rnd.Next() < 0.5f ? 180f : 0f);
            float scale = Mathf.Min(1f, room / Mathf.Max(size.x, size.z));
            var go = Place(prefab, cx, cz, yaw, scale);
            // The walls: everything that stands on the ground (awnings and signs higher up overhang the pavement).
            // One box per part that stands on the ground and is taller than a person: low plinths, steps and
            // planters stay passable, and one big box over the whole model no longer reaches out over the pavement.
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var rb = r.bounds;
                if (r is ParticleSystemRenderer || rb.min.y > 1.5f || rb.max.y < 2.2f) continue;
                if (rb.size.x * rb.size.z < 0.05f) continue;
                Solid(-rb.center.x, rb.center.z, rb.size.x, rb.size.z);
            }
            foreach (var copy in UseCopies(go))
                if (copy.HasProperty("_EmissionMap") && copy.GetTexture("_EmissionMap") != null && !copy.name.Contains("interior")) modelGlow.Add(copy);
            return true;
        }

        /// <summary>Points a model at copies of the pack's materials, so changes made here (night glow, leaf
        /// tone) never get written back into the Asset Store files. Returns the copies it made new.</summary>
        List<Material> UseCopies(GameObject go)
        {
            var made = new List<Material>();
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int k = 0; k < mats.Length; k++)
                {
                    var m = mats[k];
                    if (m == null) continue;
                    if (!copies.TryGetValue(m, out var copy))
                    {
                        copy = new Material(m) { name = m.name }; copies[m] = copy; made.Add(copy);
                        // The pack's normal maps at full strength made the plaster in low sun look like
                        // crumpled paper.
                        if (copy.HasProperty("_BumpScale") && copy.GetFloat("_BumpScale") > 0.4f) copy.SetFloat("_BumpScale", 0.35f);
                        // The pack's window glass is a pale blue picture with a mirror finish: flat, bright
                        // toy windows. Real glass is dark and shows what it reflects: a dark blue-green base,
                        // no metal, so the reflections come in at a slant (Fresnel) and the panes stay dark face-on.
                        if (copy.name.ToLowerInvariant().Contains("window") && copy.HasProperty("_BaseColor"))
                        {
                            copy.SetColor("_BaseColor", copy.GetColor("_BaseColor") * new Color(0.16f, 0.19f, 0.20f));
                            if (copy.HasProperty("_Smoothness")) copy.SetFloat("_Smoothness", 0.95f);
                            if (copy.HasProperty("_Metallic")) copy.SetFloat("_Metallic", 0f);
                            // At night some of the offices behind the glass are lit: a blocky mask, warm.
                            if (copy.HasProperty("_EmissionMap") && copy.GetTexture("_EmissionMap") == null)
                            {
                                copy.SetTexture("_EmissionMap", Look.LitOffices());
                                copy.SetColor("_EmissionColor", new Color(1f, 0.80f, 0.56f) * 0.7f);
                                copy.EnableKeyword("_EMISSION");
                            }
                        }
                    }
                    mats[k] = copy;
                }
                r.sharedMaterials = mats;
            }
            return made;
        }
        GameObject root;

        void Add(Mesh mesh, Material mat, Matrix4x4 m)
        {
            if (!batches.TryGetValue(mat, out var list)) batches[mat] = list = new List<CombineInstance>();
            list.Add(new CombineInstance { mesh = mesh, transform = m });
        }

        /// <summary>A box given in simulator coordinates: centre (x, z), base height y0, sizes along x, y, z.</summary>
        void Box(Material mat, float x, float y0, float z, float sx, float sy, float sz, float yaw = 0f)
        {
            Add(Look.Cube, mat, Matrix4x4.TRS(ToUnity(x, y0 + sy / 2, z), Quaternion.Euler(0, yaw, 0), new Vector3(sx, sy, sz)));
        }

        /// <summary>A slab whose top has UVs in metres, so textures keep their size however big it is.</summary>
        void Slab(Material mat, float x, float y0, float z, float sx, float sy, float sz)
        {
            Vector3 c = ToUnity(x, y0 + sy / 2, z);
            float hx = sx / 2, hy = sy / 2, hz = sz / 2;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var n = new List<Vector3>(); var t = new List<int>();
            void Face(Vector3 o, Vector3 a, Vector3 b, Vector3 normal)
            {
                int i = v.Count;
                Vector3[] q = { o - a - b, o + a - b, o + a + b, o - a + b };
                foreach (var p in q) { v.Add(p); var w = c + p; uv.Add(normal.y != 0 ? new Vector2(w.x, w.z) : new Vector2(w.x + w.z, w.y)); n.Add(normal); }
                // Unity draws faces whose corners run clockwise as seen from outside.
                if (Vector3.Dot(Vector3.Cross(a, b), normal) > 0) t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                else t.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }
            Face(new Vector3(0, hy, 0), new Vector3(hx, 0, 0), new Vector3(0, 0, hz), Vector3.up);
            Face(new Vector3(0, 0, -hz), new Vector3(hx, 0, 0), new Vector3(0, hy, 0), Vector3.back);
            Face(new Vector3(0, 0, hz), new Vector3(hx, 0, 0), new Vector3(0, hy, 0), Vector3.forward);
            Face(new Vector3(-hx, 0, 0), new Vector3(0, 0, hz), new Vector3(0, hy, 0), Vector3.left);
            Face(new Vector3(hx, 0, 0), new Vector3(0, 0, hz), new Vector3(0, hy, 0), Vector3.right);
            var mesh = new Mesh();
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetNormals(n); mesh.SetTriangles(t, 0);
            mesh.RecalculateTangents();
            Add(mesh, mat, Matrix4x4.Translate(c));
        }

        /// <summary>A flat painted rectangle on the road.</summary>
        void Paint(Material mat, float x, float z, float sx, float sz, float y = 0.02f)
        {
            Add(Look.Cube, mat, Matrix4x4.TRS(ToUnity(x, y, z), Quaternion.identity, new Vector3(sx, 0.01f, sz)));
        }

        void Line(Material mat, Axis axis, float r, float offset, float a, float b, float width, float y = 0.02f)
        {
            if (axis == Axis.NS) Paint(mat, r + offset, (a + b) / 2, width, b - a, y);
            else Paint(mat, (a + b) / 2, r + offset, b - a, width, y);
        }

        public GameObject Build(Transform parent)
        {
            root = new GameObject("City");
            root.transform.SetParent(parent, false);
            models = new GameObject("Models").transform;
            models.SetParent(root.transform, false);
            float span = CITY + 2 * EXT, mid = CITY / 2;

            var ground = Look.Get("Ground");
            Slab(ground, mid, -0.11f, mid, 3000, 0.1f, 3000);

            // Roads
            var asphalt = Look.Get("Asphalt");
            for (int k = 0; k < N_ROADS; k++)
            {
                Slab(asphalt, RoadPos(k), -0.05f, mid, ROAD_W, 0.06f, span);
                Slab(asphalt, mid, -0.049f, RoadPos(k), span, 0.06f, ROAD_W);
            }

            // Lane markings
            var white = Look.Get("LineWhite");
            var yellow = Look.Get("LineYellow");
            var grime = Look.Get("Grime");
            var dust = new Material(grime) { name = "Gutter dust" };
            dust.SetColor("_BaseColor", new Color(0.50f, 0.45f, 0.37f, 0.6f));
            dust.renderQueue = grime.renderQueue + 1;
            float margin = HALF + 4.5f;
            var segments = new List<Vector2> { new Vector2(-EXT, RoadPos(0) - margin) };
            for (int k = 0; k < N_ROADS - 1; k++) segments.Add(new Vector2(RoadPos(k) + margin, RoadPos(k + 1) - margin));
            segments.Add(new Vector2(RoadPos(N_ROADS - 1) + margin, CITY + EXT));
            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                for (int k = 0; k < N_ROADS; k++)
                {
                    float r = RoadPos(k);
                    foreach (var seg in segments)
                    {
                        float a = seg.x, b = seg.y;
                        Line(white, axis, r, -(HALF - 0.25f), a, b, 0.16f);
                        Line(white, axis, r, HALF - 0.25f, a, b, 0.16f);
                        Line(yellow, axis, r, -0.16f, a, b, 0.12f);
                        Line(yellow, axis, r, 0.16f, a, b, 0.12f);
                        for (float s = a + 1f; s + 3f <= b; s += 9f)
                        {
                            Line(white, axis, r, -3.5f, s, s + 3f, 0.14f);
                            Line(white, axis, r, 3.5f, s, s + 3f, 0.14f);
                        }
                        // Darker where the tyres run, two tracks a lane, and dirt along the gutter: strips
                        // laid over each other, narrower each time, so the edges fade.
                        foreach (float lane in new[] { -5.25f, -1.75f, 1.75f, 5.25f })
                            foreach (float wheel in new[] { -0.8f, 0.8f })
                                foreach (float w in new[] { 0.7f, 0.45f, 0.22f })
                                    Line(grime, axis, r, lane + wheel, a, b, w, 0.03f);
                        foreach (float side in new[] { -1f, 1f })
                            foreach (float w in new[] { 0.5f, 0.3f, 0.15f })
                                Line(grime, axis, r, side * (HALF - w / 2f), a, b, w, 0.03f);
                        // Oil dripped down the middle of each lane, between the tyre tracks, and pale dust and
                        // grit swept into the gutter by the traffic (critic, round 52).
                        foreach (float lane in new[] { -5.25f, -1.75f, 1.75f, 5.25f })
                            foreach (float w in new[] { 0.9f, 0.6f, 0.35f })
                                Line(grime, axis, r, lane, a, b, w, 0.031f);
                        foreach (float side in new[] { -1f, 1f })
                            foreach (float w in new[] { 0.35f, 0.2f })
                                Line(dust, axis, r, side * (HALF - w / 2f), a, b, w, 0.032f);
                        // Patched asphalt here and there: darker, uneven rectangles.
                        foreach (float lane in new[] { -5.25f, -1.75f, 1.75f, 5.25f })
                            for (float p0 = a + 4f + furn.Next() * 14f; p0 < b - 6f; p0 += 15f + furn.Next() * 20f)
                            {
                                if (furn.Next() < 0.45f) continue;
                                // Dug out and filled: a sharp-edged rectangle a shade off the road around it,
                                // with a dark sealed joint round the edge.
                                float len = 2f + furn.Next() * 4f, wid = 1f + furn.Next() * 2f, off = lane + (furn.Next() - 0.5f) * 1f;
                                var fill = furn.Next() < 0.8f ? PatchDark : PatchLight;
                                Line(fill, axis, r, off, p0, p0 + len, wid, 0.008f);
                                // The joint: broken, half to four fifths of each edge in one or two runs, of uneven width.
                                void Run(bool along, float edge, float from, float to)
                                {
                                    float keep = 0.5f + furn.Next() * 0.3f, span = to - from;
                                    int runs = furn.Next() < 0.5f ? 1 : 2;
                                    for (int q = 0; q < runs; q++)
                                    {
                                        float part = span * keep / runs, start = from + q * span / runs + furn.Next() * (span / runs - part);
                                        float jw = 0.035f * (0.6f + furn.Next() * 0.8f);
                                        if (along) Line(Joint, axis, r, edge, start, start + part, jw, 0.009f);
                                        else Line(Joint, axis, r, (start + part / 2f), edge - jw / 2f, edge + jw / 2f, part, 0.009f);
                                    }
                                }
                                Run(true, off - wid / 2f, p0, p0 + len);
                                Run(true, off + wid / 2f, p0, p0 + len);
                                Run(false, p0, off - wid / 2f, off + wid / 2f);
                                Run(false, p0 + len, off - wid / 2f, off + wid / 2f);
                            }
                    }
                }

            // Mid-block zebras (no lights: cars give way), as World.MidZebra lays them out.
            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                for (int k = 0; k < N_ROADS; k++)
                    for (int zs = 0; zs < N_ROADS - 1; zs++)
                    {
                        if (!MidZebra(axis, k, zs)) continue;
                        float r = RoadPos(k), zp = ZebraPos(zs);
                        for (float o = -HALF + 1; o <= HALF - 1 + 1e-4f; o += 1f)
                            if (axis == Axis.NS) Paint(white, r + o, zp, 0.5f, ZEBRA_W); else Paint(white, zp, r + o, ZEBRA_W, 0.5f);
                        // A blue "pedestrian crossing" sign on a post at each end, facing the traffic that comes to it.
                        foreach (int side in new[] { -1, 1 })
                        {
                            // On the right of the traffic driving on that side (right of (dx,dz) is (-dz,dx)), just
                            // before the stripes, facing it.
                            int d = axis == Axis.NS ? -side : side;
                            float across = r + side * (HALF + 0.55f), along = zp - d * (ZEBRA_W / 2f + 0.6f);
                            float px = axis == Axis.NS ? across : along, pz = axis == Axis.NS ? along : across;
                            SignPost(px, pz, axis == Axis.NS ? 0f : d, axis == Axis.NS ? d : 0f, (TrafficSigns.Crossing, 0.6f));
                        }
                    }

            // Crosswalks and stop lines
            float walk = WALK;
            for (int i = 0; i < N_ROADS; i++)
                for (int j = 0; j < N_ROADS; j++)
                {
                    float x = RoadPos(i), z = RoadPos(j);
                    for (float o = -HALF + 1; o <= HALF - 1 + 1e-4f; o += 1f)
                    {
                        Paint(white, x + o, z - walk, 0.5f, 2.8f);
                        Paint(white, x + o, z + walk, 0.5f, 2.8f);
                        Paint(white, x - walk, z + o, 2.8f, 0.5f);
                        Paint(white, x + walk, z + o, 2.8f, 0.5f);
                    }
                    if (Round.At(i, j)) { RoundPaint(white); continue; }
                    // A manhole or two in the junction.
                    int holes = furn.Next() < 0.5f ? 1 : 2;
                    for (int h = 0; h < holes; h++)
                    {
                        float hx = x + (furn.Next() - 0.5f) * (ROAD_W - 3f), hz = z + (furn.Next() - 0.5f) * (ROAD_W - 3f);
                        Add(Look.Cylinder, Manhole, Matrix4x4.TRS(ToUnity(hx, 0.014f, hz), Quaternion.Euler(0f, furn.Next() * 360f, 0f), new Vector3(0.72f, 0.006f, 0.72f)));
                        Add(Look.Cylinder, Look.Get("Grime"), Matrix4x4.TRS(ToUnity(hx, 0.03f, hz), Quaternion.identity, new Vector3(0.95f, 0.004f, 0.95f)));
                    }
                    Paint(white, x - HALF / 2, z - STOP_DIST, HALF - 0.4f, 0.4f);
                    Paint(white, x + HALF / 2, z + STOP_DIST, HALF - 0.4f, 0.4f);
                    Paint(white, x - STOP_DIST, z + HALF / 2, 0.4f, HALF - 0.4f);
                    Paint(white, x + STOP_DIST, z - HALF / 2, 0.4f, HALF - 0.4f);
                }

            BuildRound();
            BuildBlocks(mid);
            BuildOutskirts(span);
            BuildStreetLamps();
            BuildSignals();
            BuildTrafficSigns();
            BuildKiosks();
            BuildSkyline(mid);
            BuildEdge();
            BuildTreeline();

            // Merge everything static into one mesh per material.
            foreach (var pair in batches)
            {
                var mesh = new Mesh { indexFormat = IndexFormat.UInt32, name = pair.Key.name };
                mesh.CombineMeshes(pair.Value.ToArray(), true, true);
                if (pair.Key == white || pair.Key == yellow || pair.Key == grime || pair.Key == dust)
                {
                    // Road paint: UVs flat in world space, 4 m to a tile, for its wear texture.
                    var vs = mesh.vertices; var uv = new Vector2[vs.Length];
                    if (pair.Key == grime || pair.Key == dust)
                    {
                        // Tyre dirt: a 23.7 m tile turned 37 degrees, so its blotches never line up in rows
                        // along the road (at 4 m they repeated like a grid).
                        const float C = 0.7986f, S = 0.6018f;
                        for (int i = 0; i < vs.Length; i++) uv[i] = new Vector2(vs[i].x * C - vs[i].z * S, vs[i].x * S + vs[i].z * C) / 23.7f;
                    }
                    else for (int i = 0; i < vs.Length; i++) uv[i] = new Vector2(vs[i].x, vs[i].z) / 4f;
                    mesh.uv = uv;
                }
                mesh.RecalculateBounds();
                var go = new GameObject("Static " + pair.Key.name);
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = pair.Key;
                bool flat = pair.Key.name.StartsWith("Line") || pair.Key.name.StartsWith("Patch") || pair.Key.name == "Manhole" || pair.Key.name == "Grime" || pair.Key == dust || pair.Key.name == "Asphalt" || pair.Key.name == "Ground";
                mr.shadowCastingMode = flat ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }
            batches.Clear();
            return root;
        }

        void BuildBlocks(float mid)
        {
            var concrete = Look.Get("Concrete");
            var curb = Look.Get("Curb");
            var grass = Look.Get("Grass");
            var roof = Look.Get("Roof");
            for (int f = 0; f < 6; f++) facades.Add(Look.Get("Facade" + f));
            var trees = new List<Vector3>();

            for (int i = 0; i < N_ROADS - 1; i++)
                for (int j = 0; j < N_ROADS - 1; j++)
                {
                    float cx = RoadPos(i) + HALF + BLOCK / 2, cz = RoadPos(j) + HALF + BLOCK / 2;
                    float central = 1f - Mathf.Min(1f, Mathf.Sqrt((cx - mid) * (cx - mid) + (cz - mid) * (cz - mid)) / (CITY * 0.6f));
                    float Height() => 9f + rnd.Next() * 16f + central * rnd.Next() * 60f;

                    float roll = rnd.Next(); // Pavement draws nothing from rnd, so the city stays as it was
                    // Streets of flats are lined with parked cars, as in any Turkish town.
                    Pavement(cx, cz, curb, concrete, roll >= 0.14f && roll < 0.60f && central < 0.7f ? 0.82f : 0.55f);

                    var sites = Schools().FindAll(q => q.i == i && q.j == j);
                    if (sites.Count > 0) SchoolBlock(cx, cz, sites, trees);
                    else if (roll < 0.14f)
                    {
                        // A park, or (drawn from a separate random stream, so the rest of the city stays put)
                        // a surface car park.
                        bool lot = parked.Next() < 0.6f;
                        if (lot) CarPark(cx, cz); else Slab(grass, cx, 0.17f, cz, BLOCK - 8f, 0.04f, BLOCK - 8f);
                        for (int n = 0; n < 16; n++)
                        {
                            var p = new Vector3(cx + (rnd.Next() - 0.5f) * (BLOCK - 14f), 0.2f, cz + (rnd.Next() - 0.5f) * (BLOCK - 14f));
                            if (!lot) trees.Add(p);
                        }
                    }
                    else if (roll < 0.60f && central < 0.7f)
                    {
                        // Apartments, as most Turkish streets are: four blocks of five to eight floors with
                        // gaps between them, shops on the ground floor (about half the city's blocks).
                        foreach (int sx in new[] { -1, 1 })
                            foreach (int sz in new[] { -1, 1 })
                                Apartment(cx + sx * 13.5f, cz + sz * 13.5f, 16.5f + apt.Next() * 3f, 16.5f + apt.Next() * 3f, 5 + Mathf.FloorToInt(apt.Next() * 4f));
                    }
                    else if (roll < 0.82f && PlaceOffice(cx, cz)) { }
                    else if (roll < 0.36f)
                    {
                        float s = 40f + rnd.Next() * 8f;
                        Building(cx, cz, s, s, Height() + 8f, roof);
                    }
                    else if (roll < 0.68f)
                    {
                        float lng = 46f + rnd.Next() * 5f, shrt = 20f + rnd.Next() * 3f;
                        if (rnd.Next() < 0.5f)
                        {
                            Building(cx, cz - 13.5f, lng, shrt, Height(), roof);
                            Building(cx, cz + 13.5f, lng, shrt, Height(), roof);
                            LaneParking(cx, cz, true, 27f - shrt);
                        }
                        else
                        {
                            Building(cx - 13.5f, cz, shrt, lng, Height(), roof);
                            Building(cx + 13.5f, cz, shrt, lng, Height(), roof);
                            LaneParking(cx, cz, false, 27f - shrt);
                        }
                    }
                    else
                    {
                        foreach (int sx in new[] { -1, 1 })
                            foreach (int sz in new[] { -1, 1 })
                                Building(cx + sx * 13.5f, cz + sz * 13.5f, 19f + rnd.Next() * 4f, 19f + rnd.Next() * 4f, Height(), roof);
                    }

                    // Street trees along the kerb, clear of the crossings.
                    for (float t = -BLOCK / 2 + 9f; t <= BLOCK / 2 - 9f; t += 12f)
                    {
                        float e = BLOCK / 2 - 1.6f;
                        StreetTree(trees, cx + t, cz - e, true); StreetTree(trees, cx + t, cz + e, true);
                        StreetTree(trees, cx - e, cz + t, false); StreetTree(trees, cx + e, cz + t, false);
                    }
                    Furniture(trees, cx, cz);
                }
            foreach (var t in trees) { Tree(t.x, t.y, t.z, 0.7f + treeRng.Next() * 0.65f); Solid(t.x, t.z, 0.5f, 0.5f); }
        }

        readonly Rng treeRng = new Rng(4242);
        readonly Rng furn = new Rng(9137);

        Material manhole, bin, binLid, hydrant, parkSign;
        Material Manhole => manhole != null ? manhole : manhole = Look.Solid("Manhole", new Color(0.075f, 0.075f, 0.08f), 0.45f, 0.7f);
        Material patchDark, patchLight, joint;
        // As matte as the asphalt round them: at 0.3-0.4 the low sunset sun glanced off them as yellow slabs.
        Material PatchDark => patchDark != null ? patchDark : patchDark = Patch("Patch dark", 0.92f, 0.08f); // at 0.72 one read as a hole in the road (critic, round 41)
        Material PatchLight => patchLight != null ? patchLight : patchLight = Patch("Patch light", 1.04f, 0.05f); // only a shade lighter: at +12% they read as concrete slabs
        Material Joint => joint != null ? joint : joint = Look.Solid("Patch joint", new Color(0.075f, 0.075f, 0.078f), 0.2f); // a seal a little darker than the road, not a black frame

        Material zebraSign;
        Material ZebraSign
        {
            get
            {
                if (zebraSign != null) return zebraSign;
                var blue = new Color(0.05f, 0.30f, 0.66f);
                var tex = Labels.Render("Zebra sign", 0.62f, 0.62f, 256, blue, st =>
                {
                    st.Rect(0f, 0f, 0.56f, 0.56f, Color.white);
                    st.Rect(0f, 0f, 0.52f, 0.52f, blue);
                    // A white triangle (stacked strips) with a black walking figure on stripes.
                    for (int i = 0; i < 24; i++)
                    {
                        float y = -0.18f + i * 0.0175f, w = 0.46f * (1f - i / 24f);
                        st.Rect(0f, -y, w, 0.019f, Color.white); // drawn upside down: the cube face shows the texture flipped
                    }
                    var ink = new Color(0.05f, 0.05f, 0.06f);
                    for (int i = 0; i < 4; i++) st.Rect(-0.12f + i * 0.08f, 0.165f, 0.045f, 0.02f, ink); // the zebra
                    st.Rect(0.01f, -0.115f, 0.035f, 0.035f, ink);           // head
                    st.Rect(0.0f, -0.045f, 0.03f, 0.09f, ink);              // body
                    st.Rect(-0.03f, 0.035f, 0.022f, 0.08f, ink);          // back leg
                    st.Rect(0.035f, 0.035f, 0.022f, 0.08f, ink);          // front leg
                    st.Rect(0.035f, -0.06f, 0.06f, 0.018f, ink);            // arm
                });
                zebraSign = Look.Solid("Zebra sign", Color.white, 0.4f);
                zebraSign.SetTexture("_BaseMap", tex);
                return zebraSign;
            }
        }

        static Material Patch(string name, float shade, float smooth)
        {
            var m = new Material(Look.Get("Asphalt")) { name = name };
            m.SetColor("_BaseColor", Color.white * shade);
            m.SetFloat("_Smoothness", smooth);
            m.SetTextureScale("_BaseMap", new Vector2(0.5f, 0.5f));
            Weather.RoadCopies.Add(m); // wet in the rain like the rest of the road
            return m;
        }

        /// <summary>Things on the pavement, every 8 to 15 m along each kerb: litter bins, a row of bollards, a
        /// parking sign, now and then a fire hydrant. Clear of the trees; solid for the cars.</summary>
        /// <summary>A block's pavement with parking bays cut into it along the kerb (World.BAYS): kerb stones
        /// along the road and round each bay, asphalt in the bays, and cars parked in about half the spaces.</summary>
        void Pavement(float cx, float cz, Material curb, Material concrete, float fill)
        {
            const float K = 0.15f, D = BAY_D, B = BLOCK;
            float x0 = cx - B / 2, z0 = cz - B / 2;
            var asphalt = Look.Get("Asphalt");
            void Piece(Material m, float a0, float a1, float b0, float b1, float h, bool slab)
            {
                if (a1 - a0 < 0.01f || b1 - b0 < 0.01f) return;
                if (slab) Slab(m, x0 + (a0 + a1) / 2, m == asphalt ? -0.05f : 0f, z0 + (b0 + b1) / 2, a1 - a0, h, b1 - b0);
                else Box(m, x0 + (a0 + a1) / 2, 0f, z0 + (b0 + b1) / 2, a1 - a0, h, b1 - b0);
            }
            int bi = Mathf.RoundToInt((cx - HALF - B / 2) / PITCH), bj = Mathf.RoundToInt((cz - HALF - B / 2) / PITCH);
            // Each side's bays (World.BAYS, fewer beside a mid-block zebra) and the pavement between them.
            var bays = new List<(float, float)>[4]; var open = new List<(float, float)>[4];
            for (int sd = 0; sd < 4; sd++)
            {
                bays[sd] = new List<(float, float)>(); open[sd] = new List<(float, float)>();
                bool zebra = SideZebra(bi, bj, sd);
                float from = 0f;
                for (int k = zebra ? 4 : 0; k < BAYS.Length; k += 2) { bays[sd].Add((BAYS[k], BAYS[k + 1])); open[sd].Add((from, BAYS[k])); from = BAYS[k + 1]; }
                open[sd].Add((from, B));
            }
            Piece(concrete, D, B - D, D, B - D, 0.17f, true);
            // South (0) and north (1) strips run the full side, corners included; west (2) and east (3) between them.
            for (int sd = 0; sd < 4; sd++)
                foreach (var (a, b) in open[sd])
                {
                    if (sd < 2)
                    {
                        float a0 = a == 0f ? K : a, a1 = b == B ? B - K : b;
                        if (sd == 0) { Piece(concrete, a0, a1, K, D, 0.17f, true); Piece(curb, a, b, 0f, K, 0.16f, false); }
                        else { Piece(concrete, a0, a1, B - D, B - K, 0.17f, true); Piece(curb, a, b, B - K, B, 0.16f, false); }
                    }
                    else
                    {
                        float c0 = Mathf.Max(a, D), c1 = Mathf.Min(b, B - D);
                        if (sd == 2) { Piece(concrete, K, D, c0, c1, 0.17f, true); Piece(curb, 0f, K, c0, c1, 0.16f, false); }
                        else { Piece(concrete, B - D, B - K, c0, c1, 0.17f, true); Piece(curb, B - K, B, c0, c1, 0.16f, false); }
                    }
                }
            Piece(curb, 0f, K, K, D, 0.16f, false); Piece(curb, 0f, K, B - D, B - K, 0.16f, false);
            Piece(curb, B - K, B, K, D, 0.16f, false); Piece(curb, B - K, B, B - D, B - K, 0.16f, false);
            for (int side = 0; side < 4; side++)
                foreach (var (a, b) in bays[side])
                {
                    // An asphalt floor, kerb stones on the bay's three pavement sides.
                    switch (side)
                    {
                        case 0: Piece(asphalt, a, b, 0f, D, 0.06f, true); Piece(curb, a, b, D - K, D, 0.16f, false); Piece(curb, a, a + K, 0f, D - K, 0.16f, false); Piece(curb, b - K, b, 0f, D - K, 0.16f, false); break;
                        case 1: Piece(asphalt, a, b, B - D, B, 0.06f, true); Piece(curb, a, b, B - D, B - D + K, 0.16f, false); Piece(curb, a, a + K, B - D + K, B, 0.16f, false); Piece(curb, b - K, b, B - D + K, B, 0.16f, false); break;
                        case 2: Piece(asphalt, 0f, D, a, b, 0.06f, true); Piece(curb, D - K, D, a, b, 0.16f, false); Piece(curb, 0f, D - K, a, a + K, 0.16f, false); Piece(curb, 0f, D - K, b - K, b, 0.16f, false); break;
                        default: Piece(asphalt, B - D, B, a, b, 0.06f, true); Piece(curb, B - D, B - D + K, a, b, 0.16f, false); Piece(curb, B - D + K, B, a, a + K, 0.16f, false); Piece(curb, B - D + K, B, b - K, b, 0.16f, false); break;
                    }
                    // Parked cars, facing the way the traffic beside them goes (it keeps right).
                    for (float t = a + 0.4f + bayRng.Next() * 1.0f; t + 5f <= b - 0.3f; t += 5f + 0.8f + bayRng.Next() * 2.2f)
                    {
                        if (bayRng.Next() > fill) continue;
                        float mid = t + 2.5f, inset = D / 2 - 0.05f;
                        switch (side)
                        {
                            case 0: ParkedCar(x0 + mid, z0 + inset, Mathf.PI / 2, 0f); break;        // north of an EW road: going +x
                            case 1: ParkedCar(x0 + mid, z0 + B - inset, -Mathf.PI / 2, 0f); break;   // south of one: going -x
                            case 2: ParkedCar(x0 + inset, z0 + mid, Mathf.PI, 0f); break;            // east of an NS road: going -z
                            default: ParkedCar(x0 + B - inset, z0 + mid, 0f, 0f); break;           // west of one: going +z
                        }
                    }
                }
        }
        readonly Rng bayRng = new Rng(9907);

        void Furniture(List<Vector3> trees, float cx, float cz)
        {
            if (bin == null)
            {
                bin = Look.Solid("Bin", new Color(0.11f, 0.14f, 0.12f), 0.35f, 0.3f);
                binLid = Look.Solid("Bin lid", new Color(0.05f, 0.05f, 0.055f), 0.4f, 0.5f);
                hydrant = Look.Solid("Hydrant", new Color(0.42f, 0.08f, 0.06f), 0.45f, 0.2f);
                var white = Color.white;
                var tex = Labels.Render("Parking sign", 0.45f, 0.6f, 256, white, st =>
                {
                    st.Rect(0f, 0f, 0.43f, 0.58f, new Color(0.05f, 0.22f, 0.55f));
                    st.Text("P", 0f, 0.0f, 0.36f, white);
                });
                parkSign = Look.Solid("Parking sign", Color.white, 0.4f);
                parkSign.SetTexture("_BaseMap", tex);
            }
            var metal = Look.Get("Metal");
            void Cyl(Material m, float x, float y0, float z, float r, float h) =>
                Add(Look.Cylinder, m, Matrix4x4.TRS(ToUnity(x, y0 + h / 2f, z), Quaternion.identity, new Vector3(2f * r, h / 2f, 2f * r)));
            bool Free(float x, float z)
            {
                if (World.InBay(x, z) || World.InBay(x + 0.4f, z) || World.InBay(x - 0.4f, z) || World.InBay(x, z + 0.4f) || World.InBay(x, z - 0.4f)) return false;
                if (Mathf.Abs(Mathf.Repeat(x, PITCH) - ZEBRA_AT) < 2.5f || Mathf.Abs(Mathf.Repeat(z, PITCH) - ZEBRA_AT) < 2.5f) return false; // a zebra's end
                foreach (var t in trees) if ((t.x - x) * (t.x - x) + (t.z - z) * (t.z - z) < 1.6f * 1.6f) return false;
                return true;
            }
            const float Y = 0.17f;
            for (int side = 0; side < 4; side++)
                for (float t = -BLOCK / 2 + 8f + furn.Next() * 4f; t <= BLOCK / 2 - 8f; t += 8f + furn.Next() * 7f)
                {
                    float kind = furn.Next();
                    float inset = kind < 0.35f ? 0.8f : kind < 0.6f ? 0.35f : kind < 0.85f ? 0.4f : 0.6f;
                    float e = BLOCK / 2 - inset;
                    bool alongX = side < 2;
                    float sign = side % 2 == 0 ? -1f : 1f;
                    float x = alongX ? cx + t : cx + sign * e, z = alongX ? cz + sign * e : cz + t;
                    if (!Free(x, z)) continue;
                    if (kind < 0.35f)
                    {
                        Cyl(bin, x, Y, z, 0.24f, 0.86f); Cyl(binLid, x, Y + 0.86f, z, 0.26f, 0.06f);
                        Solid(x, z, 0.5f, 0.5f);
                    }
                    else if (kind < 0.6f)
                    {
                        if (!Free(alongX ? x - 1.4f : x, alongX ? z : z - 1.4f) || !Free(alongX ? x + 1.4f : x, alongX ? z : z + 1.4f)) continue; // three or none
                        for (int b = -1; b <= 1; b++)
                        {
                            float bx = alongX ? x + b * 1.4f : x, bz = alongX ? z : z + b * 1.4f;
                            Cyl(metal, bx, Y, bz, 0.07f, 0.9f); Cyl(metal, bx, Y + 0.9f, bz, 0.085f, 0.04f);
                            Solid(bx, bz, 0.2f, 0.2f);
                        }
                    }
                    else if (kind < 0.85f)
                    {
                        // No parking sign by a zebra (its zone runs 15 m either way): read with one, a P beside
                        // it said the opposite.
                        Axis ax = alongX ? Axis.EW : Axis.NS;
                        int rd = alongX ? SpanAt(cz) + (sign > 0 ? 1 : 0) : SpanAt(cx) + (sign > 0 ? 1 : 0), sp = alongX ? SpanAt(cx) : SpanAt(cz);
                        if (MidZebra(ax, rd, sp) && Mathf.Abs((alongX ? x : z) - ZebraPos(sp)) < 24f) continue;
                        Cyl(metal, x, Y, z, 0.03f, 2.5f);
                        // The sign faces along the kerb, towards oncoming cars on this side; a grey back.
                        var face = alongX ? Vector3.right * (sign > 0 ? -1f : 1f) : Vector3.forward * (sign > 0 ? 1f : -1f);
                        var at = ToUnity(x, Y + 2.15f, z);
                        Add(Look.Quad, parkSign, Matrix4x4.TRS(at + face * 0.035f, Quaternion.LookRotation(-face), new Vector3(0.45f, 0.6f, 1f)));
                        Add(Look.Quad, metal, Matrix4x4.TRS(at + face * 0.03f, Quaternion.LookRotation(face), new Vector3(0.45f, 0.6f, 1f)));
                        Solid(x, z, 0.15f, 0.15f);
                    }
                    else
                    {
                        Cyl(hydrant, x, Y, z, 0.12f, 0.55f); Cyl(hydrant, x, Y + 0.55f, z, 0.09f, 0.12f);
                        Add(Look.Cylinder, hydrant, Matrix4x4.TRS(ToUnity(x, Y + 0.4f, z), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.09f, 0.2f, 0.09f)));
                        Solid(x, z, 0.35f, 0.35f);
                    }
                }
        }

        // Made-up or plain trade names only: no real brands.
        public static readonly string[] ShopTitles = { "FIRIN", "KAFE 34", "YILDIZ ECZANE", "DENİZ MARKET", "ŞİMŞEK BERBER", "KIRTASİYE", "EV YEMEKLERİ", "LALE ÇİÇEKÇİ", "ANKA OPTİK", "TERZİ", "KÖŞE BÜFE", "KUAFÖR", "MANAV", "KASAP", "BAKLAVA", "ÖZDEMİR TEKSTİL", "DOĞAN ŞARKÜTERİ", "GÜNEŞ ÇAY OCAĞI" };
        static readonly Color[] SignColours =
        {
            new Color(0.10f, 0.28f, 0.16f), new Color(0.30f, 0.17f, 0.10f), new Color(0.12f, 0.12f, 0.14f), new Color(0.45f, 0.08f, 0.07f),
            new Color(0.08f, 0.16f, 0.34f), new Color(0.86f, 0.84f, 0.78f), new Color(0.55f, 0.40f, 0.12f), new Color(0.20f, 0.10f, 0.22f),
        };
        readonly Dictionary<string, Material> shopSigns = new Dictionary<string, Material>();

        /// <summary>A name on each open shop's sign band, where the facade texture had blocks for letters: the
        /// texture's 8 m bays, the fourth of every four shut behind a shutter and left without one.</summary>
        // Names that fit what is behind the glass, by the kinds in Look.ShopKinds.
        static readonly string[][] TitlesByKind =
        {
            new[] { "DENİZ MARKET", "MANAV", "KÖŞE BÜFE", "KASAP", "LALE ÇİÇEKÇİ" },
            new[] { "KAFE 34", "GÜNEŞ ÇAY OCAĞI", "EV YEMEKLERİ", "BAKLAVA" },
            new[] { "ÖZDEMİR TEKSTİL", "TERZİ" },
            new string[0],
            new[] { "YILDIZ ECZANE", "ANKA OPTİK", "KIRTASİYE" },
            new[] { "FIRIN", "DOĞAN ŞARKÜTERİ", "BAKLAVA" },
            new[] { "ŞİMŞEK BERBER", "KUAFÖR" },
            new[] { "ÖZLEM LOKANTASI", "DÖNER SALONU", "PİDECİ" },
            new[] { "TEKNO GSM", "İLETİŞİM" },
            new[] { "EMLAK", "SİGORTA" },
        };

        Material[] awnings; Material shutterBox;
        Material[] Awnings => awnings ??= new[]
        {
            Look.Solid("Awning green", new Color(0.12f, 0.30f, 0.18f), 0.15f), Look.Solid("Awning red", new Color(0.46f, 0.12f, 0.10f), 0.15f),
            Look.Solid("Awning navy", new Color(0.12f, 0.16f, 0.28f), 0.15f), Look.Solid("Awning beige", new Color(0.62f, 0.55f, 0.42f), 0.15f),
            Look.Solid("Awning orange", new Color(0.62f, 0.32f, 0.10f), 0.15f),
        };
        Material ShutterBox => shutterBox ??= Look.Solid("Shutter box", new Color(0.26f, 0.27f, 0.28f), 0.35f, 0.4f);

        void ShopNames(float cx, float cz, float w, float d, float y, int variant)
        {
            float hx = w / 2f, hz = d / 2f;
            var o = ToUnity(cx, y, cz);
            var faces = new[]
            {
                (new Vector3(-hx, 0, -hz), new Vector3(hx, 0, -hz), Vector3.back, w),
                (new Vector3(hx, 0, -hz), new Vector3(hx, 0, hz), Vector3.right, d),
                (new Vector3(hx, 0, hz), new Vector3(-hx, 0, hz), Vector3.forward, w),
                (new Vector3(-hx, 0, hz), new Vector3(-hx, 0, -hz), Vector3.left, d),
            };
            foreach (var (a, b, n, len) in faces)
            {
                int tiles = Mathf.Max(1, Mathf.RoundToInt(len / 32f)), bays = tiles * 4;
                float bay = len / bays;
                for (int k = 0; k < bays; k++)
                {
                    int kind = Look.ShopKinds[variant][k % 4];
                    // Over the window: a fabric awning on two in five, a roller-shutter box on most of the rest.
                    float pick = furn.Next();
                    var over = o + Vector3.Lerp(a, b, (k + 0.36f) / bays) + Vector3.up * -0.66f;
                    var face = Quaternion.LookRotation(n);
                    if (kind != 3 && pick < 0.4f)
                    {
                        var cloth = Awnings[Mathf.FloorToInt(furn.Next() * Awnings.Length) % Awnings.Length];
                        Add(Look.Cube, cloth, Matrix4x4.TRS(over + n * 0.6f + Vector3.up * -0.26f, face * Quaternion.Euler(24f, 0f, 0f), new Vector3(bay * 0.64f, 0.04f, 1.3f)));
                        Add(Look.Cube, cloth, Matrix4x4.TRS(over + n * 1.19f + Vector3.up * -0.65f, face, new Vector3(bay * 0.64f, 0.22f, 0.02f))); // valance
                    }
                    else if (kind == 3 || pick < 0.8f)
                        Add(Look.Cube, ShutterBox, Matrix4x4.TRS(over + n * 0.13f + Vector3.up * -0.05f, face, new Vector3(bay * 0.66f, 0.26f, 0.26f)));
                    if (kind == 3) continue;
                    var choice = TitlesByKind[kind];
                    string title = choice[Mathf.FloorToInt(furn.Next() * choice.Length)];
                    int colour = Mathf.FloorToInt(furn.Next() * SignColours.Length);
                    // Over the whole sign band below the cornice, letters two thirds of its height.
                    var at = o + Vector3.Lerp(a, b, (k + 0.5f) / bays) + n * 0.02f;
                    Add(Look.Quad, ShopSign(title, colour, kind == 2 || kind == 6 || kind == 9), Matrix4x4.TRS(at, Quaternion.LookRotation(-n), new Vector3(bay * 0.88f, 0.5f, 1f)));
                }
            }
        }

        Material ShopSign(string title, int kind, bool closed = false)
        {
            string key = title + kind + (closed ? " shut" : "");
            if (shopSigns.TryGetValue(key, out var m)) return m;
            var bg = SignColours[kind];
            bool pale = bg.grayscale > 0.5f;
            var ink = pale ? new Color(0.10f, 0.12f, 0.16f) : kind % 2 == 0 ? new Color(0.95f, 0.93f, 0.86f) : new Color(0.98f, 0.84f, 0.42f);
            bool bold = kind % 3 != 1;
            // Panels are about 7 m by 0.5 m: letters 0.33 m tall, as wide as the name needs, a margin kept.
            float height = Mathf.Min(0.33f, 6.2f / Mathf.Max(1, title.Length) / 0.62f);
            var tex = Labels.Render("Shop sign " + key, 7f, 0.5f, 1024, bg, st => st.Text(title, 0f, -0.01f, height, ink, bold));
            // Backlit at night: the letters of a dark sign, the whole face of a pale one (its letters stay dark).
            var glow = Labels.Render("Shop sign glow " + key, 7f, 0.5f, 1024, pale ? bg : Color.black, st => st.Text(title, 0f, -0.01f, height, pale ? Color.black : Color.white, bold));
            m = Look.Solid("Shop sign " + key, Color.white, 0.5f);
            m.SetTexture("_BaseMap", tex);
            m.EnableKeyword("_EMISSION");
            m.SetTexture("_EmissionMap", glow);
            // Lit with the windows (the weather scales model glow by the night's window light x 1.3): about 1.6 at
            // night, off by day; a closed shop's sign stays dark (critic, round 63).
            m.SetColor("_EmissionColor", closed ? Color.black : new Color(1f, 0.93f, 0.8f) * 1.4f);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            if (!closed) modelGlow.Add(m);
            return shopSigns[key] = m;
        }

        /// <summary>A street tree near its spot on the kerb: moved up to 1.5 m along it, and one spot in eight
        /// left empty, so they no longer stand like posts at exactly 12 m.</summary>
        void StreetTree(List<Vector3> trees, float x, float z, bool alongX)
        {
            if (treeRng.Next() < 0.12f) return;
            float j = (treeRng.Next() - 0.5f) * 3f;
            // Not under a street lamp: the lamp 1-2 m from the leaves lit the crown neon yellow at night.
            // Lamps stand 12 and 36 m past each crossing's kerb.
            float along = (alongX ? x : z) + j;
            float m = Mathf.Repeat(along, World.PITCH);
            foreach (float lampAt in new[] { World.HALF + 12f, World.HALF + 36f, World.ZEBRA_AT }) // and off the zebras' ends
            {
                float d = m - lampAt;
                // (6.5 m: with the brighter lamps of round 14 the crowns 4.5 m off still shone neon; the critic, round 15.)
                if (Mathf.Abs(d) < 6.5f) j += (d >= 0f ? 6.5f - d : -6.5f - d);
            }
            var at = alongX ? new Vector3(x + j, 0.17f, z) : new Vector3(x, 0.17f, z + j);
            if (World.InBay(at.x, at.z) || World.InBay(at.x + 1.2f, at.z) || World.InBay(at.x - 1.2f, at.z) || World.InBay(at.x, at.z + 1.2f) || World.InBay(at.x, at.z - 1.2f)) return; // a parking bay
            foreach (var k in World.Kiosks()) if (at.x > k.xMin - 1.5f && at.x < k.xMax + 1.5f && at.z > k.yMin - 1.5f && at.z < k.yMax + 1.5f) return; // a corner kiosk
            foreach (var g in World.Schools()) if (Mathf.Abs(at.x - g.gx) < 6f && Mathf.Abs(at.z - g.gz) < 6f) return; // not in front of a school's gate and its name
            trees.Add(at);
        }

        readonly Rng parked = new Rng(7781);
        // What real car parks hold: mostly white, black, silver and grey, a few dark blues, reds and beiges.
        static readonly Color[] ParkedPaints =
        {
            new Color(0.86f, 0.86f, 0.85f), new Color(0.86f, 0.86f, 0.85f), new Color(0.88f, 0.87f, 0.84f),
            new Color(0.05f, 0.05f, 0.06f), new Color(0.06f, 0.06f, 0.07f), new Color(0.05f, 0.05f, 0.05f),
            new Color(0.55f, 0.56f, 0.58f), new Color(0.30f, 0.31f, 0.33f),
            new Color(0.10f, 0.12f, 0.21f), new Color(0.18f, 0.25f, 0.37f), new Color(0.45f, 0.04f, 0.04f),
            new Color(0.55f, 0.50f, 0.42f), new Color(0.14f, 0.22f, 0.18f), new Color(0.26f, 0.17f, 0.11f),
        };
        public readonly List<GameObject> parkedCars = new List<GameObject>();
        static readonly Dictionary<(Material, int), Material> leafShades = new Dictionary<(Material, int), Material>();
        /// <summary>The detailed car model, if there is one: parked cars are it up close, the light body far off.</summary>
        public GameObject detailModel; public float detailScale = 1f;
        static readonly string[] Plates = { "34 KL 208", "06 BT 771", "35 FN 419", "16 AE 552", "34 ZR 903", "07 MS 126" };
        readonly Dictionary<int, GameObject> parkedTemplates = new Dictionary<int, GameObject>();

        static Material offTail, offHead;
        static readonly Dictionary<Material, Material> offOther = new Dictionary<Material, Material>();
        /// <summary>A parked car is switched off: its lamps get dark copies of the lamp materials, which the
        /// night does not light (the shared ones glow on every car at night; critic, round 42).</summary>
        static void LampsOff(GameObject car)
        {
            Material Off(Material lit)
            {
                var m = new Material(lit) { name = lit.name + " (off)" };
                m.SetColor("_EmissionColor", Color.black);
                m.DisableKeyword("_EMISSION");
                return m;
            }
            if (offTail == null) { offTail = Off(Look.Get("Taillight")); offTail.SetColor("_BaseColor", new Color(0.10f, 0.012f, 0.014f)); offTail.SetFloat("_Smoothness", 0.7f); } // an unlit lens is a dark maroon
            if (offHead == null) { offHead = Off(Look.Get("Headlight")); offHead.SetColor("_BaseColor", new Color(0.55f, 0.56f, 0.58f)); }
            Material tail = Look.Get("Taillight"), brake = Look.Get("BrakeOn"), head = Look.Get("Headlight");
            foreach (var r in car.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == tail || mats[i] == brake) { mats[i] = offTail; changed = true; }
                    else if (mats[i] == head) { mats[i] = offHead; changed = true; }
                    else if (mats[i] != null && mats[i].IsKeywordEnabled("_EMISSION"))
                    {
                        // The plate lamp and anything else that glows: off in a parked car.
                        if (!offOther.TryGetValue(mats[i], out var o)) offOther[mats[i]] = o = Off(mats[i]);
                        mats[i] = o; changed = true;
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        /// <summary>A parked car in simulator coordinates; solid to the driver.</summary>
        void ParkedCar(float x, float z, float heading, float y = 0.17f)
        {
            // One built car per paint, copied after that: copies share its meshes and materials. Building
            // every parked car afresh ran the graphics card out of memory.
            int paint = Mathf.FloorToInt(parked.Next() * ParkedPaints.Length) % ParkedPaints.Length;
            // Two silhouettes from the one body, picked by place so the parking stream is untouched: the saloon
            // and a short hatchback. A row of identical saloons looked like a toy set. (The crossover made from
            // the saloon still read as a raised saloon with a domed roof, so it waits for a real model.)
            int kind = Mathf.Abs(Mathf.FloorToInt(x * 7.31f + z * 3.17f)) % 5;
            int shape = kind < 3 ? 0 : 1;
            bool detailed = detailModel != null && y < 0.1f; // in a kerbside bay, beside the traffic: the detailed model up close
            int key = paint * 3 + shape + (detailed ? 1000 : 0);
            GameObject car;
            if (parkedTemplates.TryGetValue(key, out var template)) car = Object.Instantiate(template, models);
            else
            {
                var built = Look.Car("Parked car", ParkedPaints[paint], false, out _);
                CarModel.Shape(built, shape); // shaped before merging, so the wheels stay round
                car = Flatten(built);
                if (detailed)
                {
                    var near = CarModel.FromModel(detailModel, detailScale, ParkedPaints[paint], out _, "Car", Plates[key % Plates.Length]);
                    var shadow = car.transform.Find("Contact shadow");
                    if (shadow != null) Object.DestroyImmediate(shadow.gameObject);
                    car.name = "Far body";
                    car.transform.SetParent(near.transform, false);
                    var lod = near.AddComponent<LODGroup>();
                    var nearR = new List<Renderer>(); var farR = new List<Renderer>();
                    foreach (var r in near.GetComponentsInChildren<Renderer>())
                    {
                        if (r.name == "Contact shadow") continue;
                        (r.transform.IsChildOf(car.transform) ? farR : nearR).Add(r);
                    }
                    lod.SetLODs(new[] { new LOD(0.045f, nearR.ToArray()), new LOD(0.002f, farR.ToArray()) });
                    lod.RecalculateBounds();
                    car = near;
                }
                LampsOff(car);
                car.transform.SetParent(models, false);
                parkedTemplates[key] = car;
            }
            car.transform.SetPositionAndRotation(ToUnity(x, y, z), Quaternion.Euler(0f, -heading * Mathf.Rad2Deg, 0f));
            parkedCars.Add(car);
            bool alongZ = Mathf.Abs(Mathf.Cos(heading)) > 0.7f;
            Solid(x, z, alongZ ? 1.9f : 4.5f, alongZ ? 4.5f : 1.9f);
        }

        /// <summary>Merges a car's ~30 parts into one renderer with one submesh per material. A parked car never
        /// moves its wheels, and 150 cars of 30 parts each ran the graphics card out of memory.</summary>
        static GameObject Flatten(GameObject car)
        {
            var byMat = new Dictionary<Material, List<CombineInstance>>();
            // Into the car's frame without its scale, so a shaped car keeps its shape in the merged mesh.
            var toLocal = Matrix4x4.TRS(car.transform.position, car.transform.rotation, Vector3.one).inverse;
            var caliper = Look.Get("Caliper"); var plain = Look.Get("Gloss black");
            foreach (var mf in car.GetComponentsInChildren<MeshFilter>())
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || mf.sharedMesh == null || mf.name == "Contact shadow") continue;
                var mats = mr.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) if (mats[i] == caliper) mats[i] = plain; // red calipers on every car looked fake
                for (int i = 0; i < mf.sharedMesh.subMeshCount && i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    if (!byMat.TryGetValue(mats[i], out var list)) byMat[mats[i]] = list = new List<CombineInstance>();
                    list.Add(new CombineInstance { mesh = mf.sharedMesh, subMeshIndex = i, transform = toLocal * mf.transform.localToWorldMatrix });
                }
            }
            var parts = new List<CombineInstance>(); var order = new List<Material>();
            foreach (var pair in byMat)
            {
                var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.CombineMeshes(pair.Value.ToArray(), true, true);
                parts.Add(new CombineInstance { mesh = m, transform = Matrix4x4.identity });
                order.Add(pair.Key);
            }
            var mesh = new Mesh { name = "Parked car", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), false, false);
            foreach (var part in parts) Object.DestroyImmediate(part.mesh);
            var flat = new GameObject(car.name, typeof(MeshFilter), typeof(MeshRenderer));
            flat.GetComponent<MeshFilter>().sharedMesh = mesh;
            flat.GetComponent<MeshRenderer>().sharedMaterials = order.ToArray();
            CarModel.ContactShadow(flat); // kept apart: merged in, it would cast a shadow of its own
            Object.DestroyImmediate(car);
            return flat;
        }

        /// <summary>A surface car park filling a block: asphalt, painted bays in two double rows, most of them taken.</summary>
        /// <summary>Ground people should not walk on though nothing stands there: car park asphalt.</summary>
        public readonly List<Rect> keepOff = new List<Rect>();

        void CarPark(float cx, float cz)
        {
            var asphalt = Look.Get("Asphalt"); var white = Look.Get("LineWhite");
            keepOff.Add(new Rect(cx - (BLOCK - 6f) / 2, cz - (BLOCK - 6f) / 2, BLOCK - 6f, BLOCK - 6f));
            Slab(asphalt, cx, 0.17f, cz, BLOCK - 6f, 0.02f, BLOCK - 6f);
            const float BAY = 2.7f, DEPTH = 5.2f;
            foreach (float row in new[] { -12f, 12f })
                foreach (int side in new[] { -1, 1 })
                {
                    float zc = cz + row + side * DEPTH / 2;
                    for (float x = -22f; x <= 22.01f; x += BAY)
                    {
                        Box(white, cx + x - BAY / 2, 0.19f, zc, 0.12f, 0.005f, DEPTH - 0.3f);
                        if (x > 22f - BAY + 0.01f) Box(white, cx + x + BAY / 2, 0.19f, zc, 0.12f, 0.005f, DEPTH - 0.3f);
                        if (parked.Next() < 0.68f)
                        {
                            // Nose in, facing the other row; a little off-centre and askew, as people park.
                            float jx = (parked.Next() - 0.5f) * 0.35f, jz = (parked.Next() - 0.5f) * 0.3f;
                            float h = (side > 0 ? 0f : Mathf.PI) + (parked.Next() - 0.5f) * 0.06f;
                            ParkedCar(cx + x + jx, zc + jz, h);
                        }
                    }
                    Box(white, cx, 0.19f, cz + row, 46f + BAY, 0.005f, 0.12f); // the line between back-to-back bays
                }
        }

        /// <summary>A few cars parked along the service lane between two buildings of a block.</summary>
        void LaneParking(float cx, float cz, bool alongX, float gap)
        {
            if (gap < 3.2f) return;
            float side = (gap / 2f - 1.15f) * (parked.Next() < 0.5f ? -1f : 1f);
            for (float t = -17f; t <= 17f; t += 6f)
            {
                if (parked.Next() < 0.45f) continue;
                float jt = (parked.Next() - 0.5f) * 1.2f;
                if (alongX) ParkedCar(cx + t + jt, cz + side, Mathf.PI / 2 * (parked.Next() < 0.5f ? 1f : -1f));
                else ParkedCar(cx + side, cz + t + jt, parked.Next() < 0.5f ? 0f : Mathf.PI);
            }
        }

        static readonly string[] SchoolNames = { "ATATÜRK İLKOKULU", "CUMHURİYET İLKOKULU", "MİMAR SİNAN İLKOKULU", "GAZİ ORTAOKULU", "HAKİMİYETİ MİLLİYE İLKOKULU" };
        int schoolCount;
        Material schoolWall, schoolRail, schoolYard, schoolCourt, schoolPillar, barrierYellow, flagMat, flagPole;

        /// <summary>A school on block (cx, cz): a cream three-floor building at the back, a yard with a court in
        /// front, a low wall with green railings round it, a gate facing each school stretch (its name over it),
        /// a Turkish flag on a pole by the gate, and yellow guard rails along the kerb either side of the zebra.</summary>
        void SchoolBlock(float cx, float cz, List<SchoolSite> sites, List<Vector3> trees)
        {
            if (schoolWall == null)
            {
                schoolWall = Look.Solid("School wall", new Color(0.86f, 0.80f, 0.66f), 0.15f);
                schoolRail = Look.Solid("School railing", new Color(0.10f, 0.26f, 0.17f), 0.45f, 0.6f);
                schoolYard = Look.Solid("School yard", new Color(0.36f, 0.37f, 0.38f), 0.12f);
                schoolCourt = Look.Solid("Court line", new Color(0.92f, 0.92f, 0.88f), 0.2f);
                schoolPillar = Look.Solid("Gate pillar", new Color(0.62f, 0.27f, 0.20f), 0.15f);
                barrierYellow = Look.Solid("Guard rail yellow", new Color(0.95f, 0.74f, 0.08f), 0.5f, 0.3f);
                flagPole = Look.Solid("Flag pole", new Color(0.80f, 0.81f, 0.83f), 0.7f, 0.9f);
                flagMat = Look.Solid("Turkish flag", Color.white, 0.2f);
                flagMat.SetTexture("_BaseMap", TurkishFlag());
            }
            string name = SchoolNames[schoolCount++ % SchoolNames.Length];
            var main = sites[0];
            float nx = main.nx, nz = main.nz, tx = -nz, tz = nx;
            const float BASE = 0.17f;
            float E = BLOCK / 2 - SCHOOL_FENCE;

            // The yard and its court.
            Slab(schoolYard, cx, BASE - 0.02f, cz, 2 * E - 0.4f, 0.05f, 2 * E - 0.4f);
            float yc = 9f; // the court's centre, toward the road from the block's middle
            float ccx = cx + nx * yc, ccz = cz + nz * yc;
            void Line(float ax, float az, float bx, float bz)
            {
                float lx = Mathf.Abs(bx - ax) + 0.1f, lz = Mathf.Abs(bz - az) + 0.1f;
                Box(schoolCourt, (ax + bx) / 2, BASE + 0.03f, (az + bz) / 2, lx, 0.01f, lz);
            }
            float cl = 13f, cw = 7.5f; // half length along t, half width along n
            (float x, float z) C(float a, float b) => (ccx + tx * a + nx * b, ccz + tz * a + nz * b);
            var c1 = C(-cl, -cw); var c2 = C(cl, -cw); var c3 = C(cl, cw); var c4 = C(-cl, cw);
            Line(c1.x, c1.z, c2.x, c2.z); Line(c2.x, c2.z, c3.x, c3.z); Line(c3.x, c3.z, c4.x, c4.z); Line(c4.x, c4.z, c1.x, c1.z);
            var m1 = C(0f, -cw); var m2 = C(0f, cw); Line(m1.x, m1.z, m2.x, m2.z);
            foreach (int e in new[] { -1, 1 })
            {
                // Hoops at each end: a post, a board, a ring.
                var hp = C(e * (cl + 0.8f), 0f);
                Box(flagPole, hp.x, BASE, hp.z, 0.12f, 3.3f, 0.12f);
                var hb = C(e * (cl - 0.2f), 0f);
                Box(schoolCourt, hb.x, BASE + 2.9f, hb.z, Mathf.Abs(tx) * 0.05f + Mathf.Abs(nx) * 1.8f, 1.05f, Mathf.Abs(tz) * 0.05f + Mathf.Abs(nz) * 1.8f);
                var hr = C(e * (cl - 0.5f), 0f);
                Add(Look.Cylinder, barrierYellow, Matrix4x4.TRS(ToUnity(hr.x, BASE + 3.05f, hr.z), Quaternion.identity, new Vector3(0.45f, 0.01f, 0.45f)));
            }

            // The building at the back.
            float bw = 42f, bd = 13f, floors = 3, fh = 3.6f, bh = 0.6f + floors * fh;
            float bx = cx - nx * 12.5f, bz = cz - nz * 12.5f;
            float sx = Mathf.Abs(tx) * bw + Mathf.Abs(nx) * bd, sz = Mathf.Abs(tz) * bw + Mathf.Abs(nz) * bd;
            // Painted plaster in one of the pastels Turkish schools wear (yellow, apricot, salmon), white bands at
            // each floor, white-framed windows with sills (a textured facade read as a plain box).
            // (Darker than the paint chip: under the noon sun the tone curve bleached paler ones to plain white.)
            Color[] pastel = { new Color(0.80f, 0.56f, 0.20f), new Color(0.80f, 0.45f, 0.24f), new Color(0.72f, 0.36f, 0.31f) };
            int hue = name.Length % pastel.Length;
            var plaster = Look.Solid("School plaster " + hue, pastel[hue], 0.12f);
            var white = Look.Solid("School trim", new Color(0.95f, 0.95f, 0.93f), 0.3f);
            var pane = Look.Solid("School glass", new Color(0.18f, 0.24f, 0.28f), 0.9f, 0.2f);
            Box(schoolPillar, bx, BASE, bz, sx + 0.3f, 0.6f, sz + 0.3f); // a plinth
            Box(plaster, bx, BASE + 0.6f, bz, sx, bh - 0.6f, sz);
            for (int f = 1; f < floors; f++) Box(white, bx, BASE + 0.6f + f * fh - 0.12f, bz, sx + 0.14f, 0.24f, sz + 0.14f);
            for (int side = 0; side < 4; side++)
            {
                float ox = side == 0 ? 1 : side == 1 ? -1 : 0, oz = side == 2 ? 1 : side == 3 ? -1 : 0;
                float ax = -oz, az = ox;
                float half = ox != 0 ? sz / 2f : sx / 2f, depth = ox != 0 ? sx / 2f : sz / 2f;
                bool front = Mathf.Approximately(ox, nx) && Mathf.Approximately(oz, nz);
                int cols = Mathf.FloorToInt((2f * half - 2f) / 3f);
                for (int f = 0; f < floors; f++)
                    for (int c = 0; c < cols; c++)
                    {
                        float t = -half + 1f + 1.5f + c * ((2f * half - 2f - 3f) / Mathf.Max(1, cols - 1));
                        if (front && f == 0 && Mathf.Abs(t) < 4f) continue; // the entrance
                        float wx = bx + ox * depth + ax * t, wz = bz + oz * depth + az * t, y0 = BASE + 0.6f + f * fh + 0.85f;
                        float W(float along, float outw) => Mathf.Abs(ax) * along + Mathf.Abs(ox) * outw;
                        float D(float along, float outw) => Mathf.Abs(az) * along + Mathf.Abs(oz) * outw;
                        Box(white, wx + ox * 0.03f, y0 - 0.1f, wz + oz * 0.03f, W(1.75f, 0.1f), 1.95f, D(1.75f, 0.1f));          // frame
                        Box(pane, wx + ox * 0.07f, y0, wz + oz * 0.07f, W(1.5f, 0.06f), 1.7f, D(1.5f, 0.06f));                   // glass
                        Box(white, wx + ox * 0.1f, y0, wz + oz * 0.1f, W(0.07f, 0.04f), 1.7f, D(0.07f, 0.04f));                  // mullion
                        Box(white, wx + ox * 0.12f, y0 - 0.16f, wz + oz * 0.12f, W(1.95f, 0.26f), 0.08f, D(1.95f, 0.26f));      // sill
                    }
            }
            Box(Look.Get("Trim"), bx, BASE + bh, bz, sx + 0.4f, 0.5f, sz + 0.4f);
            Box(Look.Get("Roof"), bx, BASE + bh + 0.5f, bz, sx - 0.4f, 0.1f, sz - 0.4f);
            Solid(bx, bz, sx, sz);
            // The entrance: a canopy over steps, the name in big letters above it.
            float fx = bx + nx * (bd / 2), fz = bz + nz * (bd / 2);
            Box(schoolWall, fx + nx * 1.5f, BASE, fz + nz * 1.5f, Mathf.Abs(tx) * 6f + Mathf.Abs(nx) * 3f, 0.3f, Mathf.Abs(tz) * 6f + Mathf.Abs(nz) * 3f);
            Box(schoolWall, fx + nx * 1.6f, BASE + 3.4f, fz + nz * 1.6f, Mathf.Abs(tx) * 6.5f + Mathf.Abs(nx) * 3.2f, 0.25f, Mathf.Abs(tz) * 6.5f + Mathf.Abs(nz) * 3.2f);
            foreach (int e in new[] { -1, 1 })
                Box(schoolPillar, fx + nx * 2.9f + tx * e * 2.9f, BASE, fz + nz * 2.9f + tz * e * 2.9f, 0.3f, 3.4f, 0.3f);
            // Three steps down from the landing.
            for (int k = 0; k < 3; k++)
            {
                float o = 3.15f + k * 0.35f, hgt = 0.3f - (k + 1) * 0.075f;
                Box(schoolWall, fx + nx * o, BASE, fz + nz * o, Mathf.Abs(tx) * 5f + Mathf.Abs(nx) * 0.35f, hgt, Mathf.Abs(tz) * 5f + Mathf.Abs(nz) * 0.35f);
            }
            Board(name + " building", name, fx + nx * 0.08f, BASE + 4.9f, fz + nz * 0.08f, nx, nz, 16f, 1.3f, new Color(0.62f, 0.10f, 0.10f), Color.white);

            // Wall and railings round it, with a gate toward each school stretch.
            for (int side = 0; side < 4; side++)
            {
                float ox = side == 0 ? 1 : side == 1 ? -1 : 0, oz = side == 2 ? 1 : side == 3 ? -1 : 0; // outward
                float ax = -oz, az = ox; // along the side
                float px = cx + ox * E, pz = cz + oz * E;
                var gaps = new List<float>();
                foreach (var g in sites)
                    if (Mathf.Approximately(g.nx, ox) && Mathf.Approximately(g.nz, oz)) gaps.Add((g.gx - cx) * ax + (g.gz - cz) * az);
                gaps.Sort();
                float from = -E;
                void Run(float a0, float a1)
                {
                    if (a1 - a0 < 0.3f) return;
                    float mx = px + ax * (a0 + a1) / 2, mz = pz + az * (a0 + a1) / 2, len = a1 - a0;
                    float lx = Mathf.Abs(ax) * len + Mathf.Abs(ox) * 0.3f, lz = Mathf.Abs(az) * len + Mathf.Abs(oz) * 0.3f;
                    Box(schoolWall, mx, BASE, mz, lx, 0.6f, lz);
                    Box(schoolRail, mx, BASE + 1.85f, mz, Mathf.Abs(ax) * len + Mathf.Abs(ox) * 0.06f, 0.06f, Mathf.Abs(az) * len + Mathf.Abs(oz) * 0.06f);
                    Box(schoolRail, mx, BASE + 0.75f, mz, Mathf.Abs(ax) * len + Mathf.Abs(ox) * 0.06f, 0.06f, Mathf.Abs(az) * len + Mathf.Abs(oz) * 0.06f);
                    for (float a = a0 + 0.1f; a < a1 - 0.05f; a += 0.16f)
                        Box(schoolRail, px + ax * a, BASE + 0.6f, pz + az * a, 0.035f, 1.4f, 0.035f);
                    Solid(mx, mz, Mathf.Max(lx, 0.3f), Mathf.Max(lz, 0.3f));
                }
                foreach (float gpos in gaps)
                {
                    Run(from, gpos - 3.5f);
                    // Pillars, the gate's two leaves standing open, and the name over the gate.
                    foreach (int e in new[] { -1, 1 })
                    {
                        float qx = px + ax * (gpos + e * 3.7f), qz = pz + az * (gpos + e * 3.7f);
                        Box(schoolPillar, qx, BASE, qz, 0.6f, 2.6f, 0.6f);
                        Box(schoolWall, qx, BASE + 2.6f, qz, 0.7f, 0.12f, 0.7f);
                        float lx = qx - ox * 1.5f - ax * e * 0.2f, lz = qz - oz * 1.5f - az * e * 0.2f;
                        Box(schoolRail, lx, BASE + 0.05f, lz, Mathf.Abs(ox) * 3f + 0.05f, 1.8f, Mathf.Abs(oz) * 3f + 0.05f);
                    }
                    Board(name + " gate " + side, name, px + ax * gpos + ox * 0.36f, BASE + 2.75f, pz + az * gpos + oz * 0.36f, ox, oz, 7.4f, 0.8f, new Color(0.62f, 0.10f, 0.10f), Color.white);
                    Box(schoolPillar, px + ax * gpos, BASE + 3.15f, pz + az * gpos, Mathf.Abs(ax) * 8f + Mathf.Abs(ox) * 0.6f, 0.3f, Mathf.Abs(az) * 8f + Mathf.Abs(oz) * 0.6f);
                    from = gpos + 3.5f;
                }
                Run(from, E);
            }

            foreach (var g in sites)
            {
                float gtx = -g.nz, gtz = g.nx;
                // The flag by the gate, its face to the street.
                float fpx = g.gx - g.nx * 2.5f + gtx * 7f, fpz = g.gz - g.nz * 2.5f + gtz * 7f, H = 9f;
                Add(Look.Cylinder, flagPole, Matrix4x4.TRS(ToUnity(fpx, BASE + H / 2, fpz), Quaternion.identity, new Vector3(0.1f, H / 2, 0.1f)));
                Add(Look.Cylinder, schoolPillar, Matrix4x4.TRS(ToUnity(fpx, BASE + 0.2f, fpz), Quaternion.identity, new Vector3(0.8f, 0.2f, 0.8f)));
                Add(Look.Sphere, barrierYellow, Matrix4x4.TRS(ToUnity(fpx, BASE + H + 0.08f, fpz), Quaternion.identity, Vector3.one * 0.2f));
                var at = ToUnity(fpx + g.nx * 0.95f, BASE + H - 0.75f, fpz + g.nz * 0.95f);
                Add(Look.Quad, flagMat, Matrix4x4.TRS(at, Facing(-gtx, -gtz), new Vector3(1.8f, 1.2f, 1f)));
                Add(Look.Quad, flagMat, Matrix4x4.TRS(at, Facing(gtx, gtz), new Vector3(1.8f, 1.2f, 1f)));
                Solid(fpx, fpz, 0.8f, 0.8f);
                if (!(trees is null))
                {
                    trees.Add(new Vector3(g.gx - g.nx * 4f - gtx * 15f, 0.2f, g.gz - g.nz * 4f - gtz * 15f));
                    trees.Add(new Vector3(g.gx - g.nx * 4f + gtx * 17f, 0.2f, g.gz - g.nz * 4f + gtz * 17f));
                }

                // Yellow guard rails along the kerb either side of the zebra, so children cannot run out between cars.
                float kx = g.gx - g.nx * (SCHOOL_FENCE - 0.45f), kz = g.gz - g.nz * (SCHOOL_FENCE - 0.45f);
                foreach (int e in new[] { -1, 1 })
                    for (float a = 2.8f; a < 16f; a += 1.6f)
                    {
                        float x0 = kx + gtx * e * a, z0 = kz + gtz * e * a, x1 = kx + gtx * e * (a + 1.6f), z1 = kz + gtz * e * (a + 1.6f);
                        if (InBay(x0 + g.nx * 0.5f, z0 + g.nz * 0.5f) || InBay(x1 + g.nx * 0.5f, z1 + g.nz * 0.5f)) continue;
                        float mx = (x0 + x1) / 2, mz = (z0 + z1) / 2;
                        Box(barrierYellow, x0, BASE, z0, 0.06f, 1.0f, 0.06f);
                        Box(barrierYellow, x1, BASE, z1, 0.06f, 1.0f, 0.06f);
                        foreach (float y in new[] { 0.94f, 0.55f })
                            Box(barrierYellow, mx, BASE + y, mz, Mathf.Abs(gtx) * 1.6f + 0.05f, 0.06f, Mathf.Abs(gtz) * 1.6f + 0.05f);
                    }
            }
        }

        /// <summary>The corner kiosks (World.Kiosks): a cream booth under a flat red roof, glass all round its
        /// upper half, papers and drinks behind it, BÜFE over each window.</summary>
        // Papers, then sweets and packets, water and drinks: half the saturation of shop colours, darker, as
        // seen through tinted glass.
        static readonly Color[] KioskDay = {
            new Color(0.62f, 0.61f, 0.57f), new Color(0.58f, 0.36f, 0.30f), new Color(0.32f, 0.42f, 0.52f),
            new Color(0.62f, 0.56f, 0.34f), new Color(0.40f, 0.50f, 0.40f), new Color(0.52f, 0.52f, 0.55f) };
        static Material[] kioskGoods; static Material kioskShelf;
        /// <summary>At night the kiosks are shut: the goods behind the glass go dark.</summary>
        public static void KioskNight(bool night)
        {
            if (kioskGoods == null) return;
            for (int g = 0; g < kioskGoods.Length; g++) kioskGoods[g].SetColor("_BaseColor", KioskDay[g] * (night ? 0.18f : 1f));
            kioskShelf.SetColor("_BaseColor", new Color(0.30f, 0.29f, 0.27f) * (night ? 0.3f : 1f));
        }

        void BuildKiosks()
        {
            var body = Look.Solid("Kiosk body", new Color(0.90f, 0.87f, 0.80f), 0.2f);
            var roofM = Look.Solid("Kiosk roof", new Color(0.62f, 0.09f, 0.08f), 0.35f);
            var glass = Look.Solid("Kiosk glass", new Color(0.16f, 0.20f, 0.22f), 0.85f, 0.2f);
            if (kioskGoods == null)
            {
                kioskGoods = new Material[KioskDay.Length];
                for (int g = 0; g < KioskDay.Length; g++) kioskGoods[g] = Look.Solid("Kiosk goods " + g, KioskDay[g], 0.3f);
                kioskShelf = Look.Solid("Kiosk shelf", new Color(0.30f, 0.29f, 0.27f), 0.2f);
            }
            const float Y = 0.17f;
            foreach (var k in World.Kiosks())
            {
                float cx = k.center.x, cz = k.center.y, w = k.width, d = k.height;
                Box(body, cx, Y, cz, w, 1.1f, d);                                   // the lower half
                Box(glass, cx, Y + 1.1f, cz, w - 0.06f, 1.35f, d - 0.06f);           // glass all round
                Box(body, cx, Y + 2.45f, cz, w, 0.3f, d);                           // band over the glass
                Box(roofM, cx, Y + World.KIOSK_H - 0.16f, cz, w + 0.6f, 0.16f, d + 0.6f); // flat roof, overhanging
                // Behind the two windows to the roads (the junction's side), goods packed small on three shelves:
                // papers and magazines low, sweets and packets in the middle, water and drinks at the top, in
                // washed-out colours, as through tinted glass. The two back sides are wall with a poster frame.
                // (The critic, round 15: shelves on every side in full colour read as a giant bookcase, glowing at
                // night.) They sit on the glass's face, as the glass hides what is inside.
                var rngK = new System.Random(Mathf.RoundToInt(cx * 7f + cz));
                float jx = World.RoadPos(0), jz = World.RoadPos(0);
                for (int q = 1; q < World.N_ROADS; q++)
                {
                    if (Mathf.Abs(World.RoadPos(q) - cx) < Mathf.Abs(jx - cx)) jx = World.RoadPos(q);
                    if (Mathf.Abs(World.RoadPos(q) - cz) < Mathf.Abs(jz - cz)) jz = World.RoadPos(q);
                }
                foreach (var (nx, nz, len) in new[] { (1f, 0f, d), (-1f, 0f, d), (0f, 1f, w), (0f, -1f, w) })
                {
                    float fx = cx + nx * (w / 2 - 0.03f + 0.012f), fz = cz + nz * (d / 2 - 0.03f + 0.012f);
                    float tx = -nz, tz = nx;
                    bool front = nx * (jx - cx) + nz * (jz - cz) > 0f;
                    if (!front)
                    {
                        Box(body, fx, Y + 1.1f, fz, Mathf.Abs(tx) * (len - 0.02f) + Mathf.Abs(nx) * 0.03f, 1.35f, Mathf.Abs(tz) * (len - 0.02f) + Mathf.Abs(nz) * 0.03f);
                        continue;
                    }
                    for (int row = 0; row < 3; row++)
                    {
                        float y0 = Y + 1.22f + row * 0.4f;
                        Box(kioskShelf, fx, y0 - 0.03f, fz, Mathf.Abs(tx) * (len - 0.3f) + Mathf.Abs(nx) * 0.02f, 0.02f, Mathf.Abs(tz) * (len - 0.3f) + Mathf.Abs(nz) * 0.02f);
                        int items = Mathf.FloorToInt((len - 0.4f) / 0.09f);
                        for (int n = 0; n < items; n++)
                        {
                            if (rngK.NextDouble() < 0.25) continue;
                            float t = -(len - 0.4f) / 2f + (n + 0.5f) * (len - 0.4f) / items;
                            float hgt = row == 0 ? 0.2f + 0.04f * (float)rngK.NextDouble() : row == 1 ? 0.08f + 0.05f * (float)rngK.NextDouble() : 0.18f + 0.06f * (float)rngK.NextDouble();
                            float wid = row == 2 ? 0.05f : 0.07f;
                            var m = row == 0 && rngK.NextDouble() < 0.6 ? kioskGoods[0] : kioskGoods[1 + rngK.Next(kioskGoods.Length - 1)];
                            Box(m, fx + tx * t, y0, fz + tz * t, Mathf.Abs(tx) * wid + Mathf.Abs(nx) * 0.02f, hgt, Mathf.Abs(tz) * wid + Mathf.Abs(nz) * 0.02f);
                        }
                    }
                }
                // BÜFE on all four sides.
                foreach (var (nx, nz, len) in new[] { (1f, 0f, d), (-1f, 0f, d), (0f, 1f, w), (0f, -1f, w) })
                    Board("Kiosk sign", "BÜFE", cx + nx * (w / 2 + 0.02f), Y + 2.6f, cz + nz * (d / 2 + 0.02f), nx, nz, len * 0.8f, 0.28f, new Color(0.62f, 0.09f, 0.08f), Color.white);
            }
        }

        /// <summary>A board with words on it, its face to (nx, nz).</summary>
        void Board(string key, string words, float x, float y, float z, float nx, float nz, float w, float h, Color ground, Color ink)
        {
            var tex = Labels.Render(key, w, h, 1024, ground, st => st.Text(words, 0f, 0f, h * 0.5f, ink));
            var m = Look.Solid(key, Color.white, 0.25f);
            m.SetTexture("_BaseMap", tex);
            Add(Look.Quad, m, Matrix4x4.TRS(ToUnity(x, y, z), Facing(-nx, -nz), new Vector3(w, h, 1f)));
        }

        static Texture2D turkFlag;
        /// <summary>The Turkish flag: a white crescent and star on red (to the law's proportions, width 1.5 G).</summary>
        static Texture2D TurkishFlag()
        {
            if (turkFlag != null) return turkFlag;
            const int W2 = 384, H2 = 256;
            var tex = new Texture2D(W2, H2, TextureFormat.RGBA32, true) { name = "Turkish flag", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            Color red = new Color(0.89f, 0.04f, 0.09f);
            var px = new Color[W2 * H2];
            // In units of the flag's height G: outer circle centre 0.5 G from the hoist, diameter 0.5 G; inner
            // circle 0.0625 G further on, diameter 0.4 G; a five-pointed star in a circle of 0.25 G just clear of
            // the crescent's opening, one point toward the hoist.
            Vector2 oc = new Vector2(0.5f, 0.5f), ic = new Vector2(0.5625f, 0.5f), sc = new Vector2(0.885f, 0.5f);
            for (int y = 0; y < H2; y++)
                for (int x = 0; x < W2; x++)
                {
                    Color sum = Color.clear;
                    for (int s = 0; s < 4; s++)
                    {
                        var p = new Vector2((x + 0.25f + 0.5f * (s & 1)) / H2, (y + 0.25f + 0.5f * (s >> 1)) / H2);
                        bool white = (p - oc).magnitude < 0.25f && (p - ic).magnitude > 0.2f;
                        var q = p - sc;
                        float r = q.magnitude, ang = Mathf.Atan2(q.y, q.x);
                        float k = Mathf.Repeat(ang - Mathf.PI, 2f * Mathf.PI / 5f) / (2f * Mathf.PI / 5f); // 0 at a point, 0.5 between
                        if (r < Mathf.Lerp(0.125f, 0.048f, 1f - Mathf.Abs(k - 0.5f) * 2f)) white = true;
                        sum += white ? Color.white : red;
                    }
                    px[y * W2 + x] = sum / 4f;
                }
            tex.SetPixels(px); tex.Apply(true);
            return turkFlag = tex;
        }

        void Building(float cx, float cz, float w, float d, float h, Material roof)
        {
            const float SHOP = 4.6f, BASE = 0.17f;
            bool tower = h > 34f && rnd.Next() < 0.55f;
            var facade = tower ? Look.Get("Tower") : facades[Mathf.FloorToInt(rnd.Next() * facades.Count)];
            var trim = Look.Get("Trim");

            Solid(cx, cz, w - 0.5f, d - 0.5f);
            // Ground floor: shop windows under a sign band, set slightly back.
            int shops = Mathf.FloorToInt(furn.Next() * 3f) % 3; // which row of shops (Look.ShopKinds)
            Add(FacadeBox(w - 0.5f, SHOP, d - 0.5f, 32f, SHOP, 0f), Look.Get(shops == 0 ? "Shop" : shops == 1 ? "Shop2" : "Shop3"), Matrix4x4.Translate(ToUnity(cx, BASE, cz)));
            ShopNames(cx, cz, w - 0.5f, d - 0.5f, BASE + SHOP - 0.51f, shops);
            Box(trim, cx, BASE + SHOP - 0.25f, cz, w + 0.3f, 0.5f, d + 0.3f); // cornice over the shops

            // Upper floors; tall buildings step back near the top.
            float upper = h - SHOP;
            float lower = tower || upper < 30f ? upper : upper * (0.62f + rnd.Next() * 0.15f);
            Add(FacadeBox(w, lower, d, 16f, 14f, 0f), facade, Matrix4x4.Translate(ToUnity(cx, BASE + SHOP, cz)));
            float top = BASE + SHOP + lower;
            float tw = w, td = d;
            if (lower < upper)
            {
                tw = w * 0.72f; td = d * 0.72f;
                Box(trim, cx, top, cz, w + 0.2f, 0.45f, d + 0.2f);
                Box(roof, cx, top, cz, w - 0.4f, 0.5f, d - 0.4f);
                Add(FacadeBox(tw, upper - lower, td, 16f, 14f, lower / 14f), facade, Matrix4x4.Translate(ToUnity(cx, top, cz)));
                top = BASE + h;
            }
            // Roof: slab, parapet, and plant.
            Box(roof, cx, top, cz, tw - 0.2f, 0.35f, td - 0.2f);
            Box(trim, cx, top, cz - td / 2 + 0.15f, tw, 1.1f, 0.3f);
            Box(trim, cx, top, cz + td / 2 - 0.15f, tw, 1.1f, 0.3f);
            Box(trim, cx - tw / 2 + 0.15f, top, cz, 0.3f, 1.1f, td);
            Box(trim, cx + tw / 2 - 0.15f, top, cz, 0.3f, 1.1f, td);
            var metal = Look.Get("Metal");
            int units = 1 + Mathf.FloorToInt(rnd.Next() * 4);
            for (int n = 0; n < units; n++)
                Box(roof, cx + (rnd.Next() - 0.5f) * tw * 0.6f, top + 0.35f, cz + (rnd.Next() - 0.5f) * td * 0.6f, 2f + rnd.Next() * 3f, 1.4f + rnd.Next() * 1.4f, 2f + rnd.Next() * 2f);
            if (tower) Box(metal, cx, top + 0.35f, cz, 0.3f, 6f + rnd.Next() * 8f, 0.3f); // mast
            else if (rnd.Next() < 0.4f)
            {
                float tx = cx + (rnd.Next() - 0.5f) * tw * 0.5f, tz = cz + (rnd.Next() - 0.5f) * td * 0.5f;
                Add(Look.Cylinder, Look.Get("Bark"), Matrix4x4.TRS(ToUnity(tx, top + 3.6f, tz), Quaternion.identity, new Vector3(2.6f, 1.3f, 2.6f))); // water tank
                for (int k = 0; k < 4; k++)
                    Box(metal, tx + (k % 2 - 0.5f) * 1.6f, top + 0.35f, tz + (k / 2 - 0.5f) * 1.6f, 0.15f, 2f, 0.15f);
            }
        }

        readonly Rng apt = new Rng(6113);
        /// <summary>Each apartment block: centre x, z and size across x, z (simulator coordinates).</summary>
        public readonly List<Vector4> apartments = new List<Vector4>();
        /// <summary>Indices into <see cref="apartments"/> of the blocks with a hipped tiled roof.</summary>
        /// <summary>Which row of shops (Look.ShopKinds) each apartment block has, by its index in apartments.</summary>
        public readonly List<int> shopRows = new List<int>();
        public readonly List<int> hipped = new List<int>();
        /// <summary>Height of the eaves of each block in <see cref="hipped"/>.</summary>
        public readonly List<float> hippedTop = new List<float>();
        Material[] aptPlaster;
        Material acUnit, solarPanel, tankWhite, soffit, stain, potClay, leaf, dishWhite, gutter;
        Material[] parapets, slabs, cloths;

        /// <summary>An apartment block: shops on the ground floor, plaster floors above with balconies (solid
        /// parapets in the wall's colour) stacked in columns, air-conditioner boxes, and either a tiled roof or a
        /// flat one with solar water heaters.</summary>
        readonly Dictionary<int, Material> wallTones = new Dictionary<int, Material>();
        /// <summary>The same wall paint weathered differently from block to block: one a tenth darker and
        /// dingier, one fresher and paler (critic, round 56). Kept glowing at night with the others.</summary>
        Material WallTone(int k, int tone)
        {
            var wall = Look.Get("Apt" + k);
            if (tone == 1) return wall;
            int key = k * 3 + tone;
            if (!wallTones.TryGetValue(key, out var m))
            {
                m = new Material(wall) { name = wall.name + (tone == 0 ? " dingy" : " fresh") };
                m.SetColor("_BaseColor", tone == 0 ? new Color(0.88f, 0.87f, 0.84f) : new Color(1.06f, 1.06f, 1.05f));
                m.SetColor("_EmissionColor", Color.white / 1.3f); // the weather sets model glow to this x windows x 1.3
                modelGlow.Add(m);
                wallTones[key] = m;
            }
            return m;
        }

        void Apartment(float cx, float cz, float w, float d, int floors)
        {
            const float SHOP = 4.6f, BASE = 0.17f, FLOOR = 3f, TILE_W = 13.2f, TILE_H = 12f, DEPTH = 1.3f;
            if (aptPlaster == null)
            {
                aptPlaster = new Material[Look.AptWalls.Length];
                for (int n = 0; n < aptPlaster.Length; n++) aptPlaster[n] = Look.Solid("Apartment plaster " + n, Look.AptWalls[n] * 0.96f, 0.1f);
                // Balconies: the parapets stained by water running off their caps, the slabs darker underneath.
                parapets = new Material[aptPlaster.Length]; slabs = new Material[aptPlaster.Length];
                for (int n = 0; n < aptPlaster.Length; n++)
                {
                    parapets[n] = Look.Solid("Balcony parapet " + n, Color.white, 0.1f);
                    parapets[n].SetTexture("_BaseMap", StreakTex(Look.AptWalls[n] * 0.96f, 400 + n));
                    slabs[n] = Look.Solid("Balcony slab " + n, Look.AptWalls[n] * 0.62f, 0.08f);
                }
                soffit = Look.Solid("Eaves soffit", new Color(0.30f, 0.27f, 0.24f), 0.1f);
                gutter = Look.Solid("Gutter", new Color(0.42f, 0.43f, 0.44f), 0.45f, 0.5f);
                stain = Look.Solid("Drip stain", new Color(0.30f, 0.29f, 0.27f), 0.2f);
                potClay = Look.Solid("Flower pot", new Color(0.50f, 0.27f, 0.18f), 0.2f);
                leaf = Look.Get("Leaves");
                dishWhite = Look.Solid("Satellite dish", new Color(0.78f, 0.78f, 0.76f), 0.45f, 0.2f);
                cloths = new[] { Look.Solid("Laundry 0", new Color(0.75f, 0.74f, 0.70f), 0.1f), Look.Solid("Laundry 1", new Color(0.30f, 0.36f, 0.50f), 0.1f), Look.Solid("Laundry 2", new Color(0.62f, 0.30f, 0.28f), 0.1f), Look.Solid("Laundry 3", new Color(0.55f, 0.52f, 0.30f), 0.1f) };
                acUnit = Look.Solid("Air conditioner", new Color(0.84f, 0.84f, 0.82f), 0.35f);
                solarPanel = Look.Solid("Solar collector", new Color(0.07f, 0.09f, 0.12f), 0.85f, 0.3f);
                tankWhite = Look.Solid("Water tank", new Color(0.80f, 0.80f, 0.78f), 0.5f, 0.4f);
            }
            apartments.Add(new Vector4(cx, cz, w, d));
            int k = Mathf.FloorToInt(apt.Next() * aptPlaster.Length) % aptPlaster.Length;
            var wall = WallTone(k, Mathf.FloorToInt(apt.Next() * 3f) % 3); Material plaster = aptPlaster[k], parapet = parapets[k], slab = slabs[k];
            var trim = Look.Get("Trim");

            Solid(cx, cz, w - 0.5f, d - 0.5f);
            int shops = Mathf.FloorToInt(furn.Next() * 3f) % 3;
            shopRows.Add(shops);
            Add(FacadeBox(w - 0.5f, SHOP, d - 0.5f, 32f, SHOP, 0f), Look.Get(shops == 0 ? "Shop" : shops == 1 ? "Shop2" : "Shop3"), Matrix4x4.Translate(ToUnity(cx, BASE, cz)));
            ShopNames(cx, cz, w - 0.5f, d - 0.5f, BASE + SHOP - 0.51f, shops);
            Box(trim, cx, BASE + SHOP - 0.25f, cz, w + 0.3f, 0.5f, d + 0.3f);

            float upper = floors * FLOOR, y0 = BASE + SHOP;
            Add(FacadeBox(w, upper, d, TILE_W, TILE_H, 0f), wall, Matrix4x4.Translate(ToUnity(cx, y0, cz)));

            // Balconies on each face, in pairs of bays lined up with the windows of the wall texture
            // (whole tiles across each face, four bays to a tile).
            for (int side = 0; side < 4; side++)
            {
                bool alongX = side < 2;
                float len = alongX ? w : d, o = side % 2 == 0 ? -1f : 1f;
                float wallAt = alongX ? cz + o * d / 2 : cx + o * w / 2;
                int tiles = Mathf.Max(1, Mathf.RoundToInt(len / TILE_W));
                float bay = len / (tiles * 4);
                for (int m = 0; m < tiles * 2; m++)
                {
                    float t = -len / 2 + (2 * m + 1) * bay;
                    bool balcony = apt.Next() < 0.6f;
                    for (int f = 0; f < floors; f++)
                    {
                        float y = y0 + f * FLOOR;
                        Vector2 At(float along, float out_) => alongX ? new Vector2(cx + along, wallAt + o * out_) : new Vector2(wallAt + o * out_, cz + along);
                        void B(Material mat, float along, float out_, float yb, float sAlong, float sy, float sOut)
                        {
                            var p = At(along, out_);
                            if (alongX) Box(mat, p.x, yb, p.y, sAlong, sy, sOut); else Box(mat, p.x, yb, p.y, sOut, sy, sAlong);
                        }
                        if (balcony)
                        {
                            float span = 2f * bay - 0.25f;
                            B(slab, t, DEPTH / 2, y - 0.15f, span, 0.2f, DEPTH);                 // floor slab, dark underneath
                            B(parapet, t, DEPTH - 0.06f, y + 0.05f, span, 1.0f, 0.12f);           // parapet
                            B(parapet, t - span / 2 + 0.06f, DEPTH / 2, y + 0.05f, 0.12f, 1.0f, DEPTH);
                            B(parapet, t + span / 2 - 0.06f, DEPTH / 2, y + 0.05f, 0.12f, 1.0f, DEPTH);
                            B(trim, t, DEPTH - 0.06f, y + 1.05f, span + 0.04f, 0.06f, 0.16f);     // capping
                            if (apt.Next() < 0.3f) B(acUnit, t + span / 2 - 0.6f, 0.35f, y + 0.05f, 0.85f, 0.6f, 0.32f); // AC on the balcony
                            // Life on a third of them: a pot plant, a chair, a drying rack with washing.
                            float life = apt.Next();
                            if (life < 0.12f)
                            {
                                B(potClay, t - span / 2 + 0.5f, DEPTH - 0.4f, y + 0.05f, 0.4f, 0.35f, 0.4f);
                                B(leaf, t - span / 2 + 0.5f, DEPTH - 0.4f, y + 0.4f, 0.55f, 0.45f, 0.5f);
                            }
                            else if (life < 0.2f) B(trim, t + 0.4f, DEPTH - 0.55f, y + 0.05f, 0.45f, 0.85f, 0.45f); // a chair
                            else if (life < 0.32f)
                                for (int c = 0; c < 3; c++) // washing over the rack, showing over the parapet
                                    B(cloths[(int)(apt.Next() * cloths.Length) % cloths.Length], t - 0.8f + c * 0.65f, DEPTH - 0.5f, y + 0.6f, 0.5f, 0.75f, 0.03f);
                            if (apt.Next() < 0.08f) // a satellite dish on the parapet, facing out and up
                            {
                                var p = At(t + span / 2 - 0.5f, DEPTH + 0.15f);
                                var face = alongX ? new Vector3(0f, 0f, o) : new Vector3(-o, 0f, 0f);
                                Add(Look.Cylinder, dishWhite, Matrix4x4.TRS(World.ToUnity(p.x, y + 1.35f, p.y), Quaternion.LookRotation(face + Vector3.up * 0.7f) * Quaternion.Euler(90f, 0f, 0f), new Vector3(0.6f, 0.02f, 0.6f)));
                            }
                        }
                        else
                            for (int b = 0; b < 2; b++)
                                if (apt.Next() < 0.14f) // AC on the wall beside the window, on a bracket, with the wall stained under its drip
                                {
                                    float at = t + (b == 0 ? -bay : bay) + (apt.Next() < 0.5f ? -1f : 1f) * bay * 0.36f;
                                    B(acUnit, at, 0.18f, y + 0.45f, 0.8f, 0.55f, 0.32f);
                                    B(stain, at + 0.25f, 0.012f, Mathf.Max(y0, y - 1.1f), 0.12f, Mathf.Min(1.55f, y + 0.45f - y0), 0.02f);
                                }
                    }
                }
            }

            float top = y0 + upper;
            Box(trim, cx, top, cz, w + 0.25f, 0.4f, d + 0.25f); // eaves line
            if (apt.Next() < 0.55f)
            {
                // A hipped tiled roof as most Turkish apartments have, overhanging the walls by half a metre,
                // with a dark soffit under the overhang and a ridge of capping tiles.
                const float OVER = 0.5f;
                hipped.Add(apartments.Count - 1); hippedTop.Add(top);
                bool ridgeX = w > d;
                float span = (ridgeX ? d : w) + 2 * OVER, length = (ridgeX ? w : d) + 2 * OVER, rise = span * 0.26f;
                Box(soffit, cx, top + 0.34f, cz, w + 2 * OVER, 0.06f, d + 2 * OVER);
                Add(HipRoof(span, length, rise), Look.Get("RoofTiles"), Matrix4x4.TRS(ToUnity(cx, top + 0.4f, cz), Quaternion.Euler(0f, ridgeX ? 90f : 0f, 0f), Vector3.one));
                Add(HipRoof(span, length, rise, 0.015f, new Vector2(4f, 3f)), Look.Get("RoofGrime"), Matrix4x4.TRS(ToUnity(cx, top + 0.4f, cz), Quaternion.Euler(0f, ridgeX ? 90f : 0f, 0f), Vector3.one));
                // A grey gutter round the eaves, and two downpipes: down from the gutter, bent back to the wall,
                // then down the wall to the pavement.
                float gx = w / 2f + OVER - 0.06f, gz = d / 2f + OVER - 0.06f, gy = top + 0.28f;
                Box(gutter, cx, gy, cz - gz, w + 2 * OVER, 0.12f, 0.12f); Box(gutter, cx, gy, cz + gz, w + 2 * OVER, 0.12f, 0.12f);
                Box(gutter, cx - gx, gy, cz, 0.12f, 0.12f, d + 2 * OVER); Box(gutter, cx + gx, gy, cz, 0.12f, 0.12f, d + 2 * OVER);
                foreach (float sd in new[] { -1f, 1f })
                {
                    float px = cx + sd * (w / 2f - 0.6f), outer = cz + sd * gz, onWall = cz + sd * (d / 2f + 0.07f);
                    Box(gutter, px, gy - 0.4f, outer, 0.08f, 0.4f, 0.08f);
                    Box(gutter, px, gy - 0.48f, (outer + onWall) / 2f, 0.08f, 0.08f, Mathf.Abs(outer - onWall) + 0.08f);
                    Box(gutter, px, 0f, onWall, 0.09f, gy - 0.4f, 0.09f);
                }
                float ridge = length - span;
                Box(Look.Get("RoofTiles"), cx, top + 0.4f + rise - 0.1f, cz, ridgeX ? ridge : 0.3f, 0.22f, ridgeX ? 0.3f : ridge);
            }
            else
            {
                var roof = Look.Get("Roof");
                Box(roof, cx, top + 0.4f, cz, w - 0.2f, 0.2f, d - 0.2f);
                Box(trim, cx, top + 0.4f, cz - d / 2 + 0.12f, w, 0.9f, 0.24f); Box(trim, cx, top + 0.4f, cz + d / 2 - 0.12f, w, 0.9f, 0.24f);
                Box(trim, cx - w / 2 + 0.12f, top + 0.4f, cz, 0.24f, 0.9f, d); Box(trim, cx + w / 2 - 0.12f, top + 0.4f, cz, 0.24f, 0.9f, d);
                // Solar water heaters: a tilted collector facing south with its tank above.
                int n = 2 + Mathf.FloorToInt(apt.Next() * 4);
                for (int i = 0; i < n; i++)
                {
                    float sx = cx + (i - (n - 1) / 2f) * 2.6f, sz = cz + (apt.Next() - 0.5f) * (d * 0.4f);
                    var pos = ToUnity(sx, top + 1.2f, sz);
                    Add(Look.Cube, solarPanel, Matrix4x4.TRS(pos, Quaternion.Euler(-40f, 0f, 0f), new Vector3(1.1f, 0.06f, 2.0f)));
                    Add(Look.Cylinder, tankWhite, Matrix4x4.TRS(pos + new Vector3(0f, 0.75f, 0.75f), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.5f, 0.6f, 0.5f)));
                }
            }
        }

        /// <summary>Plaster with water streaks running down from the top, for balcony parapets.</summary>
        static Texture2D StreakTex(Color wall, int seed)
        {
            const int W = 128, H = 64;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            var px = new Color[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float streak = Mathf.PerlinNoise(x * 0.35f + seed, 0.5f) * Mathf.PerlinNoise(x * 0.09f + seed * 2, 3.3f);
                    float run = Mathf.Clamp01((y / (float)H) * 1.6f - 0.3f); // strongest just under the cap
                    var c = wall * (1f - 0.28f * streak * run - 0.05f * Mathf.PerlinNoise(x * 0.2f, y * 0.2f + seed));
                    c.a = 1f; px[y * W + x] = c;
                }
            t.SetPixels(px); t.Apply(true);
            return t;
        }

        /// <summary>A hipped roof, base span x length (across x, along z) centred on the origin, ridge along z at
        /// height rise; UVs in metres up each slope, so the tiles keep their size.</summary>
        /// <param name="lift">Moves each face out along its normal (for a dirt layer over the tiles).</param>
        /// <param name="uvScale">Divides the UVs (metres along, metres up the slope).</param>
        static Mesh HipRoof(float span, float length, float rise, float lift = 0f, Vector2 uvScale = default)
        {
            if (uvScale == default) uvScale = Vector2.one;
            float hs = span / 2, hl = length / 2, hr = Mathf.Max(0f, (length - span) / 2);
            Vector3 a = new Vector3(-hs, 0, -hl), b = new Vector3(hs, 0, -hl), c = new Vector3(hs, 0, hl), d = new Vector3(-hs, 0, hl);
            Vector3 p0 = new Vector3(0, rise, -hr), p1 = new Vector3(0, rise, hr);
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var n = new List<Vector3>(); var t = new List<int>();
            void Face(params Vector3[] q)
            {
                // Base edge q[0] -> q[1]; the rest above it.
                var along = (q[1] - q[0]).normalized;
                var normal = Vector3.Cross(q[1] - q[0], q[2] - q[0]).normalized;
                if (Vector3.Dot(normal, (q[0] + q[1]) / 2f - new Vector3(0, -rise, 0)) < 0f) normal = -normal; // outward
                int i0 = v.Count;
                foreach (var p in q)
                {
                    var rel = p - q[0];
                    float u = Vector3.Dot(rel, along), up = (rel - along * u).magnitude;
                    v.Add(p + normal * lift); uv.Add(new Vector2(u / uvScale.x, up / uvScale.y)); n.Add(normal);
                }
                for (int k = 1; k + 1 < q.Length; k++)
                {
                    var cross = Vector3.Cross(q[k] - q[0], q[k + 1] - q[0]);
                    // Unity's front face: the cross product of the first two edges points along the normal.
                    if (Vector3.Dot(cross, normal) > 0f) t.AddRange(new[] { i0, i0 + k, i0 + k + 1 });
                    else t.AddRange(new[] { i0, i0 + k + 1, i0 + k });
                }
            }
            Face(b, c, p1, p0); Face(d, a, p0, p1); // the long slopes
            Face(a, b, p0); Face(c, d, p1);         // the hipped ends
            var m = new Mesh { name = "Hip roof" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetNormals(n); m.SetTriangles(t, 0);
            m.RecalculateTangents();
            return m;
        }

        static Mesh gable;
        /// <summary>A gable roof 1 x 1 x 1: base from -0.5 to 0.5 across x and along z, ridge along z at the top.</summary>
        static Mesh Gable
        {
            get
            {
                if (gable != null) return gable;
                var v = new List<Vector3>(); var t = new List<int>();
                void Tri(Vector3 a, Vector3 b, Vector3 c) { int i = v.Count; v.Add(a); v.Add(b); v.Add(c); t.AddRange(new[] { i, i + 2, i + 1 }); } // wound to face outward
                void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(a, b, c); Tri(a, c, d); }
                Vector3 l0 = new Vector3(-0.5f, 0, -0.5f), l1 = new Vector3(-0.5f, 0, 0.5f), r0 = new Vector3(0.5f, 0, -0.5f), r1 = new Vector3(0.5f, 0, 0.5f);
                Vector3 p0 = new Vector3(0, 1, -0.5f), p1 = new Vector3(0, 1, 0.5f);
                Quad(l0, p0, p1, l1); Quad(r1, p1, p0, r0); // the two slopes
                Tri(l0, r0, p0); Tri(r1, l1, p1);           // the gable ends
                gable = new Mesh { name = "Gable" };
                gable.SetVertices(v); gable.SetTriangles(t, 0); gable.RecalculateNormals();
                return gable;
            }
        }

        /// <summary>Four walls without top or bottom; the texture repeats once per tileW across and tileH up.</summary>
        static Mesh FacadeBox(float w, float h, float d, float tileW, float tileH, float vStart)
        {
            float x = w / 2, z = d / 2;
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>(); var normals = new List<Vector3>();
            void Face(Vector3 a, Vector3 b, Vector3 n, float width)
            {
                int i = verts.Count;
                // Whole tiles across, so windows never get cut at a corner.
                float u = Mathf.Max(1f, Mathf.Round(width / tileW)), v0 = vStart, v1 = vStart + h / tileH;
                verts.Add(a); verts.Add(b); verts.Add(b + Vector3.up * h); verts.Add(a + Vector3.up * h);
                uvs.Add(new Vector2(0, v0)); uvs.Add(new Vector2(u, v0)); uvs.Add(new Vector2(u, v1)); uvs.Add(new Vector2(0, v1));
                for (int k = 0; k < 4; k++) normals.Add(n);
                tris.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }
            Face(new Vector3(-x, 0, -z), new Vector3(x, 0, -z), Vector3.back, w);
            Face(new Vector3(x, 0, -z), new Vector3(x, 0, z), Vector3.right, d);
            Face(new Vector3(x, 0, z), new Vector3(-x, 0, z), Vector3.forward, w);
            Face(new Vector3(-x, 0, z), new Vector3(-x, 0, -z), Vector3.left, d);
            var mesh = new Mesh { name = "Facade" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetNormals(normals); mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            return mesh;
        }

        void Tree(float x, float y, float z, float s)
        {
            if (treePrefabs.Length > 0)
            {
                var prefab = treePrefabs[Mathf.FloorToInt(rnd.Next() * treePrefabs.Length)];
                float h = SizeOf(prefab).size.y;
                var tree = Place(prefab, x, z, rnd.Next() * 360f, 8.5f * s / Mathf.Max(1f, h), y);
                // Leaf textures are pale yellow-green; in full sun they went neon. Darker, a little less yellow.
                foreach (var m in UseCopies(tree))
                {
                    string n = m.name.ToLowerInvariant();
                    const string BARK = "Color_bc3f4e0f84384ce1ae8269a8f4fc029c", MOSS = "Color_480afc1c0c9a49c6b94f2d8e61998c21";
                    if (m.HasProperty(BARK)) // bark materials are named by tree (Birch, Chestnut, Spruce), so go by the shader
                    {
                        // The trunks went mustard in full sun: darker, greyer bark and moss.
                        var barkTint = new Color(0.62f, 0.60f, 0.56f);
                        if (n.Contains("chestnut")) barkTint *= 0.72f; // its bark texture is the palest, and shone gold
                        m.SetColor(BARK, m.GetColor(BARK) * barkTint);
                        if (m.HasProperty(MOSS)) m.SetColor(MOSS, m.GetColor(MOSS) * new Color(0.55f, 0.58f, 0.50f));
                        continue;
                    }
                    const string LEAVES_COLOR = "Color_118e71b9c10c4eed91eea60a3ba568b1"; // the tree pack's "Leaves Color"
                    // By shader as well as by name: the chestnut's leaves are just "Chestnut_1..3", and were missed.
                    bool leafy = m.HasProperty(LEAVES_COLOR) || n.Contains("lea") || n.Contains("foliage") || n.Contains("single") || n.Contains("spruce") || n.Contains("willow") || n.Contains("flower") || n.Contains("vegetation");
                    if (!leafy) continue;
                    // Grey olive rather than a saturated green: plane and mulberry crowns in a Turkish street
                    // are dusty and greyish (critic, round 55).
                    var tint = new Color(0.47f, 0.50f, 0.37f);
                    if (n.StartsWith("chestnut")) tint *= 0.85f;
                    if (m.HasProperty(LEAVES_COLOR)) m.SetColor(LEAVES_COLOR, m.GetColor(LEAVES_COLOR) * tint);
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", m.GetColor("_BaseColor") * tint);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", m.GetColor("_Color") * tint);
                    if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", Mathf.Min(m.GetFloat("_Smoothness"), 0.25f));
                    // The pack's leaf "Ambient Occlusion" is 0.5: crowns in the shade went black. Leaves let light
                    // through, so a shaded crown is dark green: much less occlusion.
                    const string LEAF_AO = "Vector1_682f99ec21134f4fae0c96f53991898e";
                    if (m.HasProperty(LEAF_AO)) m.SetFloat(LEAF_AO, 0.9f);
                    // The pack clips its leaf cards at ~0.1, so the soft edges of every card drew solid: a dense
                    // lump with no sky through it. Clipped harder, the crown opens up.
                    const string LEAF_CLIP = "Vector1_7c4b0ab460c949e098609f36717c4248";
                    if (m.HasProperty(LEAF_CLIP)) m.SetFloat(LEAF_CLIP, Mathf.Max(m.GetFloat(LEAF_CLIP), 0.32f));
                }
                // Every tree its own shade of green: lighter or darker, yellower or greyer, by up to a tenth.
                // Twelve shared shades (four lightnesses, three warmths) rather than a property block per tree:
                // a block takes the renderer off the SRP batcher, and 7000 leaf renderers drawn the slow way,
                // in the view and three shadow cascades, held the frame rate near 30.
                {
                    const string LEAVES = "Color_118e71b9c10c4eed91eea60a3ba568b1";
                    float bright = 0.9f + rnd.Next() * 0.2f, warm = (rnd.Next() - 0.5f) * 0.12f;
                    int bi = Mathf.Clamp(Mathf.RoundToInt((bright - 0.9f) / 0.2f * 3f), 0, 3);
                    int wi = Mathf.Clamp(Mathf.RoundToInt((warm / 0.12f + 0.5f) * 2f), 0, 2);
                    float qb = 0.9f + bi * 0.2f / 3f, qw = (wi / 2f - 0.5f) * 0.12f;
                    var shift = new Color(qb * (1f + qw), qb, qb * (1f - qw * 1.5f), 1f);
                    foreach (var r in tree.GetComponentsInChildren<Renderer>())
                    {
                        var mats = r.sharedMaterials; bool changed = false;
                        for (int k = 0; k < mats.Length; k++)
                        {
                            if (mats[k] == null || !mats[k].HasProperty(LEAVES)) continue;
                            var key = (mats[k], bi * 3 + wi);
                            if (!leafShades.TryGetValue(key, out var shade))
                            {
                                shade = new Material(mats[k]) { name = mats[k].name + " shade " + key.Item2 };
                                shade.SetColor(LEAVES, mats[k].GetColor(LEAVES) * shift);
                                leafShades[key] = shade;
                            }
                            mats[k] = shade; changed = true;
                        }
                        if (changed) r.sharedMaterials = mats;
                    }
                }
                return;
            }
            var bark = Look.Get("Bark");
            var leaves = Look.Get(rnd.Next() < 0.5f ? "Leaves" : "Leaves2");
            float trunk = (2.2f + rnd.Next() * 0.8f) * s;
            Add(Look.Trunk, bark, Matrix4x4.TRS(ToUnity(x, y, z), Quaternion.Euler(0, rnd.Next() * 360f, 0), new Vector3(0.32f * s, trunk, 0.32f * s)));
            int blobs = 5 + Mathf.FloorToInt(rnd.Next() * 4);
            for (int n = 0; n < blobs; n++)
            {
                float ang = rnd.Next() * Mathf.PI * 2, rad = (n == 0 ? 0f : 0.6f + rnd.Next() * 0.9f) * s;
                float oy = trunk + (0.9f + rnd.Next() * 1.6f) * s + (n == 0 ? 0.8f * s : 0f);
                float r = (n == 0 ? 2.6f : 1.3f + rnd.Next() * 0.9f) * s;
                var mesh = Look.Canopy(Mathf.FloorToInt(rnd.Next() * 3));
                Add(mesh, leaves, Matrix4x4.TRS(ToUnity(x + Mathf.Cos(ang) * rad, y + oy, z + Mathf.Sin(ang) * rad),
                    Quaternion.Euler(rnd.Next() * 30f, rnd.Next() * 360f, 0), new Vector3(r, r * 0.8f, r)));
            }
        }

        void BuildOutskirts(float span)
        {
            for (int n = 0; n < (treePrefabs.Length > 0 ? 320 : 700); n++)
            {
                float x = -EXT + rnd.Next() * span, z = -EXT + rnd.Next() * span;
                bool outside = x < -12 || x > CITY + 12 || z < -12 || z > CITY + 12;
                bool ring = x > -PITCH - 2 && x < CITY + PITCH + 2 && z > -PITCH - 2 && z < CITY + PITCH + 2; // the edge blocks
                if (ring) outside = false;
                bool clear = outside;
                for (int k = 0; k < N_ROADS && clear; k++)
                    if (Mathf.Abs(x - RoadPos(k)) < HALF + 3 || Mathf.Abs(z - RoadPos(k)) < HALF + 3) clear = false;
                if (clear) Tree(x, 0f, z, 0.9f + rnd.Next() * 0.9f);
            }
        }

        void BuildStreetLamps()
        {
            var metal = Look.Get("Metal");
            var lamp = Look.Get("LampOn");
            for (int i = 0; i < N_ROADS - 1; i++)
                for (int k = 0; k < N_ROADS; k++)
                {
                    float r = RoadPos(k);
                    for (float s = RoadPos(i) + HALF + 12f; s < RoadPos(i + 1) - HALF - 8f; s += 24f)
                        foreach (int side in new[] { -1, 1 })
                        {
                            // On both kinds of road: posts just past the kerb, arms reaching over the lane.
                            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                            {
                                float px = axis == Axis.NS ? r + side * (HALF + 0.8f) : s;
                                float pz = axis == Axis.NS ? s : r + side * (HALF + 0.8f);
                                float ax = axis == Axis.NS ? -side : 0, az = axis == Axis.NS ? 0 : -side;
                                Box(metal, px, 0f, pz, 0.16f, 8f, 0.16f);
                                Solid(px, pz, 0.3f, 0.3f);
                                Box(metal, px + ax * 1.1f, 7.9f, pz + az * 1.1f, axis == Axis.NS ? 2.2f : 0.12f, 0.1f, axis == Axis.NS ? 0.12f : 2.2f);
                                Box(lamp, px + ax * 2.1f, 7.78f, pz + az * 2.1f, axis == Axis.NS ? 0.7f : 0.3f, 0.12f, axis == Axis.NS ? 0.3f : 0.7f);
                                streetLamps.Add(new Light2Pos { pos = ToUnity(px + ax * 2.1f, 7.6f, pz + az * 2.1f) });
                            }
                        }
                }
        }

        // Turkish street names: the long streets are avenues (Cad.), the cross streets streets (Sk.); green
        // signs with "Maple St" read as an American town (critic, round 58).
        static readonly string[] NsNames = { "Cumhuriyet Cad.", "Gazi Cad.", "İnönü Cad.", "İstasyon Cad.", "Hürriyet Cad.", "Barış Cad." };
        static readonly string[] EwNames = { "Ihlamur Sk.", "Çınar Sk.", "Lale Sk.", "Menekşe Sk.", "Gül Sk.", "Papatya Sk." };
        static readonly string[] Quarters = { "Yıldız Mah.", "Bahçelievler Mah.", "Kültür Mah." };
        static readonly Dictionary<string, Material> signs = new Dictionary<string, Material>();
        static Material signBack;
        /// <summary>Bare aluminium, for the backs of signs.</summary>
        static Material SignBack => signBack != null ? signBack : signBack = Look.Solid("Sign back", new Color(0.42f, 0.43f, 0.45f), 0.3f, 0.6f);

        /// <summary>A Turkish street-name sign: navy with a white border, the street's name in white and the
        /// quarter (mahalle) under it in small letters.</summary>
        static Material StreetSign(string name)
        {
            if (signs.TryGetValue(name, out var m) && m != null) return m;
            var white = new Color(0.94f, 0.95f, 0.94f);
            string quarter = Quarters[name.Length % Quarters.Length];
            var tex = Labels.Render(name, 1.7f, 0.42f, 512, white, s =>
            {
                s.Rect(0f, 0f, 1.64f, 0.36f, new Color(0.10f, 0.20f, 0.45f));
                s.Text(name, 0f, 0.045f, 0.16f, white);
                s.Text(quarter, 0f, -0.115f, 0.075f, white, false);
            });
            m = Look.Solid("Street sign " + name, Color.white, 0.35f);
            m.SetTexture("_BaseMap", tex);
            return signs[name] = m;
        }

        /// <summary>Far-off towers past the outskirts, so the city does not end at an empty horizon.</summary>
        /// <summary>A ring of low blocks round the city, so it does not end in open grass behind the last
        /// street. Drawn from its own random stream, so the city inside stays as it was.</summary>
        void BuildEdge()
        {
            var keep = rnd;
            rnd = new Rng(4421);
            var curb = Look.Get("Curb"); var concrete = Look.Get("Concrete"); var roof = Look.Get("Roof");
            var trees = new List<Vector3>();
            for (int i = -1; i < N_ROADS; i++)
                for (int j = -1; j < N_ROADS; j++)
                {
                    if (i >= 0 && i < N_ROADS - 1 && j >= 0 && j < N_ROADS - 1) continue; // inside the city
                    float cx = RoadPos(i) + HALF + BLOCK / 2, cz = RoadPos(j) + HALF + BLOCK / 2;
                    Box(curb, cx, 0f, cz, BLOCK, 0.16f, BLOCK);
                    Slab(concrete, cx, 0f, cz, BLOCK - 0.3f, 0.17f, BLOCK - 0.3f);
                    float Low() => 8f + rnd.Next() * 12f;
                    if (rnd.Next() < 0.5f)
                        foreach (int sx in new[] { -1, 1 })
                            foreach (int sz in new[] { -1, 1 })
                                Building(cx + sx * 13.5f, cz + sz * 13.5f, 19f + rnd.Next() * 4f, 19f + rnd.Next() * 4f, Low(), roof);
                    else
                    {
                        float lng = 46f + rnd.Next() * 5f, shrt = 20f + rnd.Next() * 3f;
                        bool alongX = rnd.Next() < 0.5f;
                        foreach (int s in new[] { -1, 1 })
                            if (alongX) Building(cx, cz + s * 13.5f, lng, shrt, Low(), roof);
                            else Building(cx + s * 13.5f, cz, shrt, lng, Low(), roof);
                    }
                    for (float t = -BLOCK / 2 + 9f; t <= BLOCK / 2 - 9f; t += 12f)
                    {
                        float e = BLOCK / 2 - 1.6f;
                        StreetTree(trees, cx + t, cz - e, true); StreetTree(trees, cx + t, cz + e, true);
                        StreetTree(trees, cx - e, cz + t, false); StreetTree(trees, cx + e, cz + t, false);
                    }
                    Furniture(trees, cx, cz);
                }
            foreach (var t in trees) { Tree(t.x, t.y, t.z, 0.7f + treeRng.Next() * 0.65f); Solid(t.x, t.z, 0.5f, 0.5f); }
            rnd = keep;
        }

        /// <summary>A belt of woodland round the city, past its outer blocks, with gaps where the roads run
        /// out: it closes off the bare ground and buries the feet of the far blocks.</summary>
        void BuildTreeline()
        {
            var r = new Rng(4519);
            // Dark, matt and varied: the street trees' bright leaf colour turned the belt into lime balls in the sun.
            var crowns = new[] { Look.Solid("Woodland 0", new Color(0.07f, 0.11f, 0.05f), 0.04f), Look.Solid("Woodland 1", new Color(0.10f, 0.13f, 0.06f), 0.04f), Look.Solid("Woodland 2", new Color(0.09f, 0.10f, 0.06f), 0.04f) };
            var under = Look.Solid("Undergrowth", new Color(0.06f, 0.07f, 0.04f), 0.05f);
            float lo = RoadPos(0) - PITCH - 28f, hi = RoadPos(N_ROADS - 1) + PITCH + 28f;
            for (int side = 0; side < 4; side++)
                for (float t = lo - 20f; t < hi + 20f; t += 5f + r.Next() * 4f)
                {
                    bool road = false;
                    for (int k = 0; k < N_ROADS; k++) if (Mathf.Abs(t - RoadPos(k)) < HALF + 4f) road = true;
                    if (road) continue;
                    float depth = (side % 2 == 0 ? lo : hi) + (side % 2 == 0 ? -1f : 1f) * r.Next() * 12f;
                    float x = side < 2 ? depth : t, z = side < 2 ? t : depth;
                    float h = 7f + r.Next() * 7f, wd = 7f + r.Next() * 5f;
                    Add(Look.Sphere, crowns[Mathf.FloorToInt(r.Next() * 3f) % 3], Matrix4x4.TRS(ToUnity(x, h * 0.62f, z), Quaternion.Euler(0f, r.Next() * 360f, 0f), new Vector3(wd, h * 0.8f, wd * (0.8f + r.Next() * 0.4f))));
                    Box(under, x, 0f, z, wd * 0.8f, h * 0.35f, wd * 0.8f);
                }
        }

        void BuildSkyline(float mid)
        {
            var r = new Rng(4242);
            for (int side = 0; side < 4; side++)
                for (float t = -680f; t < 680f; t += 26f + r.Next() * 34f)
                {
                    float depth = 560f + r.Next() * 140f;
                    float w = 24f + r.Next() * 36f, d = 24f + r.Next() * 36f;
                    float h = 16f + r.Next() * r.Next() * 95f;
                    float x = side < 2 ? mid + (side == 0 ? depth : -depth) : mid + t;
                    float z = side < 2 ? mid + t : mid + (side == 2 ? depth : -depth);
                    // Windowed facades like the city's own; fog fades them into the haze.
                    // Most of them flats, as round any Turkish town: the apartment walls (four windows a floor,
                    // high contrast) read as windows even through the haze, where the office facades went flat.
                    float pick = r.Next();
                    bool flats = h <= 50f && pick < 0.7f;
                    var facade = h > 50f ? Look.Get("Tower") : flats ? Look.Get("Apt" + Mathf.FloorToInt(pick / 0.7f * 6f) % 6) : facades[Mathf.FloorToInt(r.Next() * facades.Count)];
                    Add(flats ? FacadeBox(w, h, d, 13.2f, 12f, 0f) : FacadeBox(w, h, d, 16f, 14f, 0f), facade, Matrix4x4.Translate(ToUnity(x, 0f, z)));
                    Box(Look.Get("Roof"), x, h, z, w, 0.4f, d);
                }
        }

        /// <summary>A grey post at (x, z) with sign faces stacked up it, the lowest one's lower edge 2.2 m up, facing
        /// traffic coming along (dx, dz). Solid to the cars.</summary>
        void SignPost(float x, float z, float dx, float dz, params (Material face, float size)[] stack)
        {
            var post = Look.Get("Metal");
            // The lowest face's lower edge 2.2 m up; a plate (wider than tall) only as tall as its shape.
            float y = 2.2f;
            foreach (var f in stack) y += f.size * TrafficSigns.Aspect(f.face) + 0.05f;
            Box(post, x, 0f, z, 0.07f, y - 0.1f, 0.07f);
            Solid(x, z, 0.2f, 0.2f);
            y = 2.2f;
            foreach (var f in stack)
            {
                float h = f.size * TrafficSigns.Aspect(f.face);
                var at = ToUnity(x, y + h / 2f, z);
                Add(Look.Quad, f.face, Matrix4x4.TRS(at + Facing(-dx, -dz) * new Vector3(0f, 0f, 0.05f), Facing(dx, dz), new Vector3(f.size, h, 1f)));
                Add(Look.Quad, TrafficSigns.Back(f.face), Matrix4x4.TRS(at + Facing(-dx, -dz) * new Vector3(0f, 0f, 0.04f), Facing(-dx, -dz), new Vector3(f.size, h, 1f)));
                y += h + 0.05f;
            }
        }

        /// <summary>Speed limits at the start of each block along each road (a 30 under a school crossing triangle
        /// where a school is, 50 elsewhere), and no parking by the zebras, on the driver's right by the kerb.</summary>
        static Mesh triangle;
        /// <summary>A flat triangle, point at +z, base 1 wide at -z (for paint).</summary>
        static Mesh Triangle()
        {
            if (triangle != null) return triangle;
            triangle = new Mesh { name = "Triangle" };
            triangle.SetVertices(new List<Vector3> { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) });
            triangle.SetNormals(new List<Vector3> { Vector3.up, Vector3.up, Vector3.up });
            triangle.SetUVs(0, new List<Vector2> { Vector2.zero, new Vector2(0.5f, 1f), Vector2.right });
            triangle.SetTriangles(new[] { 0, 1, 2 }, 0);
            return triangle;
        }

        /// <summary>A thin painted strip from (ax, az) to (bx, bz), w wide.</summary>
        void Strip(Material m, float ax, float az, float bx, float bz, float w, float y = 0.021f)
        {
            float dx = bx - ax, dz = bz - az, len = Mathf.Sqrt(dx * dx + dz * dz);
            Add(Look.Cube, m, Matrix4x4.TRS(ToUnity((ax + bx) / 2f, y, (az + bz) / 2f), Facing(dx, dz), new Vector3(w, 0.01f, len)));
        }

        /// <summary>The roundabout's paint, each way in: a dashed YOL VER line where the stop line would be, a YOL VER
        /// triangle on the lane before it; the inner lane's end hatched from LANE_END up to the line, with a solid
        /// edge, and an arrow bent to the right in it before.</summary>
        void RoundPaint(Material white)
        {
            var c = Round.Centre;
            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                foreach (int dir in new[] { 1, -1 })
                {
                    var f = axis == Axis.NS ? new Vector2(0f, dir) : new Vector2(dir, 0f);
                    var rt = new Vector2(-f.y, f.x);
                    Vector2 P(float lat, float along) => c + rt * lat + f * along;
                    // The give-way line: dashes 0.6 m, gaps 0.4, across the lanes coming in.
                    for (float l = 0.3f; l + 0.5f <= HALF - 0.2f; l += 1f)
                    {
                        var a = P(l, -STOP_DIST); var b = P(l + 0.6f, -STOP_DIST);
                        Strip(white, a.x, a.y, b.x, b.y, 0.4f);
                    }
                    // The YOL VER triangle in the kerb lane, point towards the driver, long for the low angle it is seen at.
                    {
                        var tip = P(LANE_OFFSETS[1], -STOP_DIST - 9f); var bl = P(LANE_OFFSETS[1] - 0.75f, -STOP_DIST - 4f); var br = P(LANE_OFFSETS[1] + 0.75f, -STOP_DIST - 4f);
                        Strip(white, tip.x, tip.y, bl.x, bl.y, 0.22f); Strip(white, tip.x, tip.y, br.x, br.y, 0.22f); Strip(white, bl.x, bl.y, br.x, br.y, 0.22f);
                    }
                    // The inner lane's end: its edge solid, the lane hatched with slanting bars.
                    {
                        var a = P(3.5f, -Round.LANE_END - 2f); var b = P(3.5f, -STOP_DIST);
                        Strip(white, a.x, a.y, b.x, b.y, 0.15f);
                        for (float al = -Round.LANE_END + 1.5f; al < -STOP_DIST - 1f; al += 2.2f)
                        {
                            var s0 = P(0.45f, al - 1.4f); var s1 = P(3.2f, al + 1.4f);
                            Strip(white, s0.x, s0.y, s1.x, s1.y, 0.35f);
                        }
                        // The arrow: a shaft, then a slant to the right, and its head.
                        float a0 = -Round.LANE_END - 18f;
                        var q0 = P(1.75f, a0); var q1 = P(1.75f, a0 + 3.2f); var q2 = P(3.0f, a0 + 5.2f);
                        Strip(white, q0.x, q0.y, q1.x, q1.y, 0.22f); Strip(white, q1.x, q1.y, q2.x, q2.y, 0.22f);
                        var head = P(3.25f, a0 + 5.6f); var dirv = (q2 - q1).normalized;
                        Add(Triangle(), white, Matrix4x4.TRS(ToUnity(head.x, 0.021f, head.y), Facing(dirv.x, dirv.y), new Vector3(0.9f, 1f, 1.1f)));
                    }
                }
        }

        /// <summary>The roundabout's island: a kerb painted red and white, grass and flowers in it, a young tree in
        /// the middle, and a blue roundabout sign at its edge facing each way in.</summary>
        void BuildRound()
        {
            var c = Round.Centre;
            var red = Look.Solid("Kerb red", new Color(0.62f, 0.08f, 0.07f), 0.25f);
            var white = Look.Solid("Kerb white", new Color(0.86f, 0.86f, 0.84f), 0.25f);
            const int SEG = 28;
            for (int k = 0; k < SEG; k++)
            {
                float a = (k + 0.5f) * Mathf.PI * 2f / SEG;
                float px = c.x + Mathf.Cos(a) * (Round.ISLAND - 0.16f), pz = c.y + Mathf.Sin(a) * (Round.ISLAND - 0.16f);
                Add(Look.Cube, k % 2 == 0 ? red : white, Matrix4x4.TRS(ToUnity(px, 0.11f, pz), Facing(-Mathf.Sin(a), Mathf.Cos(a)),
                    new Vector3(0.32f, 0.22f, 2f * Mathf.PI * Round.ISLAND / SEG + 0.02f)));
            }
            Add(Look.Cylinder, Look.Get("Grass"), Matrix4x4.TRS(ToUnity(c.x, 0.1f, c.y), Quaternion.identity, new Vector3(2f * (Round.ISLAND - 0.3f), 0.1f, 2f * (Round.ISLAND - 0.3f))));
            // Flowers in a ring: small round clumps in red, yellow and violet, some leaves under them.
            var colours = new[] { new Color(0.75f, 0.1f, 0.12f), new Color(0.9f, 0.72f, 0.1f), new Color(0.5f, 0.2f, 0.6f), new Color(0.92f, 0.9f, 0.88f) };
            var mats = new Material[colours.Length];
            for (int k = 0; k < colours.Length; k++) mats[k] = Look.Solid("Flowers " + k, colours[k], 0.2f);
            var leaves = Look.Get("Leaves");
            for (int k = 0; k < 40; k++)
            {
                float a = k * 2.399f, r = 1.0f + 0.95f * ((k * 37) % 11) / 10f;
                float px = c.x + Mathf.Cos(a) * r, pz = c.y + Mathf.Sin(a) * r, sz = 0.22f + 0.1f * ((k * 13) % 5) / 4f;
                Add(Look.Sphere, leaves, Matrix4x4.TRS(ToUnity(px, 0.22f, pz), Quaternion.identity, new Vector3(sz * 1.3f, sz * 0.7f, sz * 1.3f)));
                Add(Look.Sphere, mats[(k / 3) % mats.Length], Matrix4x4.TRS(ToUnity(px, 0.3f, pz), Quaternion.identity, new Vector3(sz, sz * 0.55f, sz)));
            }
            Tree(c.x + 1.0f, 0.2f, c.y + 0.8f, 0.4f);
            // A lighting mast in the middle, four heads reaching out over the ring (lit at night like the street's).
            {
                var metal = Look.Get("Metal"); var lampOn = Look.Get("LampOn");
                Box(metal, c.x - 0.4f, 0.2f, c.y - 0.4f, 0.2f, 10f, 0.2f);
                foreach (var (ox, oz) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) })
                {
                    float hx = c.x - 0.4f + ox * 1.6f, hz = c.y - 0.4f + oz * 1.6f;
                    Box(metal, c.x - 0.4f + ox * 0.8f, 10.05f, c.y - 0.4f + oz * 0.8f, ox != 0f ? 1.6f : 0.1f, 0.1f, oz != 0f ? 1.6f : 0.1f);
                    Box(lampOn, hx, 9.95f, hz, 0.5f, 0.12f, 0.5f);
                    streetLamps.Add(new Light2Pos { pos = ToUnity(hx, 9.8f, hz) });
                }
            }
            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                foreach (int dir in new[] { 1, -1 })
                {
                    float dx = axis == Axis.NS ? 0 : dir, dz = axis == Axis.NS ? dir : 0;
                    // At the island's edge towards that way in, a little to its side (facing the cars coming in).
                    float px = c.x - dx * (Round.ISLAND - 0.5f) + dz * 0.6f, pz = c.y - dz * (Round.ISLAND - 0.5f) - dx * 0.6f;
                    var post = Look.Get("Metal");
                    Box(post, px, 0f, pz, 0.06f, 1.25f, 0.06f);
                    var at = ToUnity(px, 1.55f, pz);
                    Add(Look.Quad, TrafficSigns.Roundabout, Matrix4x4.TRS(at + Facing(-dx, -dz) * new Vector3(0f, 0f, 0.04f), Facing(dx, dz), new Vector3(0.6f, 0.6f, 1f)));
                    Add(Look.Quad, TrafficSigns.Back(TrafficSigns.Roundabout), Matrix4x4.TRS(at + Facing(-dx, -dz) * new Vector3(0f, 0f, 0.03f), Facing(-dx, -dz), new Vector3(0.6f, 0.6f, 1f)));
                }
        }

        void BuildTrafficSigns()
        {
            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                for (int road = 0; road < N_ROADS; road++)
                    for (int span = 0; span < N_ROADS - 1; span++)
                        foreach (int dir in new[] { 1, -1 })
                        {
                            float dx = axis == Axis.NS ? 0 : dir, dz = axis == Axis.NS ? dir : 0;
                            float rx = -dz, rz = dx;
                            float side = HALF + 0.6f, r = RoadPos(road);
                            (float x, float z) At(float s) => axis == Axis.NS ? (r + rx * side, s) : (s, r + rz * side);
                            float s0 = dir > 0 ? RoadPos(span) + SIGN_AT : RoadPos(span + 1) - SIGN_AT;
                            var p = At(s0);
                            if (School(axis, road, span)) SignPost(p.x, p.z, dx, dz, (TrafficSigns.Limit(30), 0.6f), (TrafficSigns.School, 0.9f));
                            else SignPost(p.x, p.z, dx, dz, (TrafficSigns.Limit(50), 0.6f));
                            if (MidZebra(axis, road, span))
                            {
                                var q = At(ZebraPos(span) - dir * 8f);
                                SignPost(q.x, q.z, dx, dz, (TrafficSigns.ParkPlate, 0.6f), (TrafficSigns.NoParking, 0.6f));
                            }
                        }
        }

        void BuildSignals()
        {
            var dark = Look.Get("Metal");
            float c = HALF + 1f, far = HALF + 1.5f;
            for (int i = 0; i < N_ROADS; i++)
                for (int j = 0; j < N_ROADS; j++)
                {
                    float x = RoadPos(i), z = RoadPos(j);
                    foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                        foreach (int dir in new[] { 1, -1 })
                        {
                            float dx = axis == Axis.NS ? 0 : dir, dz = axis == Axis.NS ? dir : 0;
                            float rx = -dz, rz = dx; // the approaching driver's right-hand side
                            // The roundabout: YOL VER under its blue sign at each line, and its warning further back.
                            if (Round.At(i, j))
                            {
                                float back = STOP_DIST + 0.3f, out_ = HALF + 0.6f;
                                SignPost(x - dx * back + rx * out_, z - dz * back + rz * out_, dx, dz, (TrafficSigns.YolVer, 0.9f), (TrafficSigns.Roundabout, 0.7f));
                                float warn = Round.LANE_END + 24f;
                                SignPost(x - dx * warn + rx * out_, z - dz * warn + rz * out_, dx, dz, (TrafficSigns.RoundaboutAhead, 0.9f));
                                continue;
                            }
                            // No lights here: a DUR or YOL VER sign for the side road, the main road's diamond for it.
                            int u = Signals.UnlitIndex(i, j);
                            if (u >= 0)
                            {
                                var face = Signals.UNLIT[u].major == axis ? TrafficSigns.MainRoad : Signals.UNLIT[u].dur ? TrafficSigns.Dur : TrafficSigns.YolVer;
                                // At the stop line on the kerb, before the crossing (at the corner it stood past it).
                                float back = STOP_DIST + 0.3f, out_ = HALF + 0.6f;
                                float sx = x - dx * back + rx * out_, sz = z - dz * back + rz * out_;
                                SignPost(sx, sz, dx, dz, (face, Signals.UNLIT[u].major == axis ? 0.75f : 0.9f));
                                continue;
                            }
                            var lamps = new List<(float x, float y, float z, float r)>[3];
                            for (int n = 0; n < 3; n++) lamps[n] = new List<(float, float, float, float)>();

                            // Post on the near-right corner.
                            float px = x - dx * c + rx * c, pz = z - dz * c + rz * c;
                            Box(dark, px, 0f, pz, 0.18f, 5.6f, 0.18f);
                            Solid(px, pz, 0.3f, 0.3f);
                            Box(dark, px, 4.4f, pz, 0.4f, 1.2f, 0.3f);
                            for (int n = 0; n < 3; n++) lamps[n].Add((px - dx * 0.17f, 5.38f - n * 0.38f, pz - dz * 0.17f, 0.14f));

                            // Mast on the far-right corner with an arm and two big heads over the lanes.
                            float mx = x + dx * far + rx * c, mz = z + dz * far + rz * c;
                            Box(dark, mx, 0f, mz, 0.3f, 8f, 0.3f);
                            Solid(mx, mz, 0.4f, 0.4f);
                            float armLen = c + 1f;
                            float ax = x + dx * far + rx * (c - armLen / 2 + 0.5f), az = z + dz * far + rz * (c - armLen / 2 + 0.5f);
                            Box(dark, ax, 7.78f, az, Mathf.Abs(rx) > 0.5f ? armLen + 1f : 0.16f, 0.16f, Mathf.Abs(rz) > 0.5f ? armLen + 1f : 0.16f);
                            foreach (float off in LANE_OFFSETS)
                            {
                                float hx = x + dx * far + rx * off, hz = z + dz * far + rz * off;
                                Add(Look.Cube, dark, Matrix4x4.TRS(ToUnity(hx, 6.35f, hz), Facing(-dx, -dz), new Vector3(0.38f, 1.08f, 0.26f)));
                                Add(Look.Cube, dark, Matrix4x4.TRS(ToUnity(hx, 6.35f, hz) - Facing(-dx, -dz) * new Vector3(0, 0, 0.05f), Facing(-dx, -dz), new Vector3(0.6f, 1.3f, 0.03f))); // backplate
                                Add(Look.Cube, dark, Matrix4x4.TRS(ToUnity(hx, 7.3f, hz), Quaternion.identity, new Vector3(0.05f, 0.8f, 0.05f))); // hanger
                                for (int n = 0; n < 3; n++) lamps[n].Add((hx - dx * 0.14f, 6.68f - n * 0.335f, hz - dz * 0.14f, 0.12f));
                            }

                            // A street-name sign on the arm, between the two heads: the name of the road ahead.
                            string street = axis == Axis.NS ? EwNames[j] : NsNames[i];
                            float sx2 = x + dx * far + rx * 3.5f, sz2 = z + dz * far + rz * 3.5f;
                            Add(Look.Quad, StreetSign(street), Matrix4x4.TRS(ToUnity(sx2, 7.42f, sz2) + Facing(-dx, -dz) * new Vector3(0, 0, 0.02f), Facing(dx, dz), new Vector3(1.7f, 0.42f, 1f)));
                            Add(Look.Cube, SignBack, Matrix4x4.TRS(ToUnity(sx2, 7.42f, sz2), Facing(dx, dz), new Vector3(1.72f, 0.44f, 0.04f)));
                            // Printed on both faces, as real arm signs are: the bare back read as a blank grey board.
                            Add(Look.Quad, StreetSign(street), Matrix4x4.TRS(ToUnity(sx2, 7.42f, sz2) - Facing(-dx, -dz) * new Vector3(0, 0, 0.03f), Facing(-dx, -dz), new Vector3(1.7f, 0.42f, 1f)));

                            // A visor over each lamp: a hood and two cheeks standing out towards the driver, as every
                            // real signal has; the bare lamps on a flat box read as a toy (critic, round 60).
                            bool across = axis == Axis.NS; // the lamp face runs along x for a north-south approach
                            foreach (var group in lamps)
                                foreach (var l in group)
                                {
                                    float wide = 2f * l.r + 0.08f, deep = 0.24f;
                                    float ox = l.x - dx * (deep / 2f - 0.02f), oz = l.z - dz * (deep / 2f - 0.02f);
                                    Box(dark, ox, l.y + l.r + 0.01f, oz, across ? wide : deep, 0.025f, across ? deep : wide);
                                    foreach (float s in new[] { -1f, 1f })
                                    {
                                        float cx2 = ox + (across ? s * (l.r + 0.03f) : 0f), cz2 = oz + (across ? 0f : s * (l.r + 0.03f));
                                        Box(dark, cx2, l.y, cz2, across ? 0.02f : deep, l.r + 0.02f, across ? deep : 0.02f);
                                    }
                                }

                            var sig = new SignalLamps { i = i, j = j, axis = axis };
                            sig.red = LampGroup(lamps[0], -dx, -dz, "Red");
                            sig.yellow = LampGroup(lamps[1], -dx, -dz, "Yellow");
                            sig.green = LampGroup(lamps[2], -dx, -dz, "Green");
                            signals.Add(sig);
                        }
                }
        }

        /// <summary>One mesh for an approach's lamps of one colour, facing the approaching driver.</summary>
        Renderer LampGroup(List<(float x, float y, float z, float r)> lamps, float fx, float fz, string colour)
        {
            var parts = new List<CombineInstance>();
            foreach (var l in lamps)
            {
                var m = Matrix4x4.TRS(ToUnity(l.x, l.y, l.z), Facing(fx, fz), new Vector3(l.r * 2f, l.r * 2f, 0.08f));
                parts.Add(new CombineInstance { mesh = Look.Cylinder, transform = m * Matrix4x4.Rotate(Quaternion.Euler(90, 0, 0)) });
            }
            var mesh = new Mesh { name = "Lamps" + colour };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            var go = new GameObject("Lamps " + colour);
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Look.Get("LampOff");
            mr.shadowCastingMode = ShadowCastingMode.Off;
            return mr;
        }

        public void UpdateSignals(float t)
        {
            var off = Look.Get("LampOff");
            foreach (var s in signals)
            {
                Light state = Signals.State(s.i, s.j, s.axis, t);
                if (state == s.last) continue;
                s.last = state;
                s.red.sharedMaterial = state == Light.Red ? Look.Get("LampRed") : off;
                s.yellow.sharedMaterial = state == Light.Yellow ? Look.Get("LampYellow") : off;
                s.green.sharedMaterial = state == Light.Green ? Look.Get("LampGreen") : off;
            }
        }
    }
}
