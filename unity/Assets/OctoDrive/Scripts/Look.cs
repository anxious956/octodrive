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

        public static readonly Color[] Paints =
        {
            new Color(0.10f, 0.24f, 0.45f), new Color(0.55f, 0.07f, 0.07f), new Color(0.22f, 0.24f, 0.27f),
            new Color(0.80f, 0.80f, 0.78f), new Color(0.08f, 0.32f, 0.22f), new Color(0.62f, 0.42f, 0.12f),
            new Color(0.04f, 0.045f, 0.05f), new Color(0.32f, 0.24f, 0.45f),
        };

        public static Material Get(string name)
        {
            if (cache.TryGetValue(name, out var m) && m != null) return m;
            m = Resources.Load<Material>(Folder + "/" + name);
            if (m == null) m = Make(name);
            else Restore(m);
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
        }

        /// <summary>Names of every material Make knows, so the editor setup can save them all.</summary>
        public static readonly string[] All =
        {
            "Asphalt", "Concrete", "Curb", "Grass", "Ground", "LineWhite", "LineYellow", "Facade0", "Facade1", "Facade2",
            "Facade3", "Facade4", "Facade5", "Tower", "Shop", "Trim", "Leaves2", "Roof", "Bark", "Leaves", "Metal", "LampOn", "LampRed", "LampYellow", "LampGreen", "LampOff",
            "Glass", "Tyre", "Rim", "Caliper", "Headlight", "Taillight", "BrakeOn", "Chrome",
            "Rain", "VizGround", "VizRoad", "VizLine", "VizCar", "VizEgo", "VizPath", "VizStop", "VizGo",
        };

        static Shader Lit => Shader.Find("Universal Render Pipeline/Lit");
        static Shader Unlit => Shader.Find("Universal Render Pipeline/Unlit");

        public static Material Make(string name)
        {
            switch (name)
            {
                case "Asphalt": return Surface(name, AsphaltTex(), AsphaltNormal(), 0.38f, 0f, new Vector2(0.125f, 0.125f));
                case "Concrete": return Surface(name, PavementTex(), null, 0.18f, 0f, new Vector2(0.5f, 0.5f));
                case "Curb": return Solid(name, new Color(0.62f, 0.62f, 0.60f), 0.15f);
                case "Grass": return Surface(name, NoiseTex(new Color(0.24f, 0.36f, 0.15f), new Color(0.36f, 0.48f, 0.20f), 3), null, 0.05f, 0f, new Vector2(0.2f, 0.2f));
                case "Ground": return Surface(name, NoiseTex(new Color(0.30f, 0.37f, 0.20f), new Color(0.42f, 0.44f, 0.28f), 5), null, 0.05f, 0f, new Vector2(0.05f, 0.05f));
                case "LineWhite": return Solid(name, new Color(0.86f, 0.86f, 0.84f), 0.35f);
                case "LineYellow": return Solid(name, new Color(0.85f, 0.65f, 0.15f), 0.35f);
                case "Facade0": return Facade(name, new Color(0.85f, 0.83f, 0.79f), new Color(0.16f, 0.22f, 0.29f), 11);
                case "Facade1": return Facade(name, new Color(0.55f, 0.36f, 0.28f), new Color(0.12f, 0.16f, 0.20f), 12);
                case "Facade2": return Facade(name, new Color(0.70f, 0.73f, 0.77f), new Color(0.20f, 0.30f, 0.38f), 13);
                case "Facade3": return Facade(name, new Color(0.30f, 0.32f, 0.35f), new Color(0.26f, 0.36f, 0.44f), 14);
                case "Facade4": return Facade(name, new Color(0.78f, 0.70f, 0.56f), new Color(0.14f, 0.18f, 0.22f), 15);
                case "Facade5": return Facade(name, new Color(0.42f, 0.20f, 0.16f), new Color(0.10f, 0.13f, 0.16f), 16);
                case "Tower": return Tex3(name, TowerTex());
                case "Shop": return Tex3(name, ShopTex());
                case "Trim": return Solid(name, new Color(0.58f, 0.57f, 0.55f), 0.25f);
                case "Leaves2": return Surface(name, NoiseTex(new Color(0.20f, 0.28f, 0.08f), new Color(0.42f, 0.48f, 0.18f), 22), null, 0.12f, 0f, Vector2.one);
                case "Roof": return Solid(name, new Color(0.33f, 0.34f, 0.35f), 0.1f);
                case "Bark": return Solid(name, new Color(0.30f, 0.23f, 0.17f), 0.05f);
                case "Leaves": return Surface(name, NoiseTex(new Color(0.16f, 0.30f, 0.10f), new Color(0.30f, 0.45f, 0.16f), 21), null, 0.12f, 0f, Vector2.one);
                case "Metal": return Solid(name, new Color(0.11f, 0.12f, 0.13f), 0.45f, 0.6f);
                case "LampOn": return Glow(name, new Color(1f, 0.93f, 0.78f), 3f);
                case "LampRed": return Glow(name, new Color(1f, 0.04f, 0.02f), 3.5f);
                case "LampYellow": return Glow(name, new Color(1f, 0.55f, 0.02f), 3.5f);
                case "LampGreen": return Glow(name, new Color(0.05f, 1f, 0.35f), 3.5f);
                case "LampOff": return Solid(name, new Color(0.05f, 0.05f, 0.05f), 0.9f);
                case "Glass": return Solid(name, new Color(0.03f, 0.04f, 0.05f), 0.95f, 0.2f);
                case "Tyre": return Solid(name, new Color(0.035f, 0.035f, 0.037f), 0.35f);
                case "Rim": return Solid(name, new Color(0.62f, 0.63f, 0.66f), 0.82f, 1f);
                case "Caliper": return Solid(name, new Color(0.7f, 0.05f, 0.04f), 0.7f, 0.2f);
                case "Chrome": return Solid(name, new Color(0.8f, 0.8f, 0.82f), 0.9f, 1f);
                case "Headlight": return Glow(name, new Color(1f, 0.97f, 0.9f), 1.5f);
                case "Taillight": return Glow(name, new Color(0.8f, 0.02f, 0.02f), 0.6f);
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

        static Material Facade(string name, Color wall, Color glass, int seed)
        {
            var (albedo, gloss, glow) = FacadeTex(wall, glass, seed);
            var m = Solid(name, Color.white, 1f, 0f);
            m.SetTexture("_BaseMap", albedo);
            m.SetTexture("_MetallicGlossMap", gloss);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Smoothness", 1f);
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
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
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
                    float v = 0.16f + large * 0.07f + (grain - 0.5f) * 0.06f + (grain > 0.985f ? 0.12f : 0f);
                    px[y * N + x] = new Color(v, v * 1.01f, v * 1.04f, 1f);
                }
            t.SetPixels(px); t.Apply(true);
            return t;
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
                        float tint = Hash(panel, floor, 4) * 0.08f;
                        c = new Color(0.10f + tint, 0.20f + tint, 0.27f + tint) * (0.85f + 0.3f * fy / FLOOR);
                        metal = 0.35f; smooth = 0.96f;
                        bool lit = Hash(panel, floor, 5) > 0.5f;
                        e[y * N + x] = lit ? new Color(0.85f, 0.92f, 1f) * (0.5f + Hash(panel, floor, 6) * 0.5f) : Color.black;
                    }
                    c.a = 1f;
                    a[y * N + x] = c; g[y * N + x] = new Color(metal, 0f, 0f, smooth);
                }
            albedo.SetPixels(a); albedo.Apply(true); gloss.SetPixels(g); gloss.Apply(true); glow.SetPixels(e); glow.Apply(true);
            return (albedo, gloss, glow);
        }

        /// <summary>One shopfront, 8 m wide and 4.6 m tall: base, big windows, door, sign band.</summary>
        static (Texture2D, Texture2D, Texture2D) ShopTex()
        {
            const int W = 512, H = 512;
            var albedo = NewTex("Shop", W, false); var gloss = NewTex("ShopGloss", W, true); var glow = NewTex("ShopGlow", W, false);
            var a = new Color[W * H]; var g = new Color[W * H]; var e = new Color[W * H];
            Color[] signs = { new Color(0.55f, 0.08f, 0.08f), new Color(0.08f, 0.22f, 0.40f), new Color(0.10f, 0.30f, 0.18f), new Color(0.12f, 0.12f, 0.13f) };
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float fx = x / (float)W, fy = y / (float)H;
                    Color c; float metal = 0f, smooth = 0.2f; Color glowC = Color.black;
                    bool door = fx > 0.70f && fx < 0.86f && fy > 0.05f && fy < 0.70f;
                    bool window = !door && fy > 0.12f && fy < 0.70f && fx > 0.04f && fx < 0.96f && !(fx > 0.68f && fx < 0.88f);
                    bool frame = fy > 0.05f && fy < 0.74f && fx > 0.025f && fx < 0.975f && !window && !door;
                    if (fy >= 0.80f)
                    {
                        // Sign band with blocky light "letters".
                        var sc = signs[1];
                        bool letter = fy > 0.86f && fy < 0.94f && fx > 0.18f && fx < 0.82f && (x / 22) % 2 == 0 && Hash(x / 22, 0, 9) > 0.2f;
                        c = letter ? new Color(0.95f, 0.92f, 0.85f) : sc; smooth = 0.5f;
                        glowC = letter ? new Color(1f, 0.95f, 0.8f) * 1.5f : Color.black;
                    }
                    else if (window || door)
                    {
                        float inside = Fbm(x / 40f, y / 40f, 31);
                        c = new Color(0.07f, 0.09f, 0.11f) + new Color(0.03f, 0.025f, 0.02f) * inside;
                        metal = 0.3f; smooth = 0.95f;
                        glowC = new Color(1f, 0.84f, 0.62f) * (0.55f + 0.35f * (1f - fy) + Hash(x / 128, 0, 12) * 0.15f);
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
                    Color c; float s;
                    if (window)
                    {
                        float shade = Hash(cx, cy, seed) * 0.12f;
                        c = glass * (0.9f + shade) + new Color(0.02f, 0.02f, 0.02f) * (ly / (float)CELL);
                        s = 0.92f;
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
                    g[y * N + x] = new Color(0f, 0f, 0f, s);
                }
            albedo.SetPixels(a); albedo.Apply(true);
            gloss.SetPixels(g); gloss.Apply(true);
            glow.SetPixels(e); glow.Apply(true);
            return (albedo, gloss, glow);
        }

        // ------------------------------------------------------------ meshes

        static Mesh cube, cylinder, sphere, trunk;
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
        public static Mesh Sphere => sphere != null ? sphere : sphere = Primitive(PrimitiveType.Sphere);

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

        // ------------------------------------------------------------ the car body

        const float L = 2.3f;               // half length
        const float WHEEL_Z = 1.42f, WHEEL_R = 0.36f, ARCH_R = 0.43f;
        static Mesh bodyMesh, cabinGlassMesh;

        static float Smooth(float a, float b, float t) { t = Mathf.Clamp01(t); t = t * t * (3 - 2 * t); return a + (b - a) * t; }

        /// <summary>Profile through (z, y) points, smoothly joined; z falls from first to last.</summary>
        static float Profile(float z, params float[] zy)
        {
            if (z >= zy[0]) return zy[1];
            for (int k = 2; k < zy.Length; k += 2)
                if (z >= zy[k]) return Smooth(zy[k + 1], zy[k - 1], (z - zy[k]) / (zy[k - 2] - zy[k]));
            return zy[zy.Length - 1];
        }

        static float HalfWidth(float z)
        {
            float t = Mathf.Abs(z) / L;
            return 0.93f * Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(t, 5f)), 0.2f) * (z > 0 ? 1f - 0.05f * t : 1f);
        }

        static float BodyTop(float z) => Profile(z, 2.3f, 0.66f, 2.0f, 0.80f, 1.0f, 0.90f, 0.85f, 0.93f, -1.5f, 0.97f, -2.1f, 0.95f, -2.3f, 0.82f);

        static float BodyBottom(float z)
        {
            float y = 0.27f + 0.13f * Mathf.Pow(Mathf.Abs(z) / L, 6f);
            foreach (float wz in new[] { WHEEL_Z, -WHEEL_Z })
            {
                float d = Mathf.Abs(z - wz);
                if (d < ARCH_R) y = Mathf.Max(y, WHEEL_R + 0.02f + Mathf.Sqrt(ARCH_R * ARCH_R - d * d));
            }
            return y;
        }

        /// <summary>The lower body: rounded (superellipse) sections lofted from nose to tail, with wheel arches.</summary>
        static Mesh BuildBody()
        {
            const int STATIONS = 120, RING = 36;
            var verts = new List<Vector3>(); var tris = new List<int>();
            for (int k = 0; k <= STATIONS; k++)
            {
                float t = -Mathf.Cos(Mathf.PI * k / STATIONS);  // denser near the ends
                float z = t * L;
                float w = HalfWidth(z), top = BodyTop(z), bottom = BodyBottom(z);
                // Round the nose and tail in side view as well as in plan.
                float end = Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(Mathf.Abs(t), 8f)), 0.125f);
                float cy = (top + bottom) / 2, h = (top - bottom) / 2 * (0.55f + 0.45f * end);
                for (int r = 0; r < RING; r++)
                {
                    float a = 2 * Mathf.PI * r / RING;
                    float c = Mathf.Cos(a), sn = Mathf.Sin(a);
                    float x = w * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.4f);
                    float y = h * Mathf.Sign(sn) * Mathf.Pow(Mathf.Abs(sn), sn > 0 ? 0.3f : 0.5f);
                    x *= 1f - 0.06f * Mathf.Max(0f, sn); // sides lean in towards the top
                    verts.Add(new Vector3(x, cy + y, z));
                }
                if (k > 0)
                    for (int r = 0; r < RING; r++)
                    {
                        int a0 = (k - 1) * RING + r, a1 = (k - 1) * RING + (r + 1) % RING, b0 = k * RING + r, b1 = k * RING + (r + 1) % RING;
                        tris.AddRange(new[] { a0, a1, b1, a0, b1, b0 });
                    }
            }
            var mesh = new Mesh { name = "Car body" };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>The cabin: glass all round with a painted roof, sloping windscreen and rear window.</summary>
        static Mesh BuildCabin()
        {
            const int STATIONS = 60;
            const float FRONT = 1.05f, BACK = -1.98f;
            var verts = new List<Vector3>(); var glass = new List<int>(); var roof = new List<int>();
            // Section points from right-bottom over the roof to left-bottom.
            float[] across = { 1f, 0.97f, 0.86f, 0.5f, 0f, -0.5f, -0.86f, -0.97f, -1f };
            int RING = across.Length;
            for (int k = 0; k <= STATIONS; k++)
            {
                float z = Mathf.Lerp(FRONT, BACK, k / (float)STATIONS);
                float baseY = BodyTop(z) - 0.03f;
                float roofY = Profile(z, FRONT, baseY + 0.02f, 0.0f, 1.42f, -0.55f, 1.43f, BACK, baseY + 0.02f); // long fastback
                // Windscreen and rear window curve rather than run straight.
                float wb = HalfWidth(z) * 0.93f, wt = wb * 0.80f;
                for (int r = 0; r < RING; r++)
                {
                    float u = across[r], au = Mathf.Abs(u);
                    float y = au > 0.95f ? Mathf.Lerp(baseY, roofY - 0.08f, (1f - au) / 0.05f) : roofY - 0.08f * Mathf.Pow(au / 0.95f, 3f);
                    float x = (au > 0.95f ? Mathf.Lerp(wb, wt, (1f - au) / 0.05f) : wt * au / 0.95f) * Mathf.Sign(u);
                    verts.Add(new Vector3(x, y, z));
                }
                if (k > 0)
                {
                    // Glass roof like a modern EV; painted pillars and roof rails frame it.
                    bool bPillar = z < -0.28f && z > -0.42f;
                    for (int r = 0; r < RING - 1; r++)
                    {
                        int a0 = (k - 1) * RING + r, a1 = a0 + 1, b0 = k * RING + r, b1 = b0 + 1;
                        bool rail = r == 1 || r == RING - 3;
                        bool pillar = bPillar && (r == 0 || r == RING - 2);
                        (rail || pillar ? roof : glass).AddRange(new[] { a0, b1, a1, a0, b0, b1 });
                    }
                }
            }
            var mesh = new Mesh { name = "Car cabin", subMeshCount = 2 };
            mesh.SetVertices(verts); mesh.SetTriangles(glass, 0); mesh.SetTriangles(roof, 1);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh tyreMesh, rimMesh;

        /// <summary>A surface turned round the X axis from (radius, x) points.</summary>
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

        static void BuildWheelMeshes()
        {
            // Tyre: rounded shoulders and a sidewall that bulges a little.
            var v = new List<Vector3>(); var t = new List<int>();
            Lathe(v, t, new[] {
                new Vector2(0.24f, 0.10f), new Vector2(0.31f, 0.112f), new Vector2(0.345f, 0.10f), new Vector2(0.36f, 0.07f),
                new Vector2(0.362f, 0f), new Vector2(0.36f, -0.07f), new Vector2(0.345f, -0.10f), new Vector2(0.31f, -0.112f), new Vector2(0.24f, -0.10f) }, 40);
            tyreMesh = new Mesh { name = "Tyre" }; tyreMesh.SetVertices(v); tyreMesh.SetTriangles(t, 0); tyreMesh.RecalculateNormals();

            // Rim: a dish with a lip, and five spokes.
            v = new List<Vector3>(); t = new List<int>();
            Lathe(v, t, new[] { new Vector2(0.245f, -0.09f), new Vector2(0.245f, 0.085f), new Vector2(0.235f, 0.1f), new Vector2(0.215f, 0.09f), new Vector2(0.20f, 0.03f), new Vector2(0.06f, 0.02f), new Vector2(0f, 0.02f) }, 40);
            var spoke = new List<CombineInstance>();
            var rimPart = new Mesh(); rimPart.SetVertices(v); rimPart.SetTriangles(t, 0); rimPart.RecalculateNormals();
            spoke.Add(new CombineInstance { mesh = rimPart, transform = Matrix4x4.identity });
            for (int k = 0; k < 5; k++)
            {
                var rot = Quaternion.Euler(k * 72f, 0, 0);
                spoke.Add(new CombineInstance { mesh = Cube, transform = Matrix4x4.TRS(rot * new Vector3(0.075f, 0.13f, 0), rot * Quaternion.Euler(0, 0, -12f), new Vector3(0.04f, 0.19f, 0.055f)) });
            }
            rimMesh = new Mesh { name = "Rim" };
            rimMesh.CombineMeshes(spoke.ToArray(), true, true);
            rimMesh.RecalculateBounds();
        }

        /// <summary>A sedan, 4.6 m long and 1.86 m wide, facing +Z. Returns the brake-light renderers.</summary>
        public static GameObject Car(string name, Color paint, bool viz, out List<Renderer> brakeLights)
        {
            brakeLights = new List<Renderer>();
            var root = new GameObject(name);
            Material body, glass, tyre, rim, head, tail, trim;
            if (viz)
            {
                body = Get(paint.r > 0.9f ? "VizEgo" : "VizCar");
                glass = tyre = rim = trim = Get("VizGround"); head = tail = body;
            }
            else
            {
                body = Solid("Paint", paint, 0.9f, 0.45f);
                body.SetFloat("_ClearCoat", 1f);
                glass = Get("Glass"); tyre = Get("Tyre"); rim = Get("Rim"); head = Get("Headlight"); tail = Get("Taillight"); trim = Get("Metal");
            }
            if (bodyMesh == null) { bodyMesh = BuildBody(); cabinGlassMesh = BuildCabin(); }
            Part(root, bodyMesh, body, Vector3.zero, Vector3.one);
            var cabin = Part(root, cabinGlassMesh, glass, Vector3.zero, Vector3.one);
            cabin.GetComponent<MeshRenderer>().sharedMaterials = new[] { glass, body };

            if (tyreMesh == null) BuildWheelMeshes();
            var caliper = viz ? trim : Get("Caliper");
            foreach (float sx in new[] { -0.80f, 0.80f })
                foreach (float sz in new[] { -WHEEL_Z, WHEEL_Z })
                {
                    var wheel = new GameObject("Wheel");
                    wheel.transform.SetParent(root.transform, false);
                    wheel.transform.localPosition = new Vector3(sx, WHEEL_R, sz);
                    wheel.transform.localRotation = Quaternion.Euler(0, sx > 0 ? 0 : 180, 0); // rim face outwards
                    Part(wheel, tyreMesh, tyre, Vector3.zero, Vector3.one);
                    Part(wheel, rimMesh, rim, Vector3.zero, Vector3.one);
                    Part(wheel, Cylinder, trim, new Vector3(0.09f, 0, 0), new Vector3(0.09f, 0.012f, 0.09f)).transform.localRotation = Quaternion.Euler(0, 0, 90);
                    Part(wheel, Cube, caliper, new Vector3(0.02f, 0.12f, -0.07f), new Vector3(0.06f, 0.12f, 0.16f)).transform.localRotation = Quaternion.Euler(-30, 0, 0);
                }
            foreach (float sx in new[] { -1f, 1f })
                Part(root, Sphere, trim, new Vector3(sx * 0.86f, 0.36f, 0f), new Vector3(0.12f, 0.12f, 1.9f)); // side skirt
            // Headlights wrap round the front corners; the tail light is one bar across the back.
            foreach (float sx in new[] { -1f, 1f })
            {
                var h = Part(root, Sphere, head, new Vector3(sx * 0.56f, 0.70f, 2.06f), new Vector3(0.44f, 0.07f, 0.26f));
                h.transform.localRotation = Quaternion.Euler(0, sx * -18f, 0);
                var m = Part(root, Sphere, body, new Vector3(sx * 0.97f, 1.02f, 0.72f), new Vector3(0.12f, 0.11f, 0.22f)); // mirror
                m.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.On;
            }
            var bar = Part(root, Sphere, tail, new Vector3(0, 0.88f, -2.13f), new Vector3(1.36f, 0.07f, 0.24f));
            brakeLights.Add(bar.GetComponent<Renderer>());
            Part(root, Sphere, trim, new Vector3(0, 0.46f, 2.18f), new Vector3(0.95f, 0.16f, 0.2f)); // lower grille
            Part(root, Sphere, head, new Vector3(0, 0.74f, 2.17f), new Vector3(1.0f, 0.025f, 0.12f)); // light strip
            return root;
        }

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
