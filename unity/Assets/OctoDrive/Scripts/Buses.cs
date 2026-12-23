// City buses and their stops, drawn. A bus: a 12 m low-floor body, white with a coloured band, dark glass all
// round, two doors on the kerb side, an orange LED destination board, amber lamps at the corners that blink while
// it stands at a stop. A stop: a glass shelter with a roof, a bench and an advert panel, and a "DURAK" sign on a
// pole. Where they are and how they move is in SimCore (Traffic.busStops, Npc.BUS).
using System.Collections.Generic;
using UnityEngine;

namespace OctoDrive
{
    public static class Buses
    {
        static Material body, band, glass, cabin, seat, tyre, rim, floor;
        static readonly string[] Routes = { "12 MERKEZ", "34 SAHİL", "7 ÇARŞI", "21 GAR", "5 HASTANE", "48 KAMPÜS" };
        static readonly Color[] Bands = { new Color(0.05f, 0.45f, 0.5f), new Color(0.1f, 0.3f, 0.65f), new Color(0.75f, 0.2f, 0.1f) };

        static void Mats()
        {
            if (body != null) return;
            body = Look.Solid("Bus body", new Color(0.92f, 0.93f, 0.94f), 0.6f, 0.1f);
            glass = Look.Solid("Bus glass", new Color(0.04f, 0.05f, 0.06f), 0.92f);
            cabin = Look.Solid("Bus side windows", new Color(0.04f, 0.05f, 0.06f), 0.92f);
            seat = Look.Solid("Bus inside dark", new Color(0.05f, 0.05f, 0.06f), 0.2f);
            tyre = Look.Solid("Bus tyre", new Color(0.04f, 0.04f, 0.04f), 0.2f);
            rim = Look.Solid("Bus rim", new Color(0.6f, 0.62f, 0.64f), 0.6f, 0.6f);
            floor = Look.Solid("Bus bumper", new Color(0.12f, 0.12f, 0.13f), 0.4f);
            seatTop = Look.Solid("Bus seat tops", new Color(0.2f, 0.19f, 0.18f), 0.3f);
        }
        static Material seatTop, ceiling;
        static Material Ceiling() => ceiling ??= Look.Solid("Bus ceiling light", new Color(0.55f, 0.56f, 0.58f), 0.5f);

        static GameObject Part(GameObject parent, Mesh mesh, Material m, float x, float y, float z, float sx, float sy, float sz)
            => Look.Part(parent, mesh, m, new Vector3(x, y, z), new Vector3(sx, sy, sz));

        static Material screen, front, post, arch, grille, busTyre, hub, rider;

        /// <summary>A rider's head and shoulders as seen through a side window: a round head over rounded
        /// shoulders, cut out of a quad (alpha clip), dark, both faces drawn.</summary>
        static Material Rider()
        {
            if (rider != null) return rider;
            const int TW = 64, TH = 96;
            var tex = new Texture2D(TW, TH, TextureFormat.RGBA32, true) { name = "Bus rider", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[TW * TH];
            for (int y = 0; y < TH; y++)
                for (int x = 0; x < TW; x++)
                {
                    float u = (x + 0.5f) / TW - 0.5f, v = (y + 0.5f) / TH; // v 0 at the bottom
                    // Head: a circle 0.4 of the shoulders' width, sitting down into them (no neck: a long one read as
                    // a chess pawn, round 16); shoulders: the top of an ellipse the full width and 0.5 high.
                    float hx = u / 0.2f, hy = (v - 0.6f) / (0.2f * TW / TH);
                    bool head = hx * hx + hy * hy < 1f;
                    float sx = u / 0.5f, sy = v / 0.5f;
                    bool shoulders = sx * sx + sy * sy < 1f;
                    px[y * TW + x] = head || shoulders ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                }
            tex.SetPixels32(px); tex.Apply(true);
            // A dark grey, not black: against the lit cabin black was too hard.
            rider = Look.Solid("Bus rider", new Color(0.17f, 0.17f, 0.18f), 0.2f);
            rider.SetTexture("_BaseMap", tex);
            rider.SetFloat("_AlphaClip", 1f); rider.SetFloat("_Cutoff", 0.5f); rider.EnableKeyword("_ALPHATEST_ON");
            rider.SetFloat("_Cull", 0f);
            return rider;
        }

        /// <summary>Local +z forward, +x the kerb side (doors).</summary>
        public static GameObject Build(Transform parent, int look)
        {
            Mats();
            if (screen == null)
            {
                screen = Look.Solid("Bus windscreen", new Color(0.28f, 0.34f, 0.4f), 0.96f, 0.35f);
                // The windscreen: dark and glossy (the blue-grey of the back window read as a white panel by night).
                front = Look.Solid("Bus windscreen front", new Color(0.05f, 0.06f, 0.07f), 0.95f, 0.5f);
                post = Look.Solid("Bus pillar", new Color(0.1f, 0.1f, 0.11f), 0.5f);
                arch = Look.Solid("Bus arch", new Color(0.02f, 0.02f, 0.02f), 0.1f);
                grille = Look.Solid("Bus grille", new Color(0.18f, 0.18f, 0.19f), 0.4f, 0.4f);
                busTyre = Look.Solid("Bus tyre", new Color(0.075f, 0.075f, 0.08f), 0.15f);
                hub = Look.Solid("Bus hub", new Color(0.52f, 0.53f, 0.55f), 0.55f, 0.85f);
            }
            var go = new GameObject("Bus");
            go.transform.SetParent(parent, false);
            var bandMat = Look.Solid("Bus band " + look % Bands.Length, Bands[look % Bands.Length], 0.55f, 0.1f);
            const float L = 12f, W = 2.5f, H = 3.05f, FLOOR = 0.32f;
            // Body, skirt band, a dark underside between the wheels (no daylight under a low floor), bumpers.
            Part(go, Look.Cube, body, 0f, FLOOR + (H - FLOOR) / 2f, 0f, W, H - FLOOR, L);
            Part(go, Look.Cube, bandMat, 0f, 0.62f, 0f, W + 0.02f, 0.42f, L + 0.02f);
            Part(go, Look.Cube, arch, 0f, 0.2f, 0f, W - 0.3f, 0.3f, L - 0.6f);
            Part(go, Look.Cube, floor, 0f, 0.42f, L / 2f + 0.04f, W, 0.36f, 0.14f);
            Part(go, Look.Cube, floor, 0f, 0.42f, -L / 2f - 0.04f, W, 0.36f, 0.14f);
            // Wheels (1 m) in dark arches: the front axle 2.6 m back from the nose, the rear 3.3 m from the tail.
            foreach (float z in new[] { L / 2f - 2.6f, -L / 2f + 3.3f })
                foreach (float x in new[] { -1f, 1f })
                {
                    // A round arch (a dark disc behind the tyre: above it, a half-round opening in the side, critic
                    // round 6: the box arch hung below the body), a dark grey tyre, a small steel wheel with ten nuts.
                    void Disc(Material m, float off, float d) =>
                        Part(go, Look.Cylinder, m, x * (W / 2f + off), 0.5f, z, d, 0.004f, d).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    Disc(arch, 0.015f, 1.26f);
                    Disc(busTyre, 0.02f, 1.0f);
                    Disc(rim, 0.026f, 0.56f);
                    Disc(hub, 0.03f, 0.2f);
                    for (int n = 0; n < 10; n++)
                    {
                        float a = n * Mathf.PI / 5f;
                        Part(go, Look.Cylinder, hub, x * (W / 2f + 0.034f), 0.5f + Mathf.Sin(a) * 0.15f, z + Mathf.Cos(a) * 0.15f, 0.035f, 0.006f, 0.035f).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    }
                }
            // Side windows: a dark band split by pillars into six panes each side, doors on the kerb side.
            foreach (float x in new[] { -W / 2f - 0.01f, W / 2f + 0.01f })
            {
                Part(go, Look.Cube, cabin, x, 2.05f, -0.4f, 0.02f, 1.2f, L - 2.4f);
                for (int k = 0; k <= 6; k++)
                    Part(go, Look.Cube, body, x * 1.001f, 2.05f, -0.4f - (L - 2.4f) / 2f + k * (L - 2.4f) / 6f, 0.025f, 1.22f, 0.12f);
                // Inside, against the lit windows: the seat backs as a dark band, and a few riders' heads and
                // shoulders (a plain white pane read as paper at night).
                Part(go, Look.Cube, seat, x * 1.0005f, 1.62f, -0.4f, 0.022f, 0.34f, L - 2.6f);
                // The seat backs' top edge, and the strip light along the ceiling (the cabin read as one flat beige).
                Part(go, Look.Cube, seatTop, x + Mathf.Sign(x) * 0.012f, 1.8f, -0.4f, 0.004f, 0.035f, L - 2.6f);
                Part(go, Look.Cube, Ceiling(), x + Mathf.Sign(x) * 0.012f, 2.57f, -0.4f, 0.004f, 0.06f, L - 2.6f);
                var rng = new System.Random(look * 31 + (x > 0 ? 7 : 3));
                int riders = 2 + rng.Next(3);
                for (int r = 0; r < riders; r++)
                {
                    float z = -0.4f - (L - 2.6f) / 2f + 0.6f + (float)rng.NextDouble() * (L - 3.8f);
                    // A cut-out head and shoulders (round, not the boxes that read as gravestones; the critic,
                    // round 16): sitting, or one in three standing, taller and higher up.
                    bool standing = rng.Next(3) == 0;
                    float h = standing ? 0.95f : 0.72f, w = standing ? 0.5f : 0.56f;
                    // (Just outside the window slab, which reaches 0.02 m out: inside it they were hidden, round 16.)
                    var q = Part(go, Look.Quad, Rider(), x + Mathf.Sign(x) * 0.013f, (standing ? 2.25f : 2.08f), z, w, h, 1f);
                    q.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                }
            }
            foreach (float z in new[] { L / 2f - 1.15f, -0.2f })
            {
                Part(go, Look.Cube, screen, W / 2f + 0.02f, 1.45f, z, 0.02f, 2.3f, 1.25f);
                Part(go, Look.Cube, post, W / 2f + 0.03f, 1.45f, z, 0.02f, 2.3f, 0.05f);
                Part(go, Look.Cube, post, W / 2f + 0.03f, 1.45f, z - 0.63f, 0.02f, 2.3f, 0.05f);
                Part(go, Look.Cube, post, W / 2f + 0.03f, 1.45f, z + 0.63f, 0.02f, 2.3f, 0.05f);
            }
            // Front: a two-piece windscreen (blue-grey, reflecting) with a pillar down the middle, a dark band for
            // the board above it, wipers, two headlights in the bumper corners, ram's-horn mirrors.
            Part(go, Look.Cube, front, 0f, 1.85f, L / 2f + 0.01f, W - 0.16f, 1.75f, 0.02f);
            // The driver behind it on the left: shoulders, head, and the big flat wheel in front of them.
            float dx = -(W / 2f - 0.62f), fz = L / 2f + 0.022f;
            Part(go, Look.Quad, Rider(), dx, 1.85f, fz, 0.56f, 0.72f, 1f).transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // head and shoulders
            Part(go, Look.Cube, seat, dx, 1.42f, fz + 0.002f, 0.5f, 0.06f, 0.004f).transform.localRotation = Quaternion.Euler(0f, 0f, 0f); // the wheel's rim
            foreach (float e in new[] { -1f, 1f })
                Part(go, Look.Cube, seat, dx + e * 0.22f, 1.48f, fz + 0.002f, 0.06f, 0.16f, 0.004f);
            Part(go, Look.Cube, post, 0f, 1.85f, L / 2f + 0.02f, 0.06f, 1.75f, 0.02f);
            Part(go, Look.Cube, floor, 0f, 2.84f, L / 2f + 0.01f, W - 0.16f, 0.38f, 0.02f);
            foreach (float x in new[] { -0.55f, 0.55f })
                Part(go, Look.Cube, post, x, 1.1f, L / 2f + 0.03f, 0.03f, 0.75f, 0.02f).transform.localRotation = Quaternion.Euler(0f, 0f, x > 0f ? 30f : -30f);
            foreach (float x in new[] { -1f, 1f })
            {
                Part(go, Look.Cube, Look.Get("Headlight"), x * (W / 2f - 0.32f), 0.72f, L / 2f + 0.03f, 0.42f, 0.16f, 0.02f);
                Part(go, Look.Cube, Look.Get("LampOff"), x * (W / 2f - 0.08f), 0.72f, L / 2f + 0.035f, 0.12f, 0.16f, 0.02f).name = "Indicator";
                // The mirror arm curves out from the roof corner and down in front of the windscreen.
                var a1 = Part(go, Look.Cube, post, x * (W / 2f + 0.12f), 2.85f, L / 2f + 0.25f, 0.05f, 0.05f, 0.55f);
                a1.transform.localRotation = Quaternion.Euler(-15f, x * 25f, 0f);
                var a2 = Part(go, Look.Cube, post, x * (W / 2f + 0.25f), 2.55f, L / 2f + 0.48f, 0.05f, 0.6f, 0.05f);
                a2.transform.localRotation = Quaternion.Euler(20f, 0f, 0f);
                Part(go, Look.Cube, post, x * (W / 2f + 0.27f), 2.15f, L / 2f + 0.58f, 0.16f, 0.42f, 0.08f);
                Part(go, Look.Cube, glass, x * (W / 2f + 0.27f), 2.15f, L / 2f + 0.535f, 0.13f, 0.38f, 0.01f);
                // Side repeaters along the skirt, and the rear lamps: tall red clusters with amber at the bottom.
                Part(go, Look.Cube, Look.Get("LampOff"), x * (W / 2f + 0.012f), 0.9f, L / 2f - 0.6f, 0.02f, 0.08f, 0.2f).name = "Indicator";
                Part(go, Look.Cube, Look.Get("Taillight"), x * (W / 2f - 0.18f), 1.25f, -L / 2f - 0.02f, 0.22f, 0.7f, 0.02f);
                Part(go, Look.Cube, Look.Get("LampOff"), x * (W / 2f - 0.18f), 0.78f, -L / 2f - 0.025f, 0.22f, 0.18f, 0.02f).name = "Indicator";
            }
            // Back: the rear window (a little lighter), the engine grille below it, the route number at the top.
            Part(go, Look.Cube, screen, 0f, 2.2f, -L / 2f - 0.01f, W - 0.6f, 0.9f, 0.02f);
            for (int k = 0; k < 7; k++)
                Part(go, Look.Cube, grille, 0f, 0.95f + k * 0.09f, -L / 2f - 0.015f, W - 0.9f, 0.05f, 0.02f);
            var board = Part(go, Look.Quad, Destination(Routes[look % Routes.Length]), 0f, 2.84f, L / 2f + 0.025f, 1.9f, 0.3f, 1f);
            board.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            Part(go, Look.Quad, Destination(Routes[look % Routes.Length].Split(' ')[0]), 0f, 2.82f, -L / 2f - 0.025f, 0.5f, 0.3f, 1f);
            Part(go, Look.Cube, body, 0f, H + 0.14f, -2f, 1.6f, 0.28f, 3f); // the air conditioning on the roof
            return go;
        }

        static readonly Dictionary<string, Material> boards = new Dictionary<string, Material>();
        static bool lit;
        /// <summary>After dark the cabin lights are on: the side windows glow a cool white.</summary>
        public static void Night(bool on)
        {
            if (cabin == null || on == lit) return;
            lit = on;
            // Warm white (about 4000 K) at some 60 %: the cabin's lights, not a light box.
            // The windscreen lets the lit cabin through, so the driver shows against it.
            if (front != null)
            {
                if (on) { front.EnableKeyword("_EMISSION"); front.SetColor("_EmissionColor", new Color(1f, 0.86f, 0.68f) * 0.035f); }
                else { front.DisableKeyword("_EMISSION"); front.SetColor("_EmissionColor", Color.black); }
            }
            if (ceiling != null)
            {
                if (on) { ceiling.EnableKeyword("_EMISSION"); ceiling.SetColor("_EmissionColor", new Color(1f, 0.97f, 0.9f) * 2.2f); }
                else { ceiling.DisableKeyword("_EMISSION"); ceiling.SetColor("_EmissionColor", Color.black); }
            }
            if (on) { cabin.EnableKeyword("_EMISSION"); cabin.SetColor("_EmissionColor", new Color(1f, 0.86f, 0.68f) * 0.42f); cabin.SetColor("_BaseColor", new Color(0.3f, 0.27f, 0.22f)); }
            else { cabin.DisableKeyword("_EMISSION"); cabin.SetColor("_EmissionColor", Color.black); cabin.SetColor("_BaseColor", new Color(0.04f, 0.05f, 0.06f)); }
        }

        static Material Destination(string text)
        {
            if (boards.TryGetValue(text, out var m)) return m;
            float w = text.Length > 4 ? 1.9f : 0.5f;
            var tex = Labels.Render("Bus board " + text, w, 0.3f, 512, new Color(0.03f, 0.03f, 0.03f),
                st => st.Text(text, 0f, 0f, 0.17f, new Color(1f, 0.6f, 0.1f)));
            m = Look.Solid("Bus board " + text, Color.white, 0.6f);
            m.SetTexture("_BaseMap", tex);
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(1f, 0.6f, 0.15f) * 0.8f); m.SetTexture("_EmissionMap", tex);
            return boards[text] = m;
        }

        /// <summary>The corner lamps blink while it stands at a stop.</summary>
        public static void Animate(GameObject bus, bool atStop, float time)
        {
            var want = Look.Get(atStop && (time % 0.8f) < 0.4f ? "LampYellow" : "LampOff");
            foreach (Transform t in bus.transform)
                if (t.name == "Indicator")
                {
                    var r = t.GetComponent<Renderer>();
                    if (r.sharedMaterial != want) r.sharedMaterial = want;
                }
        }

        static Material durak, shelterGlass, roof, bench, advert;

        /// <summary>A stop on the pavement by the kerb lane. Local +z along the traffic, +x towards the kerb.</summary>
        public static GameObject Stop(Transform parent)
        {
            Mats();
            if (durak == null)
            {
                var tex = Labels.Render("Durak sign", 0.6f, 0.6f, 256, new Color(0.95f, 0.78f, 0.1f), st =>
                {
                    st.Rect(0f, 0f, 0.54f, 0.54f, new Color(0.1f, 0.1f, 0.1f));
                    st.Rect(0f, 0f, 0.5f, 0.5f, new Color(0.95f, 0.78f, 0.1f));
                    st.Text("DURAK", 0f, 0f, 0.1f, new Color(0.1f, 0.1f, 0.1f));
                });
                durak = Look.Solid("Durak sign", Color.white, 0.4f); durak.SetTexture("_BaseMap", tex);
                shelterGlass = Look.Solid("Shelter glass", new Color(0.6f, 0.7f, 0.75f), 0.95f, 0.1f);
                roof = Look.Solid("Shelter roof", new Color(0.1f, 0.11f, 0.12f), 0.5f, 0.6f);
                bench = Look.Solid("Shelter bench", new Color(0.45f, 0.3f, 0.18f), 0.3f);
                advert = Look.Solid("Shelter advert", new Color(0.85f, 0.85f, 0.8f), 0.6f);
                advert.EnableKeyword("_EMISSION"); advert.SetColor("_EmissionColor", new Color(1.1f, 1.05f, 0.95f)); // lit from inside
            }
            var go = new GameObject("Bus stop");
            go.transform.SetParent(parent, false);
            var metal = Look.Get("Chrome");
            const float X = 3.6f; // the shelter's middle, from the kerb lane's centre (the pavement)
            // Posts, roof, a glass back wall, a glass end towards the traffic, the advert panel at the far end.
            foreach (float z in new[] { -2f, 2f })
                foreach (float x in new[] { X - 0.6f, X + 0.6f })
                    Part(go, Look.Cube, metal, x, 1.25f, z, 0.06f, 2.5f, 0.06f);
            Part(go, Look.Cube, roof, X, 2.55f, 0f, 1.7f, 0.14f, 4.4f);
            Part(go, Look.Cube, shelterGlass, X + 0.6f, 1.35f, 0f, 0.02f, 1.9f, 3.9f);
            Part(go, Look.Cube, shelterGlass, X, 1.35f, -2f, 1.15f, 1.9f, 0.02f);
            Part(go, Look.Cube, advert, X, 1.35f, 2f, 1.15f, 1.9f, 0.06f);
            Part(go, Look.Cube, bench, X + 0.35f, 0.45f, 0f, 0.4f, 0.06f, 2.6f);
            Part(go, Look.Cube, metal, X + 0.35f, 0.22f, -1.1f, 0.3f, 0.44f, 0.05f);
            Part(go, Look.Cube, metal, X + 0.35f, 0.22f, 1.1f, 0.3f, 0.44f, 0.05f);
            // The sign on its pole, at the kerb before the shelter, facing the coming bus.
            Part(go, Look.Cylinder, metal, X - 1.1f, 1.4f, -3.2f, 0.07f, 1.4f, 0.07f);
            Part(go, Look.Quad, durak, X - 1.1f, 2.6f, -3.24f, 0.6f, 0.6f, 1f);
            Part(go, Look.Quad, durak, X - 1.1f, 2.6f, -3.16f, 0.6f, 0.6f, 1f).transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            return go;
        }
    }
}
