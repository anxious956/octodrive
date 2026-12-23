// The ambulance and the fire engine (Npc.EMS): boxy bodies built from parts, as the buses are, a light bar on the
// roof that flashes red and blue on a call (with a coloured light thrown round them after dark), and a wailing
// siren made here, from sines, heard in 3D with its pitch rising and falling as it passes.
using UnityEngine;

namespace OctoDrive
{
    /// <summary>The parts of one emergency vehicle that change: its flashers, their light and its siren.</summary>
    public class EmsRig : MonoBehaviour
    {
        public Material red, blue; public UnityEngine.Light flash; public AudioSource siren;
    }

    public static class Emergency
    {
        static Material white, redPaint, dark, glass, tyre, grey;
        static AudioClip wail;

        static GameObject Part(GameObject parent, Mesh mesh, Material m, float x, float y, float z, float sx, float sy, float sz)
            => Look.Part(parent, mesh, m, new Vector3(x, y, z), new Vector3(sx, sy, sz));

        static void Mats()
        {
            if (white != null) return;
            white = Look.Solid("EMS white", new Color(0.93f, 0.93f, 0.92f), 0.6f, 0.1f);
            redPaint = Look.Solid("EMS red", new Color(0.70f, 0.05f, 0.04f), 0.6f, 0.1f);
            dark = Look.Solid("EMS trim", new Color(0.08f, 0.08f, 0.09f), 0.4f);
            glass = Look.Solid("EMS glass", new Color(0.05f, 0.06f, 0.07f), 0.75f, 0.3f);
            tyre = Look.Solid("EMS tyre", new Color(0.06f, 0.06f, 0.06f), 0.15f);
            grey = Look.Solid("EMS ladder", new Color(0.62f, 0.63f, 0.65f), 0.5f, 0.7f);
        }

        /// <summary>Local +z forward, origin on the ground at its middle. `ev` 1 ambulance, 2 fire engine.</summary>
        public static GameObject Build(Transform parent, int ev)
        {
            Mats();
            bool fire = ev == 2;
            float L = fire ? 8.8f : 5.8f, W = fire ? 2.5f : 2.1f;
            var go = new GameObject(fire ? "Fire engine" : "Ambulance");
            go.transform.SetParent(parent, false);
            var body = fire ? redPaint : white;
            // (The fire engine: a low cab 1.8 m long in front of a taller body; the two were one box, round 16.)
            float cabL = fire ? 1.8f : 1.5f, cabH = fire ? 2.45f : 2.0f, boxH = fire ? 3.15f : 2.7f;
            // The box behind the cab, and the cab: lower on the ambulance, with a sloping bonnet.
            Part(go, Look.Cube, body, 0f, 0.5f + (boxH - 0.5f) / 2f, -cabL / 2f, W, boxH - 0.5f, L - cabL);
            Part(go, Look.Cube, body, 0f, 0.5f + (cabH - 0.5f) / 2f, L / 2f - cabL / 2f, W - 0.04f, cabH - 0.5f, cabL);
            Part(go, Look.Cube, glass, 0f, cabH - 0.42f, L / 2f + 0.01f, W - 0.24f, 0.7f, 0.02f);                 // windscreen
            foreach (float x in new[] { -1f, 1f })
                Part(go, Look.Cube, glass, x * (W / 2f + 0.005f), cabH - 0.45f, L / 2f - cabL / 2f + 0.15f, 0.01f, 0.6f, cabL * 0.6f); // cab side windows
            Part(go, Look.Cube, dark, 0f, 0.42f, 0f, W + 0.04f, 0.22f, L + 0.04f);                                 // skirt and bumpers
            // Markings: the ambulance's red band and checks, the fire engine's white band.
            foreach (float x in new[] { -1f, 1f })
            {
                if (fire)
                {
                    // A white band the whole length, three aluminium roller shutters over the body, the cab door's
                    // big İTFAİYE.
                    Part(go, Look.Cube, white, x * (W / 2f + 0.01f), 0.98f, 0f, 0.01f, 0.18f, L - 0.2f);
                    float b0 = -L / 2f + 0.25f, bl = L - cabL - 0.45f;
                    for (int k = 0; k < 3; k++)
                        Part(go, Look.Cube, Shutter(), x * (W / 2f + 0.012f), 1.95f, b0 + (k + 0.5f) * bl / 3f, 0.012f, 1.55f, bl / 3f - 0.12f);
                    var door = Board("İTFAİYE", 1.5f, 0.34f, redPaint.color, Color.white);
                    Part(go, Look.Quad, door, x * (W / 2f + 0.02f), 1.35f, L / 2f - cabL / 2f, 1.5f, 0.34f, 1f)
                        .transform.localRotation = Quaternion.Euler(0f, x > 0f ? -90f : 90f, 0f);
                    var top = Board("İTFAİYE 110", 3.0f, 0.32f, Color.white, redPaint.color);
                    Part(go, Look.Quad, top, x * (W / 2f + 0.02f), 2.94f, b0 + bl / 2f, 3.0f, 0.32f, 1f)
                        .transform.localRotation = Quaternion.Euler(0f, x > 0f ? -90f : 90f, 0f);
                    continue;
                }
                else
                {
                    // A thin red line, and under it the reflective two-row red and yellow check (battenburg) of a
                    // 112 ambulance, in 15 cm squares from the cab to the back (the critic, round 16).
                    Part(go, Look.Cube, redPaint, x * (W / 2f + 0.01f), 1.18f, -0.1f, 0.01f, 0.07f, L - 0.4f);
                    float len = Mathf.Floor((L - 0.6f) / 0.15f) * 0.15f;
                    var band = Part(go, Look.Quad, Check(Mathf.RoundToInt(len / 0.15f)), x * (W / 2f + 0.02f), 0.93f, -0.15f, len, 0.3f, 1f);
                    band.transform.localRotation = Quaternion.Euler(0f, x > 0f ? -90f : 90f, 0f);
                }
                var side = Board(fire ? "İTFAİYE 110" : "112 ACİL", fire ? 3.2f : 2.4f, 0.42f, fire ? Color.white : new Color(0.75f, 0.05f, 0.04f), fire ? redPaint.color : Color.white);
                var q = Part(go, Look.Quad, side, x * (W / 2f + 0.02f), fire ? 1.85f : 1.7f, -0.6f, fire ? 3.2f : 2.4f, 0.42f, 1f);
                q.transform.localRotation = Quaternion.Euler(0f, x > 0f ? -90f : 90f, 0f);
            }
            // AMBULANS mirrored on the front, to be read in a mirror; İTFAİYE plain on the fire engine.
            var front = Board(fire ? "İTFAİYE" : "AMBULANS", 1.7f, 0.3f, fire ? redPaint.color : Color.white, fire ? Color.white : new Color(0.75f, 0.05f, 0.04f));
            // (The fire engine's over the cab, on the front of the taller body.)
            var fq = Part(go, Look.Quad, front, 0f, fire ? (cabH + boxH) / 2f : 1.32f, fire ? L / 2f - cabL + 0.02f : L / 2f + 0.02f, fire ? 1.7f : -1.7f, 0.3f, 1f);
            fq.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            if (fire)
            {
                // The ladder on the roof: two silver rails with rungs, on two stands, reaching out over the cab.
                float ll = L - 0.6f, lz = 0.1f;
                foreach (float x in new[] { -0.42f, 0.42f })
                {
                    Part(go, Look.Cube, grey, x, boxH + 0.32f, lz, 0.07f, 0.12f, ll);
                    foreach (float z in new[] { lz - ll * 0.35f, lz + ll * 0.2f }) Part(go, Look.Cube, dark, x, boxH + 0.13f, z, 0.08f, 0.26f, 0.08f);
                }
                for (int k = 0; k < 15; k++) Part(go, Look.Cube, grey, 0f, boxH + 0.32f, lz - ll / 2f + 0.3f + k * (ll - 0.6f) / 14f, 0.84f, 0.035f, 0.05f);
            }
            // Lamps.
            foreach (float x in new[] { -1f, 1f })
            {
                Part(go, Look.Cube, Look.Get("Headlight"), x * (W / 2f - 0.3f), 0.75f, L / 2f + 0.02f, 0.35f, 0.16f, 0.02f);
                Part(go, Look.Cube, Look.Get("Taillight"), x * (W / 2f - 0.15f), 1.1f, -L / 2f - 0.02f, 0.2f, 0.5f, 0.02f);
            }
            // Wheels (dual at the back of the fire engine).
            foreach (float z in new[] { L / 2f - (fire ? 1.4f : 1.0f), -L / 2f + (fire ? 1.7f : 1.1f) })
                foreach (float x in new[] { -1f, 1f })
                    Part(go, Look.Cylinder, tyre, x * (W / 2f - 0.2f), fire ? 0.5f : 0.38f, z, fire ? 1.0f : 0.76f, 0.15f, fire ? 1.0f : 0.76f)
                        .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            // The light bar across the cab roof, and flashers at the back corners.
            var rig = go.AddComponent<EmsRig>();
            rig.red = new Material(Look.Get("LampRed")) { name = "Flasher red" };
            rig.blue = new Material(Look.Get("LampRed")) { name = "Flasher blue" };
            Part(go, Look.Cube, dark, 0f, cabH + 0.06f, L / 2f - cabL / 2f, W * 0.8f, 0.1f, 0.3f);
            Part(go, Look.Cube, rig.red, -W * 0.2f, cabH + 0.17f, L / 2f - cabL / 2f, W * 0.38f, 0.13f, 0.28f);
            Part(go, Look.Cube, rig.blue, W * 0.2f, cabH + 0.17f, L / 2f - cabL / 2f, W * 0.38f, 0.13f, 0.28f);
            // At the back: a bar along the top of the box (the roof bar is hidden behind it), and big flashers at
            // its corners; the ambulance's band and checks across the back doors.
            foreach (float x in new[] { -1f, 1f })
            {
                Part(go, Look.Cube, x < 0f ? rig.red : rig.blue, x * (W / 2f - 0.28f), boxH - 0.2f, -L / 2f - 0.025f, 0.45f, 0.26f, 0.03f);
                Part(go, Look.Cube, x < 0f ? rig.red : rig.blue, x * W * 0.18f, boxH + 0.09f, -L / 2f + 0.25f, W * 0.34f, 0.16f, 0.3f);
            }
            Part(go, Look.Cube, dark, 0f, boxH + 0.02f, -L / 2f + 0.25f, W * 0.75f, 0.06f, 0.32f);
            if (!fire)
            {
                // The back doors: two windows, a big red 112 under them, and the check across between the lamps.
                foreach (float x in new[] { -1f, 1f })
                    Part(go, Look.Cube, glass, x * 0.45f, 2.0f, -L / 2f - 0.015f, 0.62f, 0.5f, 0.02f);
                Part(go, Look.Cube, dark, 0f, 1.47f, -L / 2f - 0.016f, 0.02f, 1.9f, 0.02f); // the doors' seam
                var num = Board("112", 1.0f, 0.36f, Color.white, new Color(0.75f, 0.05f, 0.04f));
                Part(go, Look.Quad, num, 0f, 1.52f, -L / 2f - 0.025f, 1.0f, 0.36f, 1f);
                Part(go, Look.Quad, Check(10), 0f, 1.0f, -L / 2f - 0.025f, 1.5f, 0.3f, 1f);
            }
            var lg = new GameObject("Flash"); lg.transform.SetParent(go.transform, false); lg.transform.localPosition = new Vector3(0f, cabH + 0.6f, L / 2f - cabL / 2f);
            rig.flash = lg.AddComponent<UnityEngine.Light>();
            // (Casting shadows: without, it lit a tree and the wall behind it all the same, round 16.)
            rig.flash.type = LightType.Point; rig.flash.range = 16f; rig.flash.intensity = 0f; rig.flash.shadows = LightShadows.Hard; rig.flash.shadowStrength = 0.9f;
            // The siren.
            rig.siren = go.AddComponent<AudioSource>();
            rig.siren.clip = Wail(); rig.siren.loop = true; rig.siren.playOnAwake = false;
            rig.siren.spatialBlend = 1f; rig.siren.rolloffMode = AudioRolloffMode.Logarithmic;
            rig.siren.minDistance = 10f; rig.siren.maxDistance = 400f; rig.siren.dopplerLevel = 1f; rig.siren.volume = 0.55f;
            Off(rig);
            return go;
        }

        /// <summary>Brushed aluminium roller-shutter slats.</summary>
        static Material Shutter()
        {
            if (shutter != null) return shutter;
            var tex = new Texture2D(4, 40, TextureFormat.RGBA32, true) { name = "EMS shutter", wrapMode = TextureWrapMode.Repeat };
            for (int y = 0; y < 40; y++) for (int x = 0; x < 4; x++) { byte g = (byte)(y % 2 == 0 ? 196 : 150); tex.SetPixel(x, y, new Color32(g, g, (byte)(g + 4), 255)); }
            tex.Apply(true);
            shutter = Look.Solid("EMS shutter", Color.white, 0.55f, 0.75f);
            shutter.SetTexture("_BaseMap", tex);
            return shutter;
        }
        static Material shutter;

        /// <summary>Two rows of `cols` squares, red and yellow in turn (sharp: point filtered).</summary>
        static Material Check(int cols)
        {
            string key = "EMS check " + cols;
            if (checks.TryGetValue(key, out var m)) return m;
            var tex = new Texture2D(cols, 2, TextureFormat.RGBA32, false) { name = key, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            Color32 red = new Color32(200, 16, 12, 255), yellow = new Color32(255, 205, 20, 255);
            for (int y = 0; y < 2; y++) for (int x = 0; x < cols; x++) tex.SetPixel(x, y, (x + y) % 2 == 0 ? red : yellow);
            tex.Apply(false);
            m = Look.Solid(key, Color.white, 0.55f);
            m.SetTexture("_BaseMap", tex);
            checks[key] = m;
            return m;
        }
        static readonly System.Collections.Generic.Dictionary<string, Material> checks = new System.Collections.Generic.Dictionary<string, Material>();

        static Material Board(string text, float w, float h, Color ground, Color ink)
        {
            var tex = Labels.Render("EMS " + text + ground, w, h, 512, ground, st => st.Text(text, 0f, 0f, h * 0.62f, ink));
            var m = Look.Solid("EMS " + text + ground, Color.white, 0.4f);
            m.SetTexture("_BaseMap", tex);
            return m;
        }

        static void Off(EmsRig rig)
        {
            foreach (var m in new[] { rig.red, rig.blue })
            {
                m.SetColor("_BaseColor", new Color(0.15f, 0.15f, 0.17f));
                m.SetColor("_EmissionColor", Color.black);
            }
            rig.flash.intensity = 0f;
        }

        /// <summary>Half a second red, half blue, each double-pulsed: on now? and which side.</summary>
        public static bool Lit(float time) { float q = Mathf.Repeat(Mathf.Repeat(time * 2f, 1f) * 2f, 1f); return q < 0.35f || q > 0.5f && q < 0.85f; }
        public static bool RedSide(float time) => Mathf.Repeat(time * 2f, 1f) < 0.5f;

        /// <summary>Each frame: on a call, red and blue in turn, four flashes a second, double-pulsed; the siren on.</summary>
        public static void Animate(GameObject go, bool siren, float time, bool night)
        {
            var rig = go.GetComponent<EmsRig>();
            if (rig == null) return;
            if (!siren) { Off(rig); if (rig.siren.isPlaying) rig.siren.Stop(); return; }
            bool redOn = RedSide(time), pulse = Lit(time);
            // (A deep red, not too bright: pushed hard, the tone curve turned it orange; round 16.)
            Color r = new Color(1f, 0.02f, 0.02f), b = new Color(0.1f, 0.25f, 1f);
            rig.red.SetColor("_BaseColor", redOn && pulse ? r : new Color(0.3f, 0.05f, 0.05f));
            rig.red.SetColor("_EmissionColor", redOn && pulse ? r * 3f : Color.black);
            rig.blue.SetColor("_BaseColor", !redOn && pulse ? b : new Color(0.05f, 0.07f, 0.3f));
            rig.blue.SetColor("_EmissionColor", !redOn && pulse ? b * 6f : Color.black);
            rig.red.EnableKeyword("_EMISSION"); rig.blue.EnableKeyword("_EMISSION");
            rig.flash.color = redOn ? r : b;
            // Thrown on the road, the cars and the house fronts round it: strong enough after dark to read
            // against the street lamps (320 at 20 m).
            // (At 150 it painted the whole corner, trees and the walls 20 m off; by day the sun drowns it: none.)
            rig.flash.intensity = pulse && night ? 50f : 0f;
            if (Application.isPlaying && !rig.siren.isPlaying) { rig.siren.time = Mathf.Repeat(time, rig.siren.clip.length); rig.siren.Play(); }
        }

        /// <summary>A wail: the pitch rising and falling between 650 and 1450 Hz every 3.2 s, a sine with some
        /// of its odd harmonics (the horn's edge), two cycles so the loop joins.</summary>
        static AudioClip Wail()
        {
            if (wail != null) return wail;
            const int RATE = 22050; const float LEN = 6.4f;
            int n = Mathf.RoundToInt(RATE * LEN);
            var data = new float[n];
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                float f = 1050f - 400f * Mathf.Cos(2f * Mathf.PI * t / 3.2f);
                phase += 2.0 * System.Math.PI * f / RATE;
                float s = Mathf.Sin((float)phase), s3 = Mathf.Sin((float)(3.0 * phase)), s5 = Mathf.Sin((float)(5.0 * phase));
                data[i] = 0.42f * (s + 0.28f * s3 + 0.12f * s5);
            }
            wail = AudioClip.Create("Siren wail", n, 1, RATE, false);
            wail.SetData(data, 0);
            return wail;
        }
    }
}
