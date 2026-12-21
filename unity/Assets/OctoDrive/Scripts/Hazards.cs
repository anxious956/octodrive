// What stands in the road on a random day, drawn: roadworks closing a lane (a warning sign, a taper of cones,
// an arrow board, a red and white barrier, a pit, a heap of earth and a worker) and vans double-parked in the kerb lane with
// their hazard lights blinking. Where they are and how the traffic gets round them is in SimCore (Traffic.blockers).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OctoDrive
{
    public class Hazards
    {
        readonly List<Renderer> flashers = new List<Renderer>();
        readonly GameObject root;
        static Material cone, band, white, red, dirt, pit, vest, van, glass, tyre, flashOn, flashOff;

        static void Mats()
        {
            if (cone != null) return;
            cone = Look.Solid("Cone", new Color(1f, 0.33f, 0.05f), 0.45f);
            band = Look.Solid("Cone band", new Color(0.92f, 0.92f, 0.9f), 0.7f);
            white = Look.Solid("Barrier white", new Color(0.9f, 0.9f, 0.88f), 0.5f);
            red = Look.Solid("Barrier red", new Color(0.75f, 0.06f, 0.05f), 0.5f);
            dirt = Look.Solid("Dug earth", new Color(0.24f, 0.18f, 0.13f), 0.1f);
            pit = Look.Solid("Pit", new Color(0.05f, 0.04f, 0.035f), 0.05f);
            vest = Look.Solid("Work vest", new Color(1f, 0.42f, 0.05f), 0.35f);
            van = Look.Solid("Van paint", new Color(0.88f, 0.89f, 0.9f), 0.55f, 0.1f);
            glass = Look.Solid("Van glass", new Color(0.05f, 0.06f, 0.07f), 0.9f);
            tyre = Look.Solid("Van tyre", new Color(0.04f, 0.04f, 0.04f), 0.2f);
            flashOn = Look.Get("LampYellow"); flashOff = Look.Get("LampOff");
        }

        public Hazards(Transform parent, List<Npc> blockers)
        {
            Mats();
            root = new GameObject("Road hazards");
            root.transform.SetParent(parent, false);
            foreach (var b in blockers)
            {
                var go = new GameObject(b.kind == Npc.WORKS ? "Roadworks" : "Double-parked van");
                go.transform.SetParent(root.transform, false);
                go.transform.SetPositionAndRotation(World.ToUnity(b.x, 0f, b.z), World.Yaw(b.heading));
                if (b.kind == Npc.WORKS) Works(go, b); else Van(go);
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;
            }
        }

        static GameObject Part(GameObject parent, Mesh mesh, Material m, float x, float y, float z, float sx, float sy, float sz)
            => Look.Part(parent, mesh, m, new Vector3(x, y, z), new Vector3(sx, sy, sz));

        /// <summary>A traffic cone, 0.75 m: orange, two white bands, a black square foot.</summary>
        static void Cone(GameObject parent, float x, float z)
        {
            Part(parent, Look.Cube, tyre, x, 0.02f, z, 0.38f, 0.04f, 0.38f);
            float[] r = { 0.15f, 0.125f, 0.10f, 0.075f, 0.05f, 0.03f };
            for (int i = 0; i < r.Length; i++)
                Part(parent, Look.Cylinder, i == 2 || i == 4 ? band : cone, x, 0.04f + 0.12f * i + 0.06f, z, r[i] * 2f, 0.06f, r[i] * 2f);
        }

        // Local space: z along the lane (forward = the way the lane's traffic goes), x across it. The simulator
        // mirrors x into Unity, so the open lane's side is found from the road, not assumed.
        // As a Turkish street works closure, coming up to it: a "road works" sign well before, then a taper of
        // cones from the closed lane's outer edge across to its open-side edge, a flashing arrow board, the
        // barrier, and behind it the dig: a dark pit, a heap of earth, a worker in an orange vest. All of it
        // inside the box the traffic keeps out of (Npc.halfL), the sign before it, at the kerb.
        void Works(GameObject go, Npc b)
        {
            float L = b.halfL, W = b.halfW;
            // The open lane: towards the road's middle from the kerb lane, towards the kerb from the inner one.
            float toMid = b.lane == 1 ? 1f : -1f;
            // In local space +x is Unity's right of the heading; the lane offsets grow to the simulator's right,
            // which Unity shows on its left: the road's middle is local -x from the kerb lane.
            float open = -toMid;
            const float TAPER = 7f;
            for (int i = 0; i < 5; i++) Cone(go, Mathf.Lerp(-open * (W - 0.15f), open * (W - 0.15f), i / 4f), -L + 0.3f + i * TAPER / 4f);
            for (float z = -L + TAPER + 1.8f; z <= L - 0.3f; z += 2f) Cone(go, open * (W - 0.15f), z);
            // The arrow board: black, lamps in an arrow pointing to the open lane, flashing.
            float az = -L + TAPER + 0.6f;
            var board = new GameObject("Arrow board"); board.transform.SetParent(go.transform, false);
            board.transform.localPosition = new Vector3(-open * 0.2f, 0f, az);
            Part(board, Look.Cube, tyre, 0f, 1.15f, 0f, 1.5f, 0.85f, 0.06f);
            Part(board, Look.Cube, tyre, 0f, 0.4f, 0.1f, 0.08f, 0.8f, 0.08f);
            Part(board, Look.Cube, tyre, 0f, 0.05f, 0.1f, 1.0f, 0.1f, 0.5f);
            for (int i = 0; i < 5; i++) // the shaft
                flashers.Add(Part(board, Look.Sphere, flashOn, (-0.5f + i * 0.2f) * open, 1.15f, -0.04f, 0.1f, 0.1f, 0.04f).GetComponent<Renderer>());
            foreach (float dy in new[] { -0.2f, 0.2f }) // the head
            {
                flashers.Add(Part(board, Look.Sphere, flashOn, 0.32f * open, 1.15f + dy, -0.04f, 0.1f, 0.1f, 0.04f).GetComponent<Renderer>());
                flashers.Add(Part(board, Look.Sphere, flashOn, 0.42f * open, 1.15f + dy * 0.5f, -0.04f, 0.1f, 0.1f, 0.04f).GetComponent<Renderer>());
            }
            // The barrier across the closed lane: red and white boards on two legs, a lamp at each end.
            float bz = -L + TAPER + 1.4f;
            for (int i = 0; i < 5; i++)
                Part(go, Look.Cube, i % 2 == 0 ? red : white, -1.0f + i * 0.5f, 0.85f, bz, 0.5f, 0.3f, 0.04f);
            Part(go, Look.Cube, tyre, -1.15f, 0.42f, bz, 0.05f, 0.84f, 0.05f);
            Part(go, Look.Cube, tyre, 1.15f, 0.42f, bz, 0.05f, 0.84f, 0.05f);
            flashers.Add(Part(go, Look.Sphere, flashOn, -1.15f, 1.12f, bz, 0.16f, 0.16f, 0.16f).GetComponent<Renderer>());
            flashers.Add(Part(go, Look.Sphere, flashOn, 1.15f, 1.12f, bz, 0.16f, 0.16f, 0.16f).GetComponent<Renderer>());
            // The dig: torn-up ground, a pit (dark, its rim raised a little), a heap of earth, a worker.
            float dz0 = bz + 0.8f, dz1 = L - 0.6f, dzm = (dz0 + dz1) / 2f;
            Part(go, Look.Cube, dirt, -open * 0.1f, 0.012f, dzm, 2.3f, 0.024f, dz1 - dz0);
            Part(go, Look.Cube, pit, -open * 0.2f, 0.03f, dzm - 0.5f, 1.3f, 0.02f, 2.4f);
            foreach (float sx in new[] { -0.7f, 0.7f }) Part(go, Look.Cube, dirt, -open * 0.2f + sx, 0.06f, dzm - 0.5f, 0.12f, 0.12f, 2.5f);
            var heap = Part(go, Look.Sphere, dirt, -open * 0.45f, 0.1f, dzm + 2.2f, 1.5f, 0.55f, 1.9f);
            Part(go, Look.Sphere, dirt, -open * 0.35f, 0.28f, dzm + 2.0f, 0.9f, 0.45f, 1.0f);
            Worker(go, -open * 0.05f, dzm + 0.9f, open);
            // The warning sign before it all, on a folding stand at the lane's outer edge.
            float rear = b.s - b.dir * L;
            int kBehind = Mathf.FloorToInt(rear / World.PITCH + (b.dir > 0 ? 0f : 1f));
            float room = (rear - World.RoadPos(kBehind)) * b.dir - World.HALF;
            float sz = -L - Mathf.Clamp(room - 4f, 5f, 15f); // a town street: 15 m ahead at most
            var sign = new GameObject("Road works sign"); sign.transform.SetParent(go.transform, false);
            // On the pavement's edge by the kerb (local +x is the kerb side from either lane), not in the road.
            sign.transform.localPosition = new Vector3(b.lane == 1 ? 2.2f : 5.7f, 0.15f, sz);
            Part(sign, Look.Cube, tyre, 0f, 0.55f, 0.05f, 0.04f, 1.1f, 0.04f).transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);
            Part(sign, Look.Cube, tyre, 0f, 0.5f, 0.3f, 0.04f, 1.0f, 0.04f).transform.localRotation = Quaternion.Euler(25f, 0f, 0f);
            var face = Part(sign, Look.Quad, SignFace, 0f, 1.25f, 0f, 0.9f, 0.9f, 1f);
            // (A quad shows its face to -z: towards the traffic coming up.)
            // Its back: the same cut-out face turned round, in plain grey.
            Part(sign, Look.Quad, SignBack, 0f, 1.25f, 0.01f, 0.9f, 0.9f, 1f).transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        }

        /// <summary>A road worker: dark trousers, an orange vest with reflective bands, a white hard hat,
        /// bent over a shovel towards the pit.</summary>
        static void Worker(GameObject parent, float x, float z, float open)
        {
            var w = new GameObject("Worker"); w.transform.SetParent(parent.transform, false);
            w.transform.localPosition = new Vector3(x, 0f, z);
            w.transform.localRotation = Quaternion.Euler(0f, 200f, 0f);
            var trousers = Look.Solid("Work trousers", new Color(0.12f, 0.13f, 0.16f), 0.3f);
            var skin = Look.Solid("Worker skin", new Color(0.7f, 0.52f, 0.4f), 0.3f);
            foreach (float lx in new[] { -0.11f, 0.11f }) Part(w, Look.Capsule, trousers, lx, 0.45f, 0f, 0.15f, 0.45f, 0.15f);
            var body = Part(w, Look.Capsule, vest, 0f, 1.2f, 0.06f, 0.42f, 0.36f, 0.28f);
            body.transform.localRotation = Quaternion.Euler(20f, 0f, 0f);
            Part(w, Look.Cube, band, 0f, 1.12f, 0.08f, 0.44f, 0.05f, 0.3f).transform.localRotation = Quaternion.Euler(20f, 0f, 0f);
            Part(w, Look.Cube, band, 0f, 1.26f, 0.13f, 0.43f, 0.05f, 0.29f).transform.localRotation = Quaternion.Euler(20f, 0f, 0f);
            Part(w, Look.Sphere, skin, 0f, 1.62f, 0.2f, 0.2f, 0.22f, 0.21f);
            Part(w, Look.Sphere, white, 0f, 1.71f, 0.19f, 0.25f, 0.14f, 0.27f);
            foreach (float ax in new[] { -0.2f, 0.2f })
                Part(w, Look.Capsule, vest, ax, 1.15f, 0.28f, 0.09f, 0.25f, 0.09f).transform.localRotation = Quaternion.Euler(60f, 0f, 0f);
            // The shovel: a shaft from the hands to the ground ahead, its blade in the earth.
            Part(w, Look.Cube, tyre, 0f, 0.65f, 0.6f, 0.035f, 1.1f, 0.035f).transform.localRotation = Quaternion.Euler(35f, 0f, 0f);
            Part(w, Look.Cube, Look.Get("Chrome"), 0f, 0.12f, 0.92f, 0.22f, 0.02f, 0.26f).transform.localRotation = Quaternion.Euler(35f, 0f, 0f);
        }

        static Material signFace;
        /// <summary>The Turkish (Vienna convention) "road works" sign: a white triangle with a red border and a
        /// black worker with a shovel at a heap, cut out of a square with alpha.</summary>
        static Material SignFace
        {
            get
            {
                if (signFace != null) return signFace;
                const int N = 256;
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "Road works sign", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[N * N];
                Vector2 a = new Vector2(0.5f, 0.96f), bl = new Vector2(0.04f, 0.14f), br = new Vector2(0.96f, 0.14f);
                float Edge(Vector2 p, Vector2 u, Vector2 v) { var d = (v - u).normalized; return (p.x - u.x) * d.y - (p.y - u.y) * d.x; } // >0 inside (clockwise)
                float Seg(Vector2 p, Vector2 u, Vector2 v) { var d = v - u; float t = Mathf.Clamp01(Vector2.Dot(p - u, d) / d.sqrMagnitude); return (p - (u + d * t)).magnitude; }
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        var p = new Vector2((x + 0.5f) / N, (y + 0.5f) / N);
                        float inside = Mathf.Min(Edge(p, a, br), Mathf.Min(Edge(p, br, bl), Edge(p, bl, a)));
                        Color32 c = new Color32(0, 0, 0, 0);
                        if (inside > 0f) c = inside < 0.075f ? new Color32(200, 20, 25, 255) : new Color32(245, 245, 240, 255);
                        if (inside > 0.09f)
                        {
                            // The pictogram: head, a bent back, legs, a shovel into a heap.
                            bool ink = (p - new Vector2(0.43f, 0.6f)).magnitude < 0.045f
                                || Seg(p, new Vector2(0.44f, 0.54f), new Vector2(0.5f, 0.4f)) < 0.035f
                                || Seg(p, new Vector2(0.5f, 0.4f), new Vector2(0.43f, 0.24f)) < 0.025f
                                || Seg(p, new Vector2(0.5f, 0.4f), new Vector2(0.58f, 0.24f)) < 0.025f
                                || Seg(p, new Vector2(0.45f, 0.5f), new Vector2(0.33f, 0.3f)) < 0.015f
                                || Seg(p, new Vector2(0.33f, 0.3f), new Vector2(0.28f, 0.25f)) < 0.03f
                                || (p.y > 0.22f && p.y < 0.22f + 0.1f * Mathf.Max(0f, 1f - Mathf.Abs(p.x - 0.7f) / 0.12f) && p.x > 0.58f);
                            if (ink) c = new Color32(15, 15, 15, 255);
                        }
                        px[y * N + x] = c;
                    }
                tex.SetPixels32(px); tex.Apply(true);
                var m = Look.Solid("Road works sign", Color.white, 0.3f);
                m.SetTexture("_BaseMap", tex);
                m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.5f); m.EnableKeyword("_ALPHATEST_ON");
                signBack = Look.Solid("Road works sign back", new Color(0.55f, 0.56f, 0.58f), 0.4f, 0.5f);
                signBack.SetTexture("_BaseMap", tex);
                signBack.SetFloat("_AlphaClip", 1f); signBack.SetFloat("_Cutoff", 0.5f); signBack.EnableKeyword("_ALPHATEST_ON");
                return signFace = m;
            }
        }
        static Material signBack;
        static Material SignBack { get { if (signBack == null) { var _ = SignFace; } return signBack; } }

        /// <summary>A white panel van, 5.3 m: the box, a lower cab, dark glass, wheels, four hazard lamps.</summary>
        void Van(GameObject go)
        {
            Part(go, Look.Cube, van, 0f, 1.35f, -0.55f, 1.98f, 1.95f, 3.9f);
            Part(go, Look.Cube, van, 0f, 0.95f, 1.95f, 1.94f, 1.15f, 1.25f);
            Part(go, Look.Cube, glass, 0f, 1.62f, 2.05f, 1.8f, 0.55f, 0.9f);
            Part(go, Look.Cube, glass, 0f, 1.75f, 1.4f, 1.85f, 0.75f, 0.06f);
            foreach (float x in new[] { -0.9f, 0.9f })
                foreach (float z in new[] { -1.7f, 1.75f })
                    Part(go, Look.Cylinder, tyre, x, 0.36f, z, 0.72f, 0.12f, 0.72f).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            // The back: a black bumper, the door seam and handles, tall tail lamps with the amber at their foot, a plate.
            Part(go, Look.Cube, tyre, 0f, 0.42f, -2.55f, 2.0f, 0.26f, 0.14f);
            Part(go, Look.Cube, tyre, 0f, 1.35f, -2.505f, 0.03f, 1.7f, 0.02f);
            Part(go, Look.Cube, tyre, -0.12f, 1.25f, -2.51f, 0.05f, 0.14f, 0.03f);
            Part(go, Look.Cube, tyre, 0.12f, 1.25f, -2.51f, 0.05f, 0.14f, 0.03f);
            Part(go, Look.Cube, white, 0f, 0.42f, -2.625f, 0.52f, 0.12f, 0.01f);
            var tail = Look.Get("Taillight");
            foreach (float x in new[] { -0.9f, 0.9f })
            {
                Part(go, Look.Cube, tail, x, 1.05f, -2.51f, 0.16f, 0.42f, 0.04f);
                flashers.Add(Part(go, Look.Cube, flashOn, x, 0.75f, -2.51f, 0.16f, 0.16f, 0.04f).GetComponent<Renderer>());
                flashers.Add(Part(go, Look.Cube, flashOn, x, 0.95f, 2.59f, 0.18f, 0.1f, 0.04f).GetComponent<Renderer>());
                Part(go, Look.Cube, tyre, x * 1.12f, 1.55f, 1.55f, 0.08f, 0.16f, 0.22f); // mirrors
            }
            // The front: grille and bumper; a darker band where the box meets the cab.
            Part(go, Look.Cube, tyre, 0f, 0.55f, 2.6f, 1.9f, 0.3f, 0.06f);
            Part(go, Look.Cube, glass, 0f, 0.85f, 2.6f, 1.2f, 0.22f, 0.04f);
        }

        /// <summary>Hazard lights and lamps blink together, 0.4 s on, 0.4 s off.</summary>
        public void Sync(float time)
        {
            var m = (time % 0.8f) < 0.4f ? flashOn : flashOff;
            foreach (var r in flashers) if (r.sharedMaterial != m) r.sharedMaterial = m;
        }
    }
}
