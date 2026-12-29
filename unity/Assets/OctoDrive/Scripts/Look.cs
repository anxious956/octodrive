// Materials, procedural textures and the procedural car model. The editor setup saves the
// materials as assets under Resources/OctoDrive (so player builds keep their shaders); at run
// time they are loaded from there, or made on the spot if setup has not been run.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OctoDrive
{
    public static class Look
    {
        public const string Folder = "OctoDrive";
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();

        public static readonly Color TAXI = new Color(0.98f, 0.80f, 0.10f); // lemon-mustard: 0.72 green read orange
        public static bool Taxi(Color c) => c == TAXI;
        static Material taxiSign;
        /// <summary>The roof sign of a taxi, its material lit a little at night (register it with the weather's
        /// glowing materials). Sits on the roof, across the car.</summary>
        public static GameObject TaxiSign(GameObject car, out Material mat)
        {
            if (taxiSign == null)
            {
                var ink = new Color(0.05f, 0.05f, 0.05f);
                var tex = Labels.Render("Taxi sign", 0.6f, 0.15f, 512, new Color(0.98f, 0.86f, 0.25f), s => s.Text("TAKSİ", 0f, -0.005f, 0.09f, ink));
                taxiSign = Solid("Taxi sign", Color.white, 0.4f);
                taxiSign.SetTexture("_BaseMap", tex);
                taxiSign.EnableKeyword("_EMISSION");
                taxiSign.SetTexture("_EmissionMap", tex);
                taxiSign.SetColor("_EmissionColor", new Color(1.9f, 1.7f, 1.1f)); // x windows x 1.3 at night: over the bloom threshold, the brightest thing on a taxi
                taxiSign.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            mat = taxiSign;
            // The roof: the top of the car's own bounds, measured in its own space.
            float top = 0f;
            foreach (var r in car.GetComponentsInChildren<Renderer>())
                if (r.gameObject.name != "Contact shadow") top = Mathf.Max(top, car.transform.InverseTransformPoint(r.bounds.max).y);
            var sign = Part(car, Cube, taxiSign, new Vector3(0f, top + 0.07f, -0.15f), new Vector3(0.6f, 0.15f, 0.14f));
            sign.name = "Taxi sign";
            return sign;
        }

        public static readonly Color[] Paints =
        {
            // As in Turkish traffic, one in twenty each: a quarter white, a fifth grey or silver, a fifth black,
            // a tenth blue, a few red, then beige, green and brown (critic, round 41: the fleet read as all silver).
            // One in ten a yellow taxi: the commonest sight in a Turkish city street (critic, round 59).
            new Color(0.86f, 0.86f, 0.85f), new Color(0.88f, 0.87f, 0.84f), new Color(0.84f, 0.85f, 0.85f), new Color(0.86f, 0.86f, 0.85f), TAXI,
            new Color(0.55f, 0.56f, 0.58f), new Color(0.40f, 0.41f, 0.43f), new Color(0.62f, 0.63f, 0.64f), TAXI,
            new Color(0.03f, 0.035f, 0.04f), new Color(0.04f, 0.04f, 0.045f), new Color(0.03f, 0.03f, 0.03f), new Color(0.05f, 0.05f, 0.06f),
            new Color(0.10f, 0.12f, 0.21f), new Color(0.18f, 0.25f, 0.37f), // navy and a muted mid blue: a bright blue read as electric (round 42)
            new Color(0.50f, 0.04f, 0.04f), new Color(0.32f, 0.04f, 0.06f),
            new Color(0.58f, 0.52f, 0.42f), new Color(0.10f, 0.20f, 0.15f), new Color(0.26f, 0.17f, 0.11f),
        };

        public static Material Get(string name)
        {
            if (cache.TryGetValue(name, out var m) && m != null) return m;
            m = Resources.Load<Material>(Folder + "/" + name);
            if (m == null) m = Make(name);
            else Restore(m);
            // (The saved one is from before: at 3.5 the green clipped with the blue behind it, and the lamp came out cyan.)
            if (name == "LampGreen") m.SetColor("_EmissionColor", new Color(0.02f, 1f, 0.17f) * 2.3f);
            cache[name] = m;
            return m;
        }

        /// <summary>Unity's import drops keywords from materials made in code; put them back.</summary>
        public static void Restore(Material m)
        {
            if (m.HasProperty("_EmissionColor") && m.GetColor("_EmissionColor").maxColorComponent > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (m.HasProperty("_BumpMap") && m.GetTexture("_BumpMap") != null) m.EnableKeyword("_NORMALMAP");
            if (m.HasProperty("_MetallicGlossMap") && m.GetTexture("_MetallicGlossMap") != null) m.EnableKeyword("_METALLICSPECGLOSSMAP");
            if (m.HasProperty("_DetailAlbedoMap") && m.GetTexture("_DetailAlbedoMap") != null) m.EnableKeyword("_DETAIL_MULX2");
        }

        /// <summary>Names of every material Make knows, so the editor setup can save them all.</summary>
        public static readonly string[] All =
        {
            "Asphalt", "Concrete", "Curb", "Grass", "Ground", "LineWhite", "LineYellow", "Facade0", "Facade1", "Facade2",
            "Facade3", "Facade4", "Facade5", "Apt0", "Apt1", "Apt2", "Apt3", "Apt4", "Apt5", "RoofTiles", "RoofGrime", "Tower", "Shop", "Shop2", "Shop3", "Trim", "Leaves2", "Roof", "Bark", "Leaves", "Metal", "LampOn", "LampRed", "LampYellow", "LampGreen", "LampOff",
            "Glass", "Gloss black", "Tyre", "Rim", "Caliper", "Headlight", "Taillight", "BrakeOn", "Chrome",
            "Rain", "Grime", "VizGround", "VizRoad", "VizLine", "VizCar", "VizEgo", "VizPath", "VizStop", "VizGo", "VizTaxi", "VizParked", "VizPerson", "VizChild", "VizWarn",
        };

        static Shader Lit => Shader.Find("Universal Render Pipeline/Lit");
        static Shader Unlit => Shader.Find("Universal Render Pipeline/Unlit");

        public static Material Make(string name)
        {
            switch (name)
            {
                case "Asphalt":
                {
                    var m = Surface(name, AsphaltTex(), AsphaltNormal(), 0.38f, 0f, new Vector2(0.125f, 0.125f));
                    // Stones in the asphalt, a hand's width apart, seen only close up: the mip maps average the
                    // detail to neutral grey a few metres off, so it fades out by itself.
                    var (dAlb, dNrm) = AggregateTex();
                    m.SetTexture("_DetailAlbedoMap", dAlb); m.SetTextureScale("_DetailAlbedoMap", new Vector2(6.4f, 6.4f)); // on top of the 8 m base tiling: 1.25 m
                    m.SetFloat("_DetailAlbedoMapScale", 1f);
                    m.SetTexture("_DetailNormalMap", dNrm); m.SetFloat("_DetailNormalMapScale", 0.45f);
                    m.EnableKeyword("_DETAIL_MULX2");
                    return m;
                }
                case "Concrete": return Surface(name, PavementTex(), null, 0.18f, 0f, new Vector2(0.5f, 0.5f));
                case "Curb": return Solid(name, new Color(0.62f, 0.62f, 0.60f), 0.15f);
                case "Grass": return Surface(name, NoiseTex(new Color(0.24f, 0.36f, 0.15f), new Color(0.36f, 0.48f, 0.20f), 3), null, 0.05f, 0f, new Vector2(0.2f, 0.2f));
                case "Ground": return Surface(name, NoiseTex(new Color(0.15f, 0.19f, 0.11f), new Color(0.22f, 0.24f, 0.15f), 5) /* scrub and earth: the pale green read as the end of the world */, null, 0.05f, 0f, new Vector2(0.05f, 0.05f));
                case "LineWhite": return Worn(name, new Color(0.86f, 0.86f, 0.84f), 31);
                case "LineYellow": return Worn(name, new Color(0.82f, 0.82f, 0.78f), 32); // the centre line: white in a Turkish town, yellow doubles are American (critic, round 58)
                case "Grime": return Grime(name);
                case "Facade0": return Facade(name, new Color(0.85f, 0.83f, 0.79f), new Color(0.16f, 0.22f, 0.29f), 11);
                case "Facade1": return Facade(name, new Color(0.55f, 0.36f, 0.28f), new Color(0.12f, 0.16f, 0.20f), 12);
                case "Facade2": return Facade(name, new Color(0.70f, 0.73f, 0.77f), new Color(0.20f, 0.30f, 0.38f), 13);
                case "Facade3": return Facade(name, new Color(0.30f, 0.32f, 0.35f), new Color(0.26f, 0.36f, 0.44f), 14);
                case "Facade4": return Facade(name, new Color(0.78f, 0.70f, 0.56f), new Color(0.14f, 0.18f, 0.22f), 15);
                case "Facade5": return Facade(name, new Color(0.42f, 0.20f, 0.16f), new Color(0.10f, 0.13f, 0.16f), 16);
                // Apartment plaster, as on Turkish streets: cream, peach, pale yellow, pale pink, light grey, pale green.
                case "Apt0": return Facade(name, AptTex(AptWalls[0], 21));
                case "Apt1": return Facade(name, AptTex(AptWalls[1], 22));
                case "Apt2": return Facade(name, AptTex(AptWalls[2], 23));
                case "Apt3": return Facade(name, AptTex(AptWalls[3], 24));
                case "Apt4": return Facade(name, AptTex(AptWalls[4], 25));
                case "Apt5": return Facade(name, AptTex(AptWalls[5], 26));
                case "RoofGrime": return RoofGrime(name);
                case "RoofTiles": { var m = Surface(name, RoofTex(), RoofNormal(), 0.22f, 0f, new Vector2(0.5f, 0.5f)); m.SetFloat("_BumpScale", 1f); m.SetFloat("_Cull", 0f); return m; }
                case "Tower": { var t = Tex3(name, TowerTex()); t.SetTexture("_OcclusionMap", t.GetTexture("_MetallicGlossMap")); t.EnableKeyword("_OCCLUSIONMAP"); return t; }
                case "Shop": return Tex3(name, ShopTex(0));
                case "Shop2": return Tex3(name, ShopTex(1));
                case "Shop3": return Tex3(name, ShopTex(2));
                case "Trim": return Solid(name, new Color(0.58f, 0.57f, 0.55f), 0.25f);
                case "Leaves2": return Surface(name, NoiseTex(new Color(0.20f, 0.28f, 0.08f), new Color(0.42f, 0.48f, 0.18f), 22), null, 0.12f, 0f, Vector2.one);
                case "Roof": return Solid(name, new Color(0.33f, 0.34f, 0.35f), 0.1f);
                case "Bark": return Solid(name, new Color(0.30f, 0.23f, 0.17f), 0.05f);
                case "Leaves": return Surface(name, NoiseTex(new Color(0.16f, 0.30f, 0.10f), new Color(0.30f, 0.45f, 0.16f), 21), null, 0.12f, 0f, Vector2.one);
                case "Metal": return Solid(name, new Color(0.11f, 0.12f, 0.13f), 0.45f, 0.6f);
                case "LampOn": return Glow(name, new Color(1f, 0.93f, 0.78f), 3f);
                case "LampRed": return Glow(name, new Color(1f, 0.04f, 0.02f), 3.5f);
                case "LampYellow": return Glow(name, new Color(1f, 0.55f, 0.02f), 3.5f);
                case "LampGreen": return Glow(name, new Color(0.02f, 1f, 0.17f), 2.3f);
                case "LampOff": return Solid(name, new Color(0.05f, 0.05f, 0.05f), 0.9f);
                case "Glass": return Solid(name, new Color(0.03f, 0.04f, 0.05f), 0.95f, 0.2f);
                case "Tyre": return Solid(name, new Color(0.035f, 0.035f, 0.037f), 0.35f);
                case "Rim": return Solid(name, new Color(0.62f, 0.63f, 0.66f), 0.82f, 1f);
                case "Caliper": return Solid(name, new Color(0.7f, 0.05f, 0.04f), 0.7f, 0.2f);
                case "Gloss black": return Solid(name, new Color(0.012f, 0.013f, 0.015f), 0.93f);
                case "Chrome": return Solid(name, new Color(0.8f, 0.8f, 0.82f), 0.9f, 1f);
                case "Headlight": return Glow(name, new Color(1f, 0.97f, 0.9f), 1.5f);
                case "Taillight": return Glow(name, TAIL, 0.6f);
                case "BrakeOn": return Glow(name, new Color(1f, 0.03f, 0.02f), 6f);
                case "Rain": return RainMat(name);
                case "VizGround": return Flat(name, new Color(0.075f, 0.08f, 0.09f));
                case "VizRoad": return Flat(name, new Color(0.17f, 0.18f, 0.20f));
                case "VizLine": return Flat(name, new Color(0.62f, 0.64f, 0.68f));
                case "VizCar": return Flat(name, new Color(0.44f, 0.46f, 0.50f));
                case "VizEgo": return Flat(name, new Color(0.93f, 0.94f, 0.96f));
                case "VizPath": return Flat(name, new Color(0.18f, 0.48f, 1f));
                case "VizStop": return Flat(name, new Color(0.95f, 0.18f, 0.16f));
                case "VizGo": return Flat(name, new Color(0.20f, 0.85f, 0.45f));
                case "VizTaxi": return Flat(name, new Color(0.95f, 0.78f, 0.15f));
                case "VizParked": return Flat(name, new Color(0.26f, 0.27f, 0.30f));
                case "VizPerson": return Flat(name, new Color(0.88f, 0.90f, 0.95f));
                case "VizChild": return Flat(name, new Color(1f, 0.62f, 0.20f));
                case "VizWarn": return Flat(name, new Color(1f, 0.36f, 0.22f));
            }
            return Solid(name, Color.magenta, 0.5f);
        }

        // ------------------------------------------------------------ material kinds

        static Material Base(string name, Shader shader)
        {
            var m = new Material(shader) { name = name };
            return m;
        }

        public static Material Solid(string name, Color c, float smooth, float metal = 0f)
        {
            var m = Base(name, Lit);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            return m;
        }

        /// <summary>Road paint worn by tyres and weather: patches gone thin, flecks of asphalt showing through,
        /// a grey film of dirt. The texture lies flat in world space (the city sets the lines' UVs to x and z
        /// over 4 m), so the wear runs on along a line instead of repeating on every dash.</summary>
        static Material Worn(string name, Color paint, int seed)
        {
            const int N = 512;
            var t = NewTex("Wear" + seed, N, false);
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float patch = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.48f, 0.72f, Fbm(x / 90f, y / 90f, seed)));
                    float fleck = Hash(x, y, seed) > 0.9f - patch * 0.4f ? 1f : 0f;
                    float film = Fbm(x / 25f, y / 25f, seed + 5) * 0.25f;
                    float keep = Mathf.Clamp01(1f - film - patch * 0.45f - fleck * 0.35f);
                    // Where the paint goes, asphalt grey shows; the base colour then tints only what is left.
                    float g = Mathf.Lerp(0.32f, 1f, keep);
                    px[y * N + x] = new Color(g, g, g, 1f);
                }
            t.SetPixels(px); t.Apply(true);
            var m = Solid(name, paint, 0.3f);
            m.SetTexture("_BaseMap", t);
            return m;
        }

        /// <summary>See-through black, patchy: laid in thin overlapping strips it darkens the road where the
        /// tyres run and along the gutter, soft at the edges and uneven along its length (world-space UVs).</summary>
        static Material Grime(string name)
        {
            const int N = 512; // over 23.7 m: blotches of a metre or two, broken up by a second, longer wave
            var t = NewTex("Grime", N, false);
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float a = Mathf.Clamp01(0.25f + 1.3f * (Fbm(x / 26f, y / 26f, 51) * 0.7f + Fbm(x / 140f, y / 140f, 53) * 0.3f - 0.35f)) * (0.8f + 0.2f * Hash(x, y, 52));
                    px[y * N + x] = new Color(1f, 1f, 1f, a);
                }
            t.SetPixels(px); t.Apply(true);
            var m = Base(name, Unlit);
            m.SetTexture("_BaseMap", t);
            m.SetColor("_BaseColor", new Color(0.02f, 0.02f, 0.02f, 0.17f));
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 150;
            return m;
        }

        /// <summary>Dirt and moss washed down a tiled roof, thickest along the eaves: laid over the roof with
        /// UVs of (along / 4 m, up the slope / 3 m), so it fades out a few metres up (clamped above).</summary>
        static Material RoofGrime(string name)
        {
            const int N = 256;
            var t = NewTex("RoofGrime", N, false);
            t.wrapModeV = TextureWrapMode.Clamp;
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float up = y / (N - 1f);
                    float fade = Mathf.Pow(1f - up, 1.6f) * (y >= N - 2 ? 0f : 1f);
                    float streak = 0.55f + 0.45f * Mathf.PerlinNoise(x / 6f, y / 90f + 3f); // runs down the slope
                    float patch = 0.6f + 0.4f * Fbm(x / 30f, y / 30f, 71);
                    px[y * N + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(fade * streak * patch));
                }
            t.SetPixels(px); t.Apply(true);
            var m = Base(name, Unlit);
            m.SetTexture("_BaseMap", t);
            m.SetColor("_BaseColor", new Color(0.05f, 0.06f, 0.035f, 0.85f)); // soot and moss: at 0.55 it hardly showed
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 140;
            return m;
        }

        static Material Surface(string name, Texture2D albedo, Texture2D normal, float smooth, float metal, Vector2 tiling)
        {
            var m = Solid(name, Color.white, smooth, metal);
            m.SetTexture("_BaseMap", albedo);
            m.SetTextureScale("_BaseMap", tiling);
            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetFloat("_BumpScale", 0.6f);
                m.EnableKeyword("_NORMALMAP");
            }
            return m;
        }

        public static readonly Color[] AptWalls =
        {
            // A shade under real paint chips: in full sun at 0.88 the walls burnt out to white.
            // and 20% less saturated than the chips again: pastel read as plastic (round 43).
            Desat(new Color(0.78f, 0.74f, 0.65f)), Desat(new Color(0.80f, 0.67f, 0.56f)), Desat(new Color(0.80f, 0.75f, 0.54f)),
            Desat(new Color(0.77f, 0.67f, 0.66f)), Desat(new Color(0.70f, 0.71f, 0.70f)), Desat(new Color(0.67f, 0.73f, 0.67f)),
        };

        static Color Desat(Color c, float by = 0.2f) => Color.Lerp(c, Color.white * c.grayscale, by);

        /// <summary>Roman roof tiles, 2 m square: eight rows of rounded tiles 25 cm wide, each row's lip over the
        /// row below; dirty terracotta, every tile its own shade within 10%, darker in the valleys.</summary>
        static Texture2D RoofTex()
        {
            const int N = 512, T = 64;
            var t = NewTex("RoofTiles", N, false);
            var px = new Color[N * N];
            // Weathered terracotta: duller and darker than new tiles; each tile its own shade, some browner.
            var clay = new Color(0.44f, 0.245f, 0.19f); var old = new Color(0.33f, 0.22f, 0.18f);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int row = y / T, ly = y % T;
                    int col = (x + (row % 2) * T / 2) / T, lx = (x + (row % 2) * T / 2) % T;
                    float barrel = Mathf.Sin(Mathf.PI * lx / T); // 0 in the valley, 1 on the crown
                    var c = Color.Lerp(clay, old, Hash(col, row, 64) * 0.7f) * (0.88f + 0.24f * Hash(col, row, 61)) * (0.72f + 0.28f * barrel);
                    c *= 1f - 0.18f * Fbm(x / 80f, y / 80f, 62);             // grime and old moss
                    if (ly > T - 7) c *= 0.55f;                               // the lip of the row above shades this one
                    c = Color.Lerp(c, new Color(0.25f, 0.24f, 0.20f), 0.15f * Fbm(x / 30f, y / 30f, 63)); // lichen
                    c.a = 1f;
                    px[y * N + x] = c;
                }
            t.SetPixels(px); t.Apply(true);
            return t;
        }

        static Texture2D RoofNormal()
        {
            const int N = 512, T = 64;
            var t = NewTex("RoofTilesNormal", N, true);
            var h = new float[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int row = y / T, ly = y % T, lx = (x + (row % 2) * T / 2) % T;
                    h[y * N + x] = 3f * Mathf.Sin(Mathf.PI * lx / T) + 2.5f * (1f - ly / (float)T); // crowns, and each row rising to its lip
                }
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (h[y * N + (x + 1) % N] - h[y * N + (x + N - 1) % N]) * 0.5f;
                    float dy = (h[((y + 1) % N) * N + x] - h[((y + N - 1) % N) * N + x]) * 0.5f;
                    var n = new Vector3(-dx, -dy, 1f).normalized;
                    px[y * N + x] = new Color(1f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, n.x * 0.5f + 0.5f);
                }
            t.SetPixels(px); t.Apply(true);
            return t;
        }

        static Material Facade(string name, Color wall, Color glass, int seed) => Facade(name, FacadeTex(wall, glass, seed));
        static Material Facade(string name, (Texture2D, Texture2D, Texture2D) tex)
        {
            var (albedo, gloss, glow) = tex;
            var m = Solid(name, Color.white, 1f, 0f);
            m.SetTexture("_BaseMap", albedo);
            m.SetTexture("_MetallicGlossMap", gloss);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Smoothness", 1f);
            m.SetTexture("_OcclusionMap", gloss); // its green channel says how much sky each pane mirrors
            m.EnableKeyword("_OCCLUSIONMAP");
            m.SetTexture("_EmissionMap", glow);
            m.SetColor("_EmissionColor", new Color(0.002f, 0.002f, 0.002f)); // not black, or URP drops the emission keyword; lit at night
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            return m;
        }

        /// <summary>A material from colour, metallic/gloss and night-glow textures.</summary>
        static Material Tex3(string name, (Texture2D albedo, Texture2D gloss, Texture2D glow) t)
        {
            var m = Solid(name, Color.white, 1f, 1f);
            m.SetTexture("_BaseMap", t.albedo);
            m.SetTexture("_MetallicGlossMap", t.gloss);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetTexture("_EmissionMap", t.glow);
            m.SetColor("_EmissionColor", new Color(0.002f, 0.002f, 0.002f));
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            return m;
        }

        static Material Glow(string name, Color c, float intensity)
        {
            var m = Solid(name, c * 0.3f, 0.8f);
            m.SetColor("_EmissionColor", c * intensity);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            return m;
        }

        static Material RainMat(string name)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = name };
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetColor("_BaseColor", new Color(0.8f, 0.85f, 0.92f, 0.5f));
            // A soft streak, not a flat block: bright down the middle, gone at the sides and the ends. Before,
            // untextured, every drop was a hard-edged bar, and the near ones blocky columns across the view.
            const int W = 16, H = 64;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, true, false) { name = "Rain streak", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            Made.Add(t);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (x + 0.5f) / W * 2f - 1f, v = (y + 0.5f) / H;
                    float a = Mathf.Exp(-u * u * 7f) * Mathf.Pow(Mathf.Sin(Mathf.PI * v), 1.5f) * Mathf.Lerp(0.55f, 1f, v);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            t.Apply(true, true);
            m.SetTexture("_BaseMap", t);
            // Streaks fade out close to the camera, so no thick drops cross the lens.
            m.SetFloat("_CameraFadingEnabled", 1f);
            m.SetFloat("_CameraNearFadeDistance", 2.5f); m.SetFloat("_CameraFarFadeDistance", 9f);
            m.SetVector("_CameraFadeParams", new Vector4(2.5f, 1f / (9f - 2.5f), 0f, 0f));
            m.EnableKeyword("_FADING_ON");
            m.renderQueue = (int)RenderQueue.Transparent;
            return m;
        }

        static Material Flat(string name, Color c)
        {
            var m = Base(name, Unlit);
            m.SetColor("_BaseColor", c);
            return m;
        }

        // ------------------------------------------------------------ procedural textures

        public static readonly List<Texture2D> Made = new List<Texture2D>();

        static Texture2D NewTex(string name, int size, bool linear)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 16 };
            Made.Add(t);
            return t;
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffffff) / 16777215f;
            }
        }

        static float Fbm(float x, float y, int seed)
        {
            float sum = 0f, amp = 0.5f, f = 1f;
            for (int o = 0; o < 4; o++) { sum += amp * Mathf.PerlinNoise(x * f + seed * 17.1f, y * f + seed * 3.7f); amp *= 0.5f; f *= 2f; }
            return sum;
        }

        static Texture2D NoiseTex(Color a, Color b, int seed)
        {
            const int N = 256;
            var t = NewTex("Noise" + seed, N, false);
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float n = Fbm(x / 32f, y / 32f, seed) * 0.8f + Hash(x, y, seed) * 0.3f;
                    px[y * N + x] = Color.Lerp(a, b, Mathf.Clamp01(n));
                }
            t.SetPixels(px); t.Apply(true);
            return t;
        }

        static Texture2D AsphaltTex()
        {
            const int N = 512;
            var t = NewTex("Asphalt", N, false);
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float large = Fbm(x / 96f, y / 96f, 2);
                    float grain = Hash(x, y, 1);
                    // sRGB values: 0.27 is about 0.06 linear, real asphalt. The old 0.13-0.16 was 0.02 linear, darker than coal.
                    float v = 0.23f + large * 0.06f + (grain - 0.5f) * 0.06f + (grain > 0.985f ? 0.10f : 0f);
                    px[y * N + x] = new Color(v, v * 1.01f, v * 1.04f, 1f);
                }
            t.SetPixels(px); t.Apply(true);
            return t;
        }

        /// <summary>Close-up asphalt: packed stones of 3-12 mm, light and dark, a few hairline cracks,
        /// over 1.25 m. Albedo is centred on 0.5 (neutral in the x2 detail blend).</summary>
        static (Texture2D, Texture2D) AggregateTex()
        {
            const int N = 512; // 2.4 mm a pixel
            var alb = NewTex("AsphaltDetail", N, false);
            var nrm = NewTex("AsphaltDetailNormal", N, true);
            alb.anisoLevel = 16; nrm.anisoLevel = 16;
            var h = new float[N * N]; var c = new float[N * N];
            // Stones: a jittered grid of rounded pebbles, each with its own shade.
            const int CELL = 4;
            for (int gy = 0; gy < N / CELL; gy++)
                for (int gx = 0; gx < N / CELL; gx++)
                {
                    if (Hash(gx, gy, 31) < 0.35f) continue;
                    float cx = (gx + Hash(gx, gy, 32)) * CELL, cy = (gy + Hash(gx, gy, 33)) * CELL;
                    float r = 1.2f + Hash(gx, gy, 34) * (Hash(gx, gy, 38) > 0.9f ? 3.5f : 1.6f);
                    float shade = (Hash(gx, gy, 35) - 0.5f) * 0.22f;
                    int r0 = Mathf.CeilToInt(r);
                    for (int dy = -r0; dy <= r0; dy++)
                        for (int dx = -r0; dx <= r0; dx++)
                        {
                            int x = ((int)cx + dx + N) % N, y = ((int)cy + dy + N) % N;
                            float d = Mathf.Sqrt(dx * dx + dy * dy) / r;
                            if (d > 1f) continue;
                            float bump = Mathf.Sqrt(1f - d * d);
                            if (bump > h[y * N + x]) { h[y * N + x] = bump; c[y * N + x] = shade; }
                        }
                }
            // Hairline cracks: a few wandering lines, sunk and dark.
            for (int k = 0; k < 5; k++)
            {
                float x = Hash(k, 0, 41) * N, y = Hash(k, 1, 41) * N, a = Hash(k, 2, 41) * 6.283f;
                int len = 80 + (int)(Hash(k, 3, 41) * 220);
                for (int i = 0; i < len; i++)
                {
                    a += (Mathf.PerlinNoise(k * 3.1f, i * 0.05f) - 0.5f) * 0.5f;
                    x += Mathf.Cos(a); y += Mathf.Sin(a);
                    int ix = ((int)x % N + N) % N, iy = ((int)y % N + N) % N;
                    h[iy * N + ix] = -0.6f; c[iy * N + ix] = -0.22f;
                }
            }
            var pa = new Color[N * N]; var pn = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float fine = (Hash(x, y, 36) - 0.5f) * 0.06f;
                    float v = Mathf.Clamp01(0.5f + c[y * N + x] + fine); // no stain here: at 1.25 m it repeated in rows
                    pa[y * N + x] = new Color(v, v, v * 1.01f, 1f);
                    float dx = h[y * N + (x + 1) % N] - h[y * N + (x + N - 1) % N];
                    float dy = h[((y + 1) % N) * N + x] - h[((y + N - 1) % N) * N + x];
                    var n = new Vector3(-dx * 0.8f, -dy * 0.8f, 1f).normalized;
                    pn[y * N + x] = new Color(1f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, n.x * 0.5f + 0.5f);
                }
            alb.SetPixels(pa); alb.Apply(true);
            nrm.SetPixels(pn); nrm.Apply(true);
            return (alb, nrm);
        }

        static Texture2D AsphaltNormal()
        {
            const int N = 512;
            var t = NewTex("AsphaltNormal", N, true);
            var h = new float[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) h[y * N + x] = Hash(x, y, 9) * 0.6f + Fbm(x / 12f, y / 12f, 4);
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = h[y * N + (x + 1) % N] - h[y * N + (x + N - 1) % N];
                    float dy = h[((y + 1) % N) * N + x] - h[((y + N - 1) % N) * N + x];
                    var n = new Vector3(-dx, -dy, 1f).normalized;
                    // Unity unpacks runtime normal maps from the A and G channels on desktop.
                    px[y * N + x] = new Color(1f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, n.x * 0.5f + 0.5f);
                }
            t.SetPixels(px); t.Apply(true);
            return t;
        }

        static Texture2D PavementTex()
        {
            const int N = 256;
            var t = NewTex("Pavement", N, false);
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    bool joint = x % 64 < 2 || y % 64 < 2;
                    float tile = Hash(x / 64, y / 64, 5) * 0.06f;
                    float v = joint ? 0.26f : 0.40f + tile + (Hash(x, y, 6) - 0.5f) * 0.05f + Fbm(x / 40f, y / 40f, 8) * 0.06f;
                    px[y * N + x] = new Color(v, v * 0.99f, v * 0.96f, 1f);
                }
            t.SetPixels(px); t.Apply(true);
            return t;
        }

        public static readonly Color TAIL = new Color(0.8f, 0.02f, 0.02f), BRAKE = new Color(1f, 0.03f, 0.02f);
        static Texture2D litOffices;
        /// <summary>A blocky night mask for the model buildings' window glass: one cell in five lit, warm or
        /// (a few) cold, each at its own brightness.</summary>
        public static Texture2D LitOffices()
        {
            if (litOffices != null) return litOffices;
            const int N = 5; // big cells: at 16 the shop windows came out as a mosaic of little squares
            litOffices = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "Lit offices", filterMode = FilterMode.Point };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    bool lit = Hash(x, y, 141) > 0.72f;
                    var c = Hash(x, y, 142) > 0.8f ? new Color(0.8f, 0.92f, 1f) : Color.white;
                    px[y * N + x] = lit ? c * (0.5f + 0.7f * Hash(x, y, 143)) : Color.black;
                }
            litOffices.SetPixels(px); litOffices.Apply(false);
            return litOffices;
        }

        /// <summary>A glass curtain wall: 4 floors of 3.5 m, mullions every 1.5 m.</summary>
        static (Texture2D, Texture2D, Texture2D) TowerTex()
        {
            const int N = 512, FLOOR = N / 4, PANEL = 48;
            var albedo = NewTex("Tower", N, false); var gloss = NewTex("TowerGloss", N, true); var glow = NewTex("TowerGlow", N, false);
            var a = new Color[N * N]; var g = new Color[N * N]; var e = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int fy = y % FLOOR, floor = y / FLOOR, panel = x / PANEL;
                    bool spandrel = fy < 22, mullion = x % PANEL < 3 || fy == 22;
                    Color c; float metal, smooth;
                    if (mullion) { c = new Color(0.22f, 0.23f, 0.25f); metal = 0.8f; smooth = 0.6f; e[y * N + x] = Color.black; }
                    else if (spandrel) { c = new Color(0.16f, 0.18f, 0.21f) * (0.9f + Hash(panel, floor, 3) * 0.2f); metal = 0.5f; smooth = 0.7f; e[y * N + x] = Color.black; }
                    else
                    {
                        // Dark blue-green glass, no metal: face-on it is dark, at a slant it mirrors.
                        float tint = Hash(panel, floor, 4) * 0.02f;
                        // Coated tower glass: it mirrors a quarter of what it faces (sky high up, the street
                        // low down), which plain 4% window glass never did: the towers stood as black slabs.
                        c = new Color(0.30f + tint, 0.36f + tint, 0.40f + tint) * (0.88f + 0.24f * Hash(panel, floor, 8));
                        metal = 0.75f; smooth = 0.9f + 0.07f * Hash(panel, floor, 11);
                        // Some panes have a blind half down: pale beige behind the glass.
                        if (Hash(panel, floor, 9) > 0.88f && fy > FLOOR - 1 - (int)(Hash(panel, floor, 10) * 50f)) { c = new Color(0.58f, 0.56f, 0.52f) * 0.45f; metal = 0.2f; }
                        // At night a quarter of the offices are lit, most warm (2700-3500 K), a few cold fluorescent;
                        // brightest under the ceiling, as a lit room is seen from the street. Half of them lit, all
                        // a cool white, read as glowing white plates.
                        bool lit = Hash(panel, floor, 5) > 0.75f;
                        float up = (fy - 22f) / (FLOOR - 22f);
                        // 2700-4000 K bulbs, some cold fluorescent offices, and one in ten lit by a TV or monitors.
                        float kindL = Hash(panel, floor, 7);
                        var lamp = kindL > 0.9f ? new Color(0.50f, 0.60f, 0.85f) * 0.24f // a TV: dim, greyish blue
                                 : kindL > 0.78f ? new Color(0.80f, 0.92f, 1f) * 0.8f
                                 : Color.Lerp(new Color(1f, 0.66f, 0.36f), new Color(1f, 0.90f, 0.76f), Hash(panel, floor, 12));
                        // A lit pane is a room, not a plate: a transom a third of the way up, a dimmer band of desks
                        // and screens low down, the ceiling lights brightest, and in three of ten a blind half down.
                        float bright = 0.5f + Hash(panel, floor, 6) * 0.7f * Mathf.Lerp(0.5f, 1f, up * up);
                        bool transom = Mathf.Abs(up - 0.34f) < 0.012f, sill = up < 0.22f;
                        if (sill) bright *= 0.45f + 0.35f * Hash(x / 9, floor, 13);
                        if (up > 0.93f && (x % PANEL) % 16 < 9) bright *= 1.6f;
                        if (Hash(panel, floor, 14) > 0.7f && up > 1f - Hash(panel, floor, 15) * 0.6f) bright *= 0.3f;
                        if (kindL > 0.9f) bright = (0.5f + 0.5f * Hash(panel, floor, 6)) * Mathf.Lerp(1.5f, 0.25f, up); // TV light: from low in the room, dark ceiling
                        e[y * N + x] = lit && !transom ? lamp * bright : Color.black;
                        if (lit && transom) c = new Color(0.22f, 0.23f, 0.25f);
                    }
                    c.a = 1f;
                    a[y * N + x] = c; g[y * N + x] = new Color(metal, PaneShade(panel, floor, fy / (float)FLOOR, !mullion && !spandrel), 0f, smooth);
                }
            albedo.SetPixels(a); albedo.Apply(true); gloss.SetPixels(g); gloss.Apply(true); glow.SetPixels(e); glow.Apply(true);
            return (albedo, gloss, glow);
        }

        /// <summary>One shopfront, 8 m wide and 4.6 m tall: base, big windows, door, sign band.</summary>
        /// <summary>Four shop fronts side by side (32 m of street): a grocer, a cafe, a clothes shop and one
        /// shut behind its shutter. Colour, gloss (smoothness in alpha) and the glow of the lit interior.</summary>
        /// <summary>What is behind each of the four bays of a shop texture: variant 0 a grocer, a cafe, a clothes
        /// shop; variant 1 a chemist, a bakery, a barber. The fourth bay is shut behind its shutter in both.</summary>
        public static readonly int[][] ShopKinds = { new[] { 0, 1, 2, 3 }, new[] { 4, 5, 6, 3 }, new[] { 7, 8, 9, 3 } }; // the third row: an eating house, a phone shop, an estate agent

        static (Texture2D, Texture2D, Texture2D) ShopTex(int variant)
        {
            const int BAY = 512, W = BAY * 4, H = 512;
            Texture2D Make(string n, bool linear)
            {
                var t = new Texture2D(W, H, TextureFormat.RGBA32, true, linear) { name = n, wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
                Made.Add(t);
                return t;
            }
            var albedo = Make("Shop", false); var gloss = Make("ShopGloss", true); var glow = Make("ShopGlow", false);
            var a = new Color[W * H]; var g = new Color[W * H]; var e = new Color[W * H];
            Color[] signs = { new Color(0.10f, 0.28f, 0.16f), new Color(0.30f, 0.17f, 0.10f), new Color(0.12f, 0.12f, 0.14f), new Color(0.42f, 0.10f, 0.10f) };
            Color Soft(Color c, float k) { float l = (c.r + c.g + c.b) / 3f; return Color.Lerp(new Color(l, l, l), c, k); }
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int slot = x / BAY, kind = ShopKinds[variant][slot], bx = x % BAY;
                    float fx = bx / (float)BAY, fy = y / (float)H;
                    Color c; float metal = 0f, smooth = 0.2f; Color glowC = Color.black;
                    bool door = fx > 0.70f && fx < 0.86f && fy > 0.05f && fy < 0.70f;
                    bool window = !door && fy > 0.12f && fy < 0.70f && fx > 0.04f && fx < 0.96f && !(fx > 0.68f && fx < 0.88f);
                    bool frame = fy > 0.05f && fy < 0.74f && fx > 0.025f && fx < 0.975f && !window && !door;
                    if (fy >= 0.80f)
                    {
                        // Sign band with blocky light "letters".
                        var sc = signs[slot];
                        bool letter = kind != 3 && fy > 0.86f && fy < 0.94f && fx > 0.22f && fx < 0.78f && (bx / 22) % 2 == 0 && Hash(bx / 22, kind, 9) > 0.2f;
                        c = letter ? new Color(0.92f, 0.90f, 0.84f) : sc; smooth = 0.5f;
                        glowC = letter ? new Color(1f, 0.95f, 0.8f) * 1.3f : Color.black;
                    }
                    else if (kind == 3 && (window || door))
                    {
                        // Shut: a ribbed grey shutter, no light behind it.
                        float rib = Mathf.Repeat(y / 7f, 1f) < 0.25f ? 0.78f : 1f;
                        c = new Color(0.42f, 0.43f, 0.44f) * rib * (0.92f + 0.08f * Fbm(x / 60f, y / 60f, 5)); metal = 0.6f; smooth = 0.35f;
                    }
                    else if (window || door)
                    {
                        float wy = (fy - 0.12f) / 0.58f; // 0 at the sill, 1 at the top of the glass
                        Color room;
                        if (kind == 0)
                        {
                            // Grocer: pale wall, shelves of goods in muted colours.
                            room = Color.Lerp(new Color(0.62f, 0.60f, 0.56f), new Color(0.78f, 0.77f, 0.74f), wy);
                            int shelf = Mathf.FloorToInt(wy * 6f); float inShelf = wy * 6f - shelf;
                            if (shelf >= 1 && shelf <= 4 && !door)
                            {
                                if (inShelf < 0.08f) room = new Color(0.30f, 0.29f, 0.28f);
                                else if (inShelf < 0.72f)
                                {
                                    int item = bx / 9; float h = Hash(item, shelf, 44);
                                    if (h > 0.25f && (bx % 9) > 0) room = Soft(Color.HSVToRGB(Hash(item / 3, shelf, 45), 0.25f + 0.25f * h, 0.45f + 0.35f * Hash(item, shelf, 46)), 0.6f);
                                }
                            }
                        }
                        else if (kind == 1)
                        {
                            // Cafe: warm dark wood, a counter, tables and pendant lamps.
                            room = Color.Lerp(new Color(0.30f, 0.20f, 0.13f), new Color(0.42f, 0.30f, 0.20f), wy);
                            if (wy < 0.32f && fx > 0.08f && fx < 0.62f) room = new Color(0.22f, 0.15f, 0.10f);            // counter
                            for (int t = 0; t < 3; t++)
                            {
                                float tx = 0.15f + t * 0.17f;
                                if (Mathf.Abs(fx - tx) < 0.05f && Mathf.Abs(wy - 0.40f) < 0.025f) room = new Color(0.16f, 0.12f, 0.09f); // table top
                                float dx = (fx - tx) * 4f, dy = (wy - 0.80f) * 2.2f;
                                if (dx * dx + dy * dy < 0.012f) room = new Color(1.6f, 1.25f, 0.8f);                      // pendant lamp
                                if (Mathf.Abs(fx - tx) < 0.002f && wy > 0.82f) room = new Color(0.1f, 0.1f, 0.1f);          // its cord
                            }
                        }
                        else if (kind == 4)
                        {
                            // Chemist: a bright white room, white shelves of small pale boxes, a green counter.
                            room = Color.Lerp(new Color(0.80f, 0.81f, 0.80f), new Color(0.92f, 0.93f, 0.92f), wy);
                            int shelf = Mathf.FloorToInt(wy * 7f); float inShelf = wy * 7f - shelf;
                            if (shelf >= 2 && shelf <= 5 && !door)
                            {
                                if (inShelf < 0.07f) room = new Color(0.70f, 0.71f, 0.70f);
                                else if (inShelf < 0.6f)
                                {
                                    int item = bx / 6; float h = Hash(item, shelf, 61);
                                    if (h > 0.2f && (bx % 6) > 0) room = Soft(Color.HSVToRGB(Hash(item / 4, shelf, 62), 0.18f, 0.75f + 0.2f * h), 0.5f);
                                }
                            }
                            if (wy < 0.26f && fx > 0.12f && fx < 0.58f) room = new Color(0.18f, 0.38f, 0.26f); // counter
                            if (wy > 0.94f && (bx % 40) > 8 && (bx % 40) < 32) room = new Color(1.6f, 1.6f, 1.55f);
                        }
                        else if (kind == 5)
                        {
                            // Bakery: warm tiled wall, racks of loaves, a lit glass display counter.
                            room = Color.Lerp(new Color(0.62f, 0.52f, 0.40f), new Color(0.74f, 0.64f, 0.50f), wy);
                            if (((bx / 14) + Mathf.FloorToInt(wy * 30f)) % 2 == 0) room *= 0.94f; // tiles
                            int rack = Mathf.FloorToInt(wy * 6f); float inRack = wy * 6f - rack;
                            if (rack >= 3 && rack <= 4 && !door && inRack > 0.15f && inRack < 0.65f)
                            {
                                float lx = Mathf.Repeat(bx / 16f, 1f) - 0.5f, ly = (inRack - 0.4f) * 3f;
                                if (lx * lx * 3f + ly * ly < 0.18f && Hash(bx / 16, rack, 71) > 0.2f) room = Color.Lerp(new Color(0.55f, 0.32f, 0.12f), new Color(0.78f, 0.55f, 0.25f), Hash(bx / 16, rack, 72));
                            }
                            if (wy < 0.34f && fx > 0.06f && fx < 0.64f)
                            {
                                room = new Color(0.95f, 0.85f, 0.65f) * 1.1f; // lit display
                                if (wy > 0.12f && wy < 0.24f && Mathf.Repeat(bx / 11f, 1f) < 0.7f) room = new Color(0.70f, 0.45f, 0.18f);
                                if (wy < 0.1f) room = new Color(0.25f, 0.18f, 0.12f);
                            }
                        }
                        else if (kind == 6)
                        {
                            // Barber: pale grey walls, a row of mirrors over black chairs, bright lights.
                            room = Color.Lerp(new Color(0.55f, 0.56f, 0.57f), new Color(0.66f, 0.67f, 0.68f), wy);
                            for (int t = 0; t < 4; t++)
                            {
                                float tx = 0.12f + t * 0.14f;
                                if (Mathf.Abs(fx - tx) < 0.045f && wy > 0.48f && wy < 0.86f) room = new Color(0.72f, 0.78f, 0.82f) * (0.9f + 0.2f * wy); // mirror
                                if (Mathf.Abs(fx - tx) < 0.035f && wy > 0.12f && wy < 0.42f) room = new Color(0.06f, 0.06f, 0.07f);                       // chair
                            }
                            if (wy < 0.1f && ((bx / 12) + (y / 12)) % 2 == 0) room = new Color(0.2f, 0.2f, 0.21f); // chequered floor
                            if (wy > 0.95f && (bx % 56) > 16 && (bx % 56) < 40) room = new Color(1.5f, 1.5f, 1.45f);
                        }
                        else if (kind == 7)
                        {
                            // Eating house (lokanta): white tiles below, warm cream above, a steel counter of trays
                            // of food at the front and the doner spit glowing at one end.
                            room = wy < 0.45f ? new Color(0.80f, 0.79f, 0.76f) * (((bx / 10) + Mathf.FloorToInt(wy * 40f)) % 2 == 0 ? 0.96f : 1f)
                                              : Color.Lerp(new Color(0.70f, 0.58f, 0.40f), new Color(0.78f, 0.66f, 0.46f), wy);
                            if (wy < 0.3f && fx > 0.06f && fx < 0.64f)
                            {
                                room = new Color(0.55f, 0.56f, 0.58f); // steel
                                if (wy > 0.18f && wy < 0.28f && Mathf.Repeat(bx / 24f, 1f) < 0.82f)
                                    room = Color.Lerp(new Color(0.55f, 0.22f, 0.08f), new Color(0.75f, 0.55f, 0.20f), Hash(bx / 24, 7, 81)); // trays
                            }
                            if (Mathf.Abs(fx - 0.12f) < 0.025f && wy > 0.32f && wy < 0.78f) room = new Color(0.45f, 0.24f, 0.10f) * (0.85f + 0.3f * Mathf.Sin(wy * 60f)); // doner
                            if (Mathf.Abs(fx - 0.16f) < 0.012f && wy > 0.3f && wy < 0.8f) room = new Color(1.4f, 0.6f, 0.2f); // its grill
                            if (wy > 0.94f && (bx % 60) > 20 && (bx % 60) < 40) room = new Color(1.4f, 1.3f, 1.1f);
                        }
                        else if (kind == 8)
                        {
                            // Phone shop: a bright white room, dark wall panels with rows of phones, a counter.
                            room = Color.Lerp(new Color(0.84f, 0.85f, 0.86f), new Color(0.92f, 0.93f, 0.94f), wy);
                            if (wy > 0.35f && wy < 0.85f && fx > 0.08f && fx < 0.62f)
                            {
                                room = new Color(0.16f, 0.17f, 0.19f);
                                float row = Mathf.Repeat(wy * 9f, 1f);
                                if (row > 0.25f && row < 0.85f && Mathf.Repeat(bx / 14f, 1f) > 0.35f) room = Hash(bx / 14, Mathf.FloorToInt(wy * 9f), 83) > 0.5f ? new Color(0.05f, 0.05f, 0.07f) : new Color(0.55f, 0.58f, 0.62f);
                            }
                            if (wy < 0.24f && fx > 0.2f && fx < 0.6f) room = new Color(0.90f, 0.90f, 0.90f);
                            if (wy > 0.94f) room = new Color(1.3f, 1.35f, 1.4f) * (bx % 30 < 20 ? 1f : 0.6f);
                        }
                        else if (kind == 9)
                        {
                            // Estate agent, closed: a dim office behind a window papered with listings.
                            room = Color.Lerp(new Color(0.40f, 0.40f, 0.38f), new Color(0.50f, 0.50f, 0.48f), wy);
                            if (wy < 0.3f && fx > 0.1f && fx < 0.6f) room = new Color(0.30f, 0.24f, 0.18f); // desks
                            float sx = Mathf.Repeat(fx * 14f, 1f), sy = Mathf.Repeat(wy * 6f, 1f);
                            if (window && wy > 0.2f && wy < 0.86f && sx > 0.12f && sx < 0.88f && sy > 0.1f && sy < 0.9f && Hash(Mathf.FloorToInt(fx * 14f), Mathf.FloorToInt(wy * 6f), 91) > 0.25f)
                            {
                                // A sheet stuck to the glass: white, a photo block and lines of text.
                                room = new Color(5.5f, 5.5f, 5.3f) * (sy > 0.55f && sx > 0.2f && sx < 0.8f ? 0.55f : (Mathf.Repeat(sy * 9f, 1f) < 0.4f ? 0.85f : 1f));
                            }
                        }
                        else
                        {
                            // Clothes: a white room, a rail with a few garments, spot lights.
                            room = Color.Lerp(new Color(0.46f, 0.43f, 0.39f), new Color(0.58f, 0.55f, 0.50f), wy); // warm off-white, not a light box at night
                            if (Mathf.Abs(wy - 0.78f) < 0.008f && fx > 0.08f && fx < 0.62f) room = new Color(0.25f, 0.25f, 0.26f); // rail
                            int item = Mathf.FloorToInt((fx - 0.1f) / 0.07f);
                            float ix = 0.1f + item * 0.07f + 0.035f;
                            if (fx > 0.1f && fx < 0.6f && Hash(item, 3, 51) > 0.3f && Mathf.Abs(fx - ix) < 0.022f && wy > 0.38f && wy < 0.77f)
                                room = Soft(Color.HSVToRGB(Hash(item, 3, 52), 0.25f, 0.25f + 0.5f * Hash(item, 3, 53)), 0.5f);
                            if (wy > 0.95f && (bx % 64) > 26 && (bx % 64) < 38) room = new Color(1.2f, 1.15f, 1.05f);
                        }
                        if (kind == 0 && wy > 0.93f && (bx % 48) > 12 && (bx % 48) < 36) room = new Color(1.5f, 1.48f, 1.4f); // ceiling lights
                        room *= 0.88f + 0.12f * Fbm(x / 40f, y / 40f, 31);
                        // Glass: the albedo is the dim room seen through it; reflections come from the glossy surface.
                        c = room * 0.16f;
                        metal = 0.3f; smooth = 0.96f - 0.12f * Fbm(x / 18f, y / 18f, 37); // smudged, and mirroring the street more
                        // Lit warm (3500-4000 K), and two of the four bays closed with the lights off: a street
                        // of shops at night is half dark, not a row of white light boxes (critic, round 57).
                        bool closed = kind == 2 || kind == 6 || kind == 9;
                        glowC = room * new Color(1f, 0.86f, 0.66f) * (closed ? 0.06f : 0.6f);
                        // Dust and splashes up the bottom of the glass.
                        float grime = window ? Mathf.Clamp01(1f - wy / 0.14f) * (0.6f + 0.4f * Fbm(x / 9f, y / 30f, 38)) : 0f;
                        if (grime > 0f) { c = Color.Lerp(c, new Color(0.30f, 0.28f, 0.25f), grime * 0.55f); smooth -= grime * 0.4f; glowC *= 1f - grime * 0.6f; }
                        if (window && (Mathf.Abs(fx - 0.36f) < 0.006f)) { c = new Color(0.15f, 0.15f, 0.16f); glowC = Color.black; }
                    }
                    else if (frame || (fy >= 0.74f && fy < 0.80f)) { c = new Color(0.13f, 0.13f, 0.14f); metal = 0.7f; smooth = 0.55f; }
                    else { c = new Color(0.36f, 0.35f, 0.34f) * (0.9f + Hash(x, y, 2) * 0.15f); }
                    c.a = 1f;
                    a[y * W + x] = c; g[y * W + x] = new Color(metal, 0f, 0f, smooth); e[y * W + x] = glowC;
                }
            albedo.SetPixels(a); albedo.Apply(true); gloss.SetPixels(g); gloss.Apply(true); glow.SetPixels(e); glow.Apply(true);
            return (albedo, gloss, glow);
        }

        /// <summary>A facade tile of 4 x 4 windows: colour, gloss (smoothness in alpha) and night glow.</summary>
        /// <summary>How much of the sky a pane mirrors (the occlusion map's green channel, which in URP dims
        /// reflections too): one reflection cube gave every window the same flat sky. Real panes each catch
        /// something else, the street and the houses opposite low down, more sky near the top.</summary>
        static float PaneShade(int px, int py, float up, bool glass)
        {
            if (!glass) return 1f;
            return Mathf.Max(0.6f, (0.75f + Hash(px, py, 77) * 0.25f) * Mathf.Lerp(0.8f, 1f, up));
        }

        /// <summary>An apartment wall: four bays (3.3 m) across and four floors (3 m) up. Plaster with streaks of
        /// dirt under the sills; white PVC windows with a centre mullion; behind them a net curtain, coloured
        /// drapes drawn to the sides, or a roller shutter part way down; a lit few at night, some by a TV.</summary>
        static (Texture2D, Texture2D, Texture2D) AptTex(Color wall, int seed)
        {
            const int N = 512, CELL = N / 4;
            var albedo = NewTex("Apt" + seed, N, false);
            var gloss = NewTex("AptGloss" + seed, N, true);
            var glow = NewTex("AptGlow" + seed, N, false);
            var a = new Color[N * N]; var g = new Color[N * N]; var e = new Color[N * N];
            Color pvc = new Color(0.90f, 0.90f, 0.88f), glassC = new Color(0.10f, 0.12f, 0.13f);
            Color[] drapes = { Desat(new Color(0.45f, 0.18f, 0.16f), 0.4f), Desat(new Color(0.62f, 0.52f, 0.38f), 0.3f), Desat(new Color(0.30f, 0.34f, 0.27f), 0.4f), Desat(new Color(0.50f, 0.44f, 0.50f), 0.3f), new Color(0.66f, 0.63f, 0.56f) };
            const int L = 30, R = CELL - 30, B = 36, T = 112; // the window opening, in pixels of a cell
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int cx = x / CELL, cy = y / CELL, lx = x % CELL, ly = y % CELL;
                    float h1 = Hash(cx, cy, seed), h2 = Hash(cx, cy, seed + 5), h3 = Hash(cx, cy, seed + 9);
                    bool open = lx >= L && lx < R && ly >= B && ly < T;
                    bool frame = open && (lx < L + 4 || lx >= R - 4 || ly < B + 4 || ly >= T - 4 || Mathf.Abs(lx - CELL / 2) < 2);
                    bool sill = !open && lx >= L - 4 && lx < R + 4 && ly >= B - 5 && ly < B;
                    Color c; float s = 0.1f, metal = 0f, sky = 1f; Color glowC = Color.black;
                    if (frame) { c = pvc; s = 0.45f; }
                    else if (open)
                    {
                        float f = (ly - B) / (float)(T - B); // 0 at the sill, 1 at the top
                        c = glassC * (0.75f + h1 * 0.5f); s = 0.9f; metal = 0.25f; sky = Mathf.Lerp(0.75f, 1f, f);
                        bool shutter = h2 < 0.28f && f > 1f - (0.25f + 0.75f * h3);
                        bool net = !shutter && h2 > 0.4f;
                        bool drape = !shutter && h3 > 0.45f && (lx < L + 4 + 14 || lx >= R - 4 - 14);
                        if (shutter) { c = new Color(0.70f, 0.68f, 0.63f) * (ly % 5 == 0 ? 0.8f : 1f); s = 0.3f; metal = 0f; }
                        else if (drape) { c = drapes[(int)(h1 * 97) % drapes.Length] * (0.42f + 0.16f * Mathf.Sin(lx * 0.8f) + 0.05f * Mathf.Sin(ly * 0.21f + lx)); metal = 0.03f; } // folds
                        else if (net) { c = new Color(0.74f, 0.73f, 0.69f) * (0.5f + 0.06f * Mathf.Sin(lx * 0.9f)); metal = 0.12f; }
                        // At night 40% lit: warm lamps, one in eight a TV's blue; through curtains a softer glow.
                        float lit = Hash(cx, cy, seed + 99);
                        if (!shutter && lit > 0.6f)
                        {
                            glowC = lit > 0.95f ? new Color(0.45f, 0.56f, 0.85f) * 0.35f
                                  : Color.Lerp(new Color(1f, 0.70f, 0.42f), new Color(1f, 0.86f, 0.66f), Hash(cx, cy, seed + 7));
                            glowC *= drape || net ? 0.75f : 0.55f;
                        }
                    }
                    else
                    {
                        float dirt = Fbm(x / 60f, y / 60f, seed) * 0.10f;
                        // Rain carries dust down from each sill.
                        if (lx >= L && lx < R && ly < B - 5 && ly > 6) dirt += 0.26f * Fbm(x / 6f, y / 90f, seed + 3) * Mathf.Pow(1f - ly / (float)B, 0.7f); // darker drips under the sills (critic, round 56)
                        // Grey streaks down the whole wall from the slab edges, and a darker band under each slab.
                        dirt += 0.06f * Fbm(x / 4f, y / 200f, seed + 4);
                        if (ly < 10) dirt += 0.05f;
                        c = sill ? wall * 1.05f : ly < 4 ? wall * 0.88f : wall * (1f - dirt);
                    }
                    c.a = 1f;
                    a[y * N + x] = c;
                    e[y * N + x] = glowC;
                    g[y * N + x] = new Color(metal, sky, 0f, s);
                }
            albedo.SetPixels(a); albedo.Apply(true);
            gloss.SetPixels(g); gloss.Apply(true);
            glow.SetPixels(e); glow.Apply(true);
            return (albedo, gloss, glow);
        }

        static (Texture2D, Texture2D, Texture2D) FacadeTex(Color wall, Color glass, int seed)
        {
            const int N = 512, CELL = N / 4;
            var albedo = NewTex("Facade" + seed, N, false);
            var gloss = NewTex("FacadeGloss" + seed, N, true);
            var glow = NewTex("FacadeGlow" + seed, N, false);
            var a = new Color[N * N]; var g = new Color[N * N]; var e = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int cx = x / CELL, cy = y / CELL, lx = x % CELL, ly = y % CELL;
                    bool window = lx > 18 && lx < CELL - 18 && ly > 22 && ly < CELL - 26;
                    bool frame = !window && lx > 14 && lx < CELL - 14 && ly > 18 && ly < CELL - 22;
                    bool ledge = ly <= 6;
                    float dirt = Fbm(x / 70f, y / 70f, seed) * 0.12f;
                    Color c; float s; float metalPane = 0f;
                    if (window)
                    {
                        // Dark glass, each pane up to 30% lighter or darker than the next. Behind it, a third
                        // have a blind let down anywhere from a fifth to all the way, a few a curtain drawn to
                        // one side, and one in seven a dark room.
                        c = glass * 0.8f * (0.7f + Hash(cx, cy, seed) * 0.6f);
                        s = 0.88f + Hash(cx, cy, seed + 43) * 0.09f;
                        metalPane = 0.35f;
                        const int TOP = CELL - 26, BOTTOM = 22;
                        float blind = Hash(cx, cy, seed + 41), down = 0.2f + 0.8f * Hash(cx, cy, seed + 42);
                        var cloth = Color.Lerp(new Color(0.62f, 0.60f, 0.56f), new Color(0.66f, 0.58f, 0.46f), Hash(cx, cy, seed + 44)) * 0.5f;
                        if (blind < 0.35f && ly > TOP - (int)((TOP - BOTTOM) * down)) { c = cloth * (ly % 6 == 0 ? 0.85f : 1f); metalPane = 0.1f; }
                        else if (blind > 0.92f && lx < 18 + (CELL - 36) * 0.3f) { c = cloth; metalPane = 0.1f; }
                        else if (blind > 0.78f) c *= 0.45f;
                        // The pane sits back in the wall: the reveal shades its top and one side.
                        if (ly > TOP - 5 || lx < 23) c *= 0.6f;
                        bool lit = Hash(cx, cy, seed + 99) > 0.55f;
                        e[y * N + x] = lit ? new Color(1f, 0.78f, 0.48f) * (0.7f + Hash(cx, cy, seed + 7) * 0.3f) : Color.black;
                    }
                    else
                    {
                        c = frame ? wall * 0.55f : ledge ? wall * 0.8f : wall * (1f - dirt);
                        s = frame ? 0.5f : 0.12f;
                        e[y * N + x] = Color.black;
                    }
                    c.a = 1f;
                    a[y * N + x] = c;
                    g[y * N + x] = new Color(metalPane, PaneShade(cx, cy + seed * 17, ly / (float)CELL, window), 0f, s);
                }
            albedo.SetPixels(a); albedo.Apply(true);
            gloss.SetPixels(g); gloss.Apply(true);
            glow.SetPixels(e); glow.Apply(true);
            return (albedo, gloss, glow);
        }

        // ------------------------------------------------------------ meshes

        static Mesh cube, cylinder, sphere, trunk, quad;
        static readonly Mesh[] canopies = new Mesh[3];

        /// <summary>A trunk 1 m tall standing on its base, thinner at the top.</summary>
        public static Mesh Trunk
        {
            get
            {
                if (trunk != null) return trunk;
                const int SEG = 10;
                var v = new List<Vector3>(); var t = new List<int>();
                for (int k = 0; k <= SEG; k++)
                {
                    float a = 2 * Mathf.PI * k / SEG;
                    v.Add(new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f));
                    v.Add(new Vector3(Mathf.Cos(a + 0.3f) * 0.28f, 1f, Mathf.Sin(a + 0.3f) * 0.28f));
                    if (k > 0) { int i = 2 * k; t.AddRange(new[] { i - 2, i - 1, i, i, i - 1, i + 1 }); }
                }
                trunk = new Mesh { name = "Trunk" };
                trunk.SetVertices(v); trunk.SetTriangles(t, 0); trunk.RecalculateNormals();
                return trunk;
            }
        }

        /// <summary>A lumpy ball of leaves (radius about 0.5), in three shapes.</summary>
        public static Mesh Canopy(int variant)
        {
            if (canopies[variant] != null) return canopies[variant];
            var src = Sphere;
            var verts = src.vertices;
            for (int i = 0; i < verts.Length; i++)
            {
                var p = verts[i] * 2f;
                float n = Mathf.PerlinNoise(p.x * 1.7f + variant * 7.3f + 10f, p.y * 1.7f + p.z * 1.3f + 4f)
                        + 0.5f * Mathf.PerlinNoise(p.z * 3.9f + variant * 2.1f, p.x * 3.1f + p.y * 2.7f + 20f);
                verts[i] *= 0.8f + 0.42f * n;
            }
            var m = new Mesh { name = "Canopy" + variant };
            m.vertices = verts; m.uv = src.uv; m.triangles = src.triangles;
            m.RecalculateNormals(); m.RecalculateBounds();
            return canopies[variant] = m;
        }

        
        public static Mesh Cube => cube != null ? cube : cube = Primitive(PrimitiveType.Cube);
        public static Mesh Cylinder => cylinder != null ? cylinder : cylinder = Primitive(PrimitiveType.Cylinder);
        public static Mesh Quad => quad != null ? quad : quad = Primitive(PrimitiveType.Quad);
        public static Mesh Sphere => sphere != null ? sphere : sphere = Primitive(PrimitiveType.Sphere);
        static Mesh capsule;
        public static Mesh Capsule => capsule != null ? capsule : capsule = Primitive(PrimitiveType.Capsule);

        static Mesh Primitive(PrimitiveType type)
        {
            var go = GameObject.CreatePrimitive(type);
            var mesh = go.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(go);
            return mesh;
        }

        /// <summary>A box whose top is narrower than its bottom, for the car's cabin.</summary>
        public static Mesh TaperedBox(float bottomLen, float bottomWid, float topLen, float topWid, float height, float topShift)
        {
            float bl = bottomLen / 2, bw = bottomWid / 2, tl = topLen / 2, tw = topWid / 2;
            var v = new[]
            {
                new Vector3(-bw, 0, -bl), new Vector3(bw, 0, -bl), new Vector3(bw, 0, bl), new Vector3(-bw, 0, bl),
                new Vector3(-tw, height, -tl + topShift), new Vector3(tw, height, -tl + topShift), new Vector3(tw, height, tl + topShift), new Vector3(-tw, height, tl + topShift),
            };
            int[][] faces = { new[] { 4, 5, 6, 7 }, new[] { 0, 3, 2, 1 }, new[] { 0, 1, 5, 4 }, new[] { 1, 2, 6, 5 }, new[] { 2, 3, 7, 6 }, new[] { 3, 0, 4, 7 } };
            var verts = new List<Vector3>(); var tris = new List<int>();
            foreach (var f in faces)
            {
                int b = verts.Count;
                foreach (int i in f) verts.Add(v[i]);
                tris.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
            }
            var mesh = new Mesh { name = "Cabin" };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A car facing +Z (see CarModel). Returns the brake-light renderers.</summary>
        public static GameObject Car(string name, Color paint, bool viz, out List<Renderer> brakeLights) => CarModel.Build(name, paint, viz, out brakeLights);

        public static GameObject Part(GameObject parent, Mesh mesh, Material mat, Vector3 pos, Vector3 scale)
        {
            var go = new GameObject(mesh.name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.On;
            return go;
        }
    }
}
