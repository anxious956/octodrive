// Time of day and weather: sun, sky, fog, wet roads, rain, street lights, headlights, and a
// reflection cube map taken near the car so paint and wet roads reflect the city around them.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OctoDrive
{
    public enum Mood { Day, Sunset, Rain, Night }

    public class Weather
    {
        struct Preset
        {
            public Vector3 sunAngles; public Color sun; public float sunPower;
            public Color skyTint; public float skyExposure, atmosphere;
            public Color fog; public float fogDensity, ambient, exposure;
            public float windows, lamps, wet; public bool rain, lights;
        }

        static Preset For(Mood m)
        {
            switch (m)
            {
                case Mood.Sunset: return new Preset
                {
                    sunAngles = new Vector3(6f, -177f, 0f), sun = new Color(1f, 0.52f, 0.24f), sunPower = 2.6f, // low, nearly down the streets: long light and shadows
                    skyTint = new Color(0.50f, 0.50f, 0.64f), skyExposure = 1.45f, atmosphere = 1.25f,
                    fog = new Color(0.92f, 0.68f, 0.52f), fogDensity = 0.0026f, ambient = 1.2f, exposure = -0.1f,
                    windows = 0.35f, lamps = 3f, wet = 0f, lights = true,
                };
                case Mood.Rain: return new Preset
                {
                    sunAngles = new Vector3(55f, -30f, 0f), sun = new Color(0.78f, 0.82f, 0.90f), sunPower = 0.3f,
                    skyTint = new Color(0.40f, 0.42f, 0.45f), skyExposure = 0.45f, atmosphere = 1.6f,
                    fog = new Color(0.40f, 0.43f, 0.47f), fogDensity = 0.011f, ambient = 0.9f, exposure = -0.05f,
                    windows = 0.45f, lamps = 4f, wet = 1f, rain = true, lights = true,
                };
                case Mood.Night: return new Preset
                {
                    // Moonlit: a soft blue key light and enough sky light to read the street.
                    sunAngles = new Vector3(40f, -38f, 0f), sun = new Color(0.55f, 0.66f, 1f), sunPower = 0.38f,
                    skyTint = new Color(0.30f, 0.36f, 0.52f), skyExposure = 0.22f, atmosphere = 1f,
                    fog = new Color(0.07f, 0.09f, 0.15f), fogDensity = 0.0032f, ambient = 0.6f, exposure = -0.3f, // dark between the lamps
                    windows = 0.9f, lamps = 8f, wet = 0.35f, lights = true,
                };
                default: return new Preset
                {
                    // A clear-day sun 40 degrees up, across the streets: sunlit to shade about 3 to 1.
                    sunAngles = new Vector3(40f, -22f, 0f), sun = new Color(1f, 0.91f, 0.78f), sunPower = 3.0f, // about 5200 K
                    skyTint = new Color(0.52f, 0.60f, 0.72f), skyExposure = 1.15f, atmosphere = 1.05f,
                    fog = new Color(0.70f, 0.76f, 0.84f), fogDensity = 0.0028f, ambient = 1.1f, exposure = -0.6f,
                    windows = 0.002f, lamps = 0.5f, wet = 0f,
                };
            }
        }

        /// <summary>Copies of the asphalt (patches) that should get wet with it.</summary>
        public static readonly List<Material> RoadCopies = new List<Material>();
        static readonly string[] Glowing = { "Facade0", "Facade1", "Facade2", "Facade3", "Facade4", "Facade5", "Apt0", "Apt1", "Apt2", "Apt3", "Apt4", "Apt5", "Tower", "Shop", "Shop2", "Shop3" };
        const int STREET_LIGHTS = 28;
        /// <summary>Night lighting, public so test frames can try values: the ego's dipped beams, the street lamps
        /// (power, reach) and the night exposure.</summary>
        /// (Round 14: at 22 the beams hardly showed on the road ahead and the lamps left no pool below them; a
        /// Turkish street at night is lit every 25-30 m, the dipped beams reach some 40-50 m.)
        public static float HeadPower = 650f, LampPower = 320f, LampRange = 20f, NightExposure = 0.1f, HeadPitch = 0f;
        public static bool BeamCookie = true, BeamFlip;
        public static void ResetBeam() { lowBeam = null; }

        readonly List<UnityEngine.Light> streetLights = new List<UnityEngine.Light>();
        readonly List<UnityEngine.Light> headlights = new List<UnityEngine.Light>();

        static Texture2D lowBeam;
        /// <summary>A dipped beam's pattern, as a cookie over a level 64-degree spot: nothing above a cut-off a
        /// degree under the horizon, brightest just below it and falling off as (2/a)^2.7 with the angle a down, so
        /// the road is lit about evenly from 5 to 40 m (a plain cone, aimed down, piled its light on the 3 m in
        /// front of the bumper, which from behind the bonnet hides: the critic, round 16). Some 20 degrees each
        /// side, fading out by 30.</summary>
        static Texture2D LowBeam()
        {
            if (lowBeam != null) return lowBeam;
            const int N = 256;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "Low beam", wrapMode = TextureWrapMode.Clamp };
            var px = new Color[N * N];
            float half = Mathf.Tan(32f * Mathf.Deg2Rad);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float tx = ((x + 0.5f) / N * 2f - 1f) * half, ty = ((y + 0.5f) / N * 2f - 1f) * half;
                    float side = Mathf.Atan(tx) * Mathf.Rad2Deg, down = (BeamFlip ? 1f : -1f) * Mathf.Atan(ty) * Mathf.Rad2Deg;
                    float cut = Mathf.SmoothStep(0f, 1f, (down - 0.6f) / 0.8f);
                    float fall = Mathf.Min(1f, Mathf.Pow(2f / Mathf.Max(down, 0.1f), 2.7f)) * 0.85f + 0.15f * Mathf.Clamp01(1f - down / 25f);
                    float wide = 1f - Mathf.SmoothStep(0f, 1f, (Mathf.Abs(side) - 20f) / 10f);
                    float v = cut * fall * wide;
                    px[y * N + x] = new Color(v, v, v, v);
                }
            tex.SetPixels(px); tex.Apply(false);
            return lowBeam = tex;
        }
        // Headlights for the traffic cars nearest the camera (a few lights, moved from car to car).
        readonly List<UnityEngine.Light> carLights = new List<UnityEngine.Light>();
        public List<Npc> trafficCars;
        const int CAR_LIGHTS = 8;
        readonly List<Vector3> lampSpots;
        ParticleSystem rain;
        Camera probeCamera;
        public RenderTexture cube;
        float probeAge = 99f;
        int probeFace, probeTick;
        Material tailGlow;
        readonly List<(Transform t, Vector3 at)> streaks = new List<(Transform, Vector3)>();
        GameObject egoCar;
        /// <summary>The colour grading of the scene's volume: exposure is set per mood.</summary>
        public UnityEngine.Rendering.Universal.ColorAdjustments Grade;
        readonly Material photoSky, rainSky, proceduralSky;
        Material haze; // a ring of air round the city that fades the far hills of the photo sky into the fog
        readonly Dictionary<Material, Color> modelGlow = new Dictionary<Material, Color>();

        /// <summary>Building-model materials whose windows should light up at night.</summary>
        public void AddGlow(IEnumerable<Material> materials)
        {
            foreach (var m in materials)
                if (!modelGlow.ContainsKey(m)) modelGlow[m] = m.GetColor("_EmissionColor");
            applied = (Mood)(-1);
        }

        /// <summary>For tests: switch the ego's headlights and the traffic's headlight spots on or off.</summary>
        public void LightsForTest(bool ego, bool traffic)
        {
            foreach (var l in headlights) l.enabled = ego;
            foreach (var l in carLights) l.enabled = traffic;
        }

        /// <summary>Moves the rain on by dt; play mode does this by itself, the video recorder calls it.</summary>
        public void StepEffects(float dt)
        {
            if (rain.isPlaying || rain.particleCount > 0) rain.Simulate(dt, true, false);
        }
        Mood applied = (Mood)(-1);
        public Mood Current => applied;

        public Weather(Transform parent, List<CityBuilder.Light2Pos> lamps, GameObject egoCar, Material photoSky, Material rainSky = null)
        {
            // Copies: setting exposure and tint on the pack's own materials wrote into its files.
            this.photoSky = photoSky != null ? new Material(photoSky) : null;
            this.rainSky = rainSky != null ? new Material(rainSky) : this.photoSky;
            BuildHaze(parent);
            proceduralSky = RenderSettings.skybox;
            lampSpots = new List<Vector3>();
            foreach (var l in lamps) lampSpots.Add(l.pos);
            for (int i = 0; i < STREET_LIGHTS; i++)
            {
                var go = new GameObject("Street light");
                go.transform.SetParent(parent, false);
                var light = go.AddComponent<UnityEngine.Light>();
                light.type = LightType.Spot;
                // A pool under each lamp and dark between them: a narrower cone, and a short reach.
                light.spotAngle = 105f; light.innerSpotAngle = 35f;
                light.range = 13f; light.color = new Color(1f, 0.80f, 0.55f);
                light.shadows = LightShadows.None;
                go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                streetLights.Add(light);
            }
            foreach (float sx in new[] { -0.6f, 0.6f })
            {
                var go = new GameObject("Headlight");
                go.transform.SetParent(egoCar.transform, false);
                // Set a little behind the lamp, so the beam starts narrow and the ground right beside the
                // bumper stays dark (that pool looked like a halo round the car from behind).
                go.transform.localPosition = new Vector3(sx * 0.7f, 0.66f, 1.2f);
                go.transform.localRotation = Quaternion.Euler(7f, sx * 3f, 0f); // dipped: the beam meets the road ~5 m out, below a car ahead's boot
                var light = go.AddComponent<UnityEngine.Light>();
                light.type = LightType.Spot;
                light.range = 60f; light.color = new Color(1f, 0.90f, 0.78f); // about 4500 K: a cold white turned blue paint neon
                light.shadows = LightShadows.None;
                headlights.Add(light);
            }

            for (int i = 0; i < CAR_LIGHTS; i++)
            {
                var go = new GameObject("Traffic headlight");
                go.transform.SetParent(parent, false);
                var light = go.AddComponent<UnityEngine.Light>();
                light.type = LightType.Spot;
                light.spotAngle = 40f; light.innerSpotAngle = 16f;
                light.range = 25f; light.color = new Color(1f, 0.96f, 0.90f);
                light.shadows = LightShadows.None;
                carLights.Add(light);
            }

            // Tail lamps mirrored in a wet road: a narrow streak from under each lamp towards the camera.
            tailGlow = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Tail streak" };
            tailGlow.SetFloat("_Surface", 1f); tailGlow.SetFloat("_Blend", 2f);
            tailGlow.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); tailGlow.SetFloat("_DstBlend", (float)BlendMode.One);
            tailGlow.SetFloat("_ZWrite", 0f);
            tailGlow.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            tailGlow.renderQueue = (int)RenderQueue.Transparent;
            const int GW = 32, GH = 128;
            var glowTex = new Texture2D(GW, GH, TextureFormat.RGBA32, true) { name = "Tail streak", wrapMode = TextureWrapMode.Clamp };
            var gp = new Color[GW * GH];
            for (int y = 0; y < GH; y++)
                for (int x = 0; x < GW; x++)
                {
                    float u = (x + 0.5f) / GW * 2f - 1f, v = (y + 0.5f) / GH; // v = 0 under the lamp
                    float across = Mathf.Exp(-u * u * 5f); // soft gaussian edges
                    // Brightest at the lamp's mirror image, smeared towards the bumper, gone well before the viewer.
                    float along = v < 0.4f ? Mathf.Lerp(0.45f, 1f, v / 0.4f) : Mathf.Pow(Mathf.Clamp01(1f - (v - 0.4f) / 0.45f), 1.6f);
                    // Broken up by the rough road: ripples across, flecks along.
                    float rough = 0.45f + 0.55f * Mathf.PerlinNoise(x * 0.35f, y * 0.9f) * (0.6f + 0.4f * Mathf.PerlinNoise(x * 0.11f + 7f, y * 0.21f));
                    gp[y * GW + x] = new Color(1f, 1f, 1f, across * along * rough);
                }
            glowTex.SetPixels(gp); glowTex.Apply(true);
            tailGlow.SetTexture("_BaseMap", glowTex);
            foreach (float sx in new[] { -0.66f, 0.66f })
            {
                var streak = new GameObject("Tail streak", typeof(MeshFilter), typeof(MeshRenderer));
                streak.transform.SetParent(parent, false);
                streak.GetComponent<MeshFilter>().sharedMesh = Look.Quad;
                var sr = streak.GetComponent<MeshRenderer>();
                sr.sharedMaterial = tailGlow; sr.shadowCastingMode = ShadowCastingMode.Off; sr.receiveShadows = false;
                streaks.Add((streak.transform, new Vector3(sx, 0f, -2.5f))); // just behind the bumper, clear of the contact shadow
            }
            this.egoCar = egoCar;

            // Rain: falling streaks in a box that follows the camera.
            var rainGo = new GameObject("Rain");
            rainGo.transform.SetParent(parent, false);
            rain = rainGo.AddComponent<ParticleSystem>();
            rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = rain.main;
            main.loop = true; main.duration = 1f;
            main.startLifetime = 1.4f; main.startSpeed = 0f;
            main.startSize = 0.018f;
            main.startColor = new Color(0.75f, 0.80f, 0.88f, 0.45f);
            main.maxParticles = 20000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var shape = rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(50f, 0.1f, 50f);
            var vel = rain.velocityOverLifetime;
            vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-1.5f); vel.y = new ParticleSystem.MinMaxCurve(-16f); vel.z = new ParticleSystem.MinMaxCurve(0.5f);
            var emission = rain.emission; emission.rateOverTime = 12000f;
            var pr = rainGo.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.035f; pr.lengthScale = 1f;
            pr.maxParticleSize = 0.01f; // a drop near the lens stays a thin line, not a bar across the view
            pr.sharedMaterial = Look.Get("Rain");
            pr.shadowCastingMode = ShadowCastingMode.Off;

            // Reflections: a cube map taken from just above the car.
            cube = new RenderTexture(512, 512, 16, RenderTextureFormat.ARGBHalf) { dimension = TextureDimension.Cube, useMipMap = true, autoGenerateMips = true, name = "Car reflections" };
            var camGo = new GameObject("Reflection camera");
            camGo.transform.SetParent(parent, false);
            probeCamera = camGo.AddComponent<Camera>();
            probeCamera.enabled = false;
            probeCamera.nearClipPlane = 0.5f; probeCamera.farClipPlane = 300f;
            // No shadows, depth or colour copies in the reflections: they are blurred on the paint, and one face
            // cost 14 ms a frame with them.
            var probeData = camGo.AddComponent<UniversalAdditionalCameraData>();
            probeData.renderShadows = false; probeData.renderPostProcessing = false;
            probeData.requiresDepthOption = CameraOverrideOption.Off; probeData.requiresColorOption = CameraOverrideOption.Off;
            probeCamera.clearFlags = CameraClearFlags.Skybox;
            probeCamera.cullingMask = ~(1 << CarModel.LAYER); // a car must not reflect itself
            // The cube map is the scene's environment reflection: a ReflectionProbe component holding a
            // render texture was ignored by Forward+ (checked with a mirror ball), the environment is not.
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = cube;
        }

        public void Release()
        {
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.customReflectionTexture = null;
            if (cube != null) { cube.Release(); Object.DestroyImmediate(cube); }
        }

        /// <summary>An open cylinder round the city, fog-coloured at the foot and clear above. The sky is a photo
        /// at infinity, so scene fog never reaches its hills: they stood sharp and close behind the last street.</summary>
        void BuildHaze(Transform parent)
        {
            const int SEG = 96; const float R = 560f, H = 170f, FOOT = -6f;
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            for (int i = 0; i <= SEG; i++)
            {
                float a = i * Mathf.PI * 2f / SEG;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * R;
                verts.Add(d + Vector3.up * FOOT); uvs.Add(new Vector2(i / (float)SEG, 0f));
                verts.Add(d + Vector3.up * H); uvs.Add(new Vector2(i / (float)SEG, 1f));
                if (i == SEG) break;
                int b = i * 2;
                tris.AddRange(new[] { b, b + 2, b + 1, b + 1, b + 2, b + 3 }); // faces inwards
            }
            var mesh = new Mesh { name = "Haze" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (R * 2.2f));
            const int TH = 64;
            var tex = new Texture2D(1, TH, TextureFormat.RGBA32, false) { name = "Haze", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < TH; y++)
            {
                float v = (y + 0.5f) / TH, h = v * (H - FOOT) + FOOT; // height in metres
                float a = h < 0f ? 1f : Mathf.Clamp01(1.2f * Mathf.Exp(-h / 42f)); // solid up to ~8 m, so far blocks stand in it to the waist, their tops a silhouette
                tex.SetPixel(0, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            haze = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Haze" };
            haze.SetFloat("_Surface", 1f); haze.SetFloat("_Blend", 0f);
            haze.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); haze.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            haze.SetFloat("_ZWrite", 0f);
            haze.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            haze.renderQueue = (int)RenderQueue.Transparent - 50; // behind everything else see-through
            haze.SetTexture("_BaseMap", tex);
            var go = new GameObject("Haze", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = World.ToUnity(World.CITY / 2f, 0f, World.CITY / 2f);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = haze; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
        }

        Material blueSky;
        public Camera viewCamera; // the camera the picture comes from; the sim sets it

        /// <summary>By day the main camera draws the sky photo shifted to blue overhead (a Skybox component,
        /// which only that camera reads); the light and the reflections keep the photo as it is.</summary>
        void CameraSky(bool on)
        {
            var cam = viewCamera != null ? viewCamera : Camera.main;
            if (cam == null) { Debug.LogWarning("OctoDrive: no camera for the blue sky"); return; }
            var box = cam.GetComponent<Skybox>();
            if (!on) { if (box != null) box.enabled = false; return; }
            if (blueSky == null)
            {
                var shader = Shader.Find("OctoDrive/Blue Sky");
                if (shader == null) { Debug.LogWarning("OctoDrive: no blue sky shader"); return; }
                blueSky = new Material(shader) { name = "Camera sky" };
                blueSky.SetTexture("_Tex", photoSky.GetTexture("_Tex"));
            }
            blueSky.SetColor("_Tint", new Color(0.48f, 0.50f, 0.54f));
            blueSky.SetFloat("_Exposure", 1.0f);
            blueSky.SetFloat("_Rotation", 68f);
            if (box == null) box = cam.gameObject.AddComponent<Skybox>();
            box.material = blueSky; box.enabled = true;
            Debug.Log($"OctoDrive: camera sky on {cam.name}");
        }

        UnityEngine.Light bounce, groundBounce;

        /// <summary>Sunlight thrown back off the sunlit road and the facades across the street: a soft, shadowless
        /// light travelling away from the sun and a little upwards, so walls and cars in the shade are no longer
        /// flat and cold. Stands in for baked indirect light, which a city built at run time cannot have.</summary>
        void Bounce(UnityEngine.Light sun, Mood mood, Preset p)
        {
            if (bounce == null)
            {
                var go = new GameObject("Bounce light");
                go.transform.SetParent(sun.transform.parent, false);
                bounce = go.AddComponent<UnityEngine.Light>();
                bounce.type = LightType.Directional;
                bounce.shadows = LightShadows.None;
                RenderSettings.sun = sun; // the sun stays the main, shadowed light
                var g2 = new GameObject("Ground bounce light");
                g2.transform.SetParent(sun.transform.parent, false);
                groundBounce = g2.AddComponent<UnityEngine.Light>();
                groundBounce.type = LightType.Directional;
                groundBounce.shadows = LightShadows.None;
            }
            var f = sun.transform.forward; f.y = 0f;
            var dir = (-f.normalized + Vector3.up * 0.35f).normalized;
            bounce.transform.rotation = Quaternion.LookRotation(dir);
            float share = mood == Mood.Day ? 0.22f : mood == Mood.Sunset ? 0.17f : mood == Mood.Rain ? 0.06f : 0f;
            bounce.intensity = p.sunPower * share;
            bounce.color = Color.Lerp(p.sun, new Color(0.62f, 0.60f, 0.56f), 0.5f); // the sun's colour, greyed by the stone it came off
            bounce.enabled = share > 0f;
            // And straight up off the sunlit road: warm grey, onto the undersides of eaves, cars and leaves.
            groundBounce.transform.rotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            groundBounce.intensity = p.sunPower * share * 0.36f;
            groundBounce.color = Color.Lerp(p.sun, new Color(0.58f, 0.55f, 0.50f), 0.6f);
            groundBounce.enabled = share > 0f;
        }

        public void Apply(Mood mood, UnityEngine.Light sun)
        {
            if (mood == applied) return;
            applied = mood;
            var p = For(mood);
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(p.sunAngles);
                Bounce(sun, mood, p);
                sun.color = p.sun; sun.intensity = p.sunPower;
                sun.shadowStrength = mood == Mood.Rain ? 0.6f : 1f;
            }
            // A real photographed sky by day and in the rain; the procedural one for sunset and night.
            bool photo = photoSky != null && (mood == Mood.Day || mood == Mood.Rain);
            CameraSky(mood == Mood.Day && photoSky != null);
            RenderSettings.skybox = photo ? (mood == Mood.Rain ? rainSky : photoSky) : proceduralSky;
            var sky = RenderSettings.skybox;
            if (photo)
            {
                sky.SetFloat("_Exposure", mood == Mood.Rain ? 0.35f : 1.0f);
                // Near neutral: this photo also lights the scene and fills the reflections, and tinting it blue
                // turned the cars, the road and the glass blue. The camera's own sky is bluer (below).
                sky.SetColor("_Tint", mood == Mood.Rain ? new Color(0.42f, 0.44f, 0.47f) : new Color(0.48f, 0.50f, 0.54f));
                // The day photo's sun glow turned to where the sun light comes from (68 degrees for the day sun).
                sky.SetFloat("_Rotation", mood == Mood.Rain ? 40f : 68f);
            }
            else if (sky != null)
            {
                sky.SetColor("_SkyTint", p.skyTint);
                sky.SetFloat("_Exposure", p.skyExposure);
                sky.SetFloat("_AtmosphereThickness", p.atmosphere);
                // A visible sun on the horizon at sunset; a small one by night (the moon stands in).
                if (sky.HasProperty("_SunSize")) sky.SetFloat("_SunSize", mood == Mood.Sunset ? 0.07f : 0.03f);
                if (sky.HasProperty("_SunSizeConvergence")) sky.SetFloat("_SunSizeConvergence", mood == Mood.Sunset ? 2.5f : 5f);
                if (sky.HasProperty("_SunDisk")) { sky.SetFloat("_SunDisk", 2f); sky.DisableKeyword("_SUNDISK_NONE"); sky.DisableKeyword("_SUNDISK_SIMPLE"); sky.EnableKeyword("_SUNDISK_HIGH_QUALITY"); }
            }
            RenderSettings.fogColor = p.fog;
            RenderSettings.fogDensity = p.fogDensity;
            if (haze != null)
            {
                // Strongest by day, where the photo's hills show; the procedural skies have no ground to hide.
                float strength = mood == Mood.Day ? 0.97f : mood == Mood.Rain ? 0.95f : 0.5f;
                // By day a soft grey-blue, as air makes far hills paler and greyer; the fog colour was too blue.
                var hc = mood == Mood.Day ? new Color(0.66f, 0.73f, 0.83f) : p.fog; hc.a = strength;
                // A city's night horizon glows orange-grey with its own light, fading up into the dark blue.
                if (mood == Mood.Night) { hc = new Color(0.62f, 0.44f, 0.32f); hc.a = 1f; }
                haze.SetColor("_BaseColor", hc);
            }
            // The pavement in the noon sun burnt out to white, its slabs gone: darker stone by day (the lamps at night need it as it was).
            float stone = mood == Mood.Day ? 0.77f : mood == Mood.Sunset ? 0.9f : 1f;
            Look.Get("Curb").SetColor("_BaseColor", new Color(0.62f, 0.62f, 0.60f, 1f) * new Color(stone, stone, stone, 1f));
            RenderSettings.ambientIntensity = p.ambient;
            if (mood == Mood.Day)
            {
                // The grey photo sky gave the shade almost no light: shaded asphalt came out black, ten times
                // darker than sunlit. A clear sky's blue fill from above, warm bounce from the street below.
                RenderSettings.ambientMode = AmbientMode.Trilight;
                // A third less fill than before, and bluer, against a warmer, stronger sun: the shade read only
                // 1.5 stops under the sunlit road, flat and hazy; a photo at noon shows 2.5-3 (critic, round 52).
                RenderSettings.ambientSkyColor = new Color(0.65f, 0.68f, 0.74f) * 2.0f; // cool grey, not blue: shaded asphalt B/R was 2.3, a photo shows ~1.3 // the shade on the road must stay readable: sRGB 45-55
                RenderSettings.ambientEquatorColor = new Color(0.52f, 0.55f, 0.60f) * 1.35f; // light off the sunlit fronts across the street
                RenderSettings.ambientGroundColor = new Color(0.34f, 0.32f, 0.29f) * 0.8f; // at 0.65 a building's shadow on the road went black, its texture lost
            }
            else if (mood == Mood.Sunset)
            {
                // The shade at sunset is lit by the blue sky overhead, not by the low orange sun: blue-violet
                // shade against orange sunlit fronts.
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.45f, 0.50f, 0.70f) * 1.25f;
                RenderSettings.ambientEquatorColor = new Color(0.50f, 0.47f, 0.52f) * 1.05f;
                RenderSettings.ambientGroundColor = new Color(0.34f, 0.28f, 0.24f) * 0.8f;
            }
            else if (mood == Mood.Night)
            {
                // At night the walls get little light from the dark sky round the horizon: a dim blue from above,
                // less sideways, so the upper floors fall away into the dark above the lamps (critic, round 43).
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.11f, 0.13f, 0.21f);
                RenderSettings.ambientEquatorColor = new Color(0.075f, 0.075f, 0.095f);
                RenderSettings.ambientGroundColor = new Color(0.07f, 0.06f, 0.05f);
            }
            else RenderSettings.ambientMode = AmbientMode.Skybox;
            // At night the glass mirrored a grey cube of the street as if lit: much less of it.
            RenderSettings.reflectionIntensity = mood == Mood.Night ? 0.4f : 1f;
            if (Grade != null) Grade.postExposure.Override(mood == Mood.Night ? NightExposure : p.exposure);
            if (CarModel.PlateMaterial != null)
                CarModel.PlateMaterial.SetColor("_EmissionColor", p.lights ? new Color(0.26f, 0.26f, 0.25f) : Color.black); // plate lamp
            DynamicGI.UpdateEnvironment();
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = cube;

            foreach (var name in Glowing) Look.Get(name).SetColor("_EmissionColor", Color.white * (name.StartsWith("Shop") ? Mathf.Max(0.75f, p.windows * 1.7f) : p.windows) /* an open shop at night is the brightest thing in the street */); // open shops are lit inside by day too
            foreach (var pair in modelGlow)
            {
                pair.Key.EnableKeyword("_EMISSION");
                pair.Key.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                pair.Key.SetColor("_EmissionColor", pair.Value * p.windows * 1.3f);
            }
            Look.Get("LampOn").SetColor("_EmissionColor", new Color(1f, 0.85f, 0.6f) * p.lamps);
            Look.Get("Headlight").SetColor("_EmissionColor", new Color(1f, 0.97f, 0.9f) * (p.lights ? 10f : 1.5f));
            // Tail lamps lit with the headlights, bright enough to bloom; brake lamps twice as bright again.
            Look.Get("Taillight").SetColor("_EmissionColor", Look.TAIL * (p.lights ? 4f : 0.6f));
            Look.Get("BrakeOn").SetColor("_EmissionColor", Look.BRAKE * (p.lights ? 9f : 6f));
            foreach (var l in carLights) { l.enabled = p.lights; l.intensity = CAR_LAMP; }

            // Wet roads are darker and shine like a mirror.
            var asphalt = Look.Get("Asphalt");
            asphalt.SetColor("_BaseColor", Color.Lerp(Color.white, new Color(0.55f, 0.56f, 0.58f), p.wet));
            asphalt.SetFloat("_Smoothness", Mathf.Lerp(0.04f, 0.86f, p.wet)); // dry asphalt is rough: no glitter, no sheen
            asphalt.SetFloat("_BumpScale", Mathf.Lerp(0.04f, 0.18f, p.wet)); // dry: a flat matte surface, the ripples read as water
            foreach (var m in RoadCopies) if (m != null) m.SetFloat("_Smoothness", Mathf.Lerp(0.06f, 0.82f, p.wet));
            var pavement = Look.Get("Concrete");
            pavement.SetColor("_BaseColor", Color.Lerp(new Color(0.8f * stone, 0.8f * stone, 0.8f * stone), new Color(0.55f, 0.55f, 0.57f), p.wet)); // pale slabs burn out in full sun
            pavement.SetFloat("_Smoothness", Mathf.Lerp(0.18f, 0.7f, p.wet));

            foreach (var l in streetLights) { l.enabled = p.lights; l.range = LampRange; l.intensity = mood == Mood.Sunset ? 45f : mood == Mood.Night ? LampPower : 110f; }
            foreach (var l in headlights)
            {
                l.enabled = p.lights; l.intensity = HeadPower;
                l.cookie = BeamCookie ? LowBeam() : null;
                l.spotAngle = BeamCookie ? 64f : 44f; l.innerSpotAngle = BeamCookie ? 60f : 10f;
                // Aimed a few degrees down, so the bright middle lands some 15 m out and the beam runs on to 40-50 m
                // (at 7 degrees it met the road 5 m ahead, under the bonnet as seen from behind).
                // The low-beam pattern (LowBeam) does the aiming: level, with the cut-off just under the horizon.
                var e = l.transform.localEulerAngles; l.transform.localRotation = Quaternion.Euler(HeadPitch, e.y, 0f);
                l.range = 70f;
            } // test frames with each light off showed it: at 60-420 the back of a car 6-8 m ahead burned cyan-white
            tailGlow.SetColor("_BaseColor", new Color(1f, 0.06f, 0.04f, p.lights && p.wet > 0.5f ? 0.38f : 0f));
            foreach (var st in streaks) st.t.gameObject.SetActive(p.lights && p.wet > 0.5f);
            if (p.rain) { rain.Play(); rain.Simulate(1.5f, true, true); } else rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            probeAge = 99f;
        }

        /// <summary>Moves the street lights to the lamps nearest the camera, the rain over it, and refreshes reflections.</summary>
        /// <summary>Takes all six faces of the reflections now, from just above the roof of a car standing at
        /// the given point: from 3.5 m up under a street tree the upward faces saw only leaves, and a dark car
        /// read as moss-green, with none of the bright sky between the leaves.</summary>
        public void ReflectFrom(Vector3 at)
        {
            probeCamera.transform.position = at + Vector3.up * 1.75f;
            probeCamera.RenderToCubemap(cube);
        }

        ParticleSystem.Particle[] drops; int rainFrame;
        /// <summary>No drops within a few metres of the lens: up close a streak fills the view as a blurred bar
        /// (the shader's camera fade did not catch them).</summary>
        void ClearNearCamera(Vector3 camera)
        {
            int n = rain.particleCount;
            if (n == 0) return;
            if (drops == null || drops.Length < rain.main.maxParticles) drops = new ParticleSystem.Particle[rain.main.maxParticles];
            n = rain.GetParticles(drops);
            bool changed = false;
            for (int i = 0; i < n; i++)
            {
                var p = drops[i].position;
                float dx = p.x - camera.x, dz = p.z - camera.z, dy = p.y - camera.y;
                if (dx * dx + dz * dz < 16f && dy > -3f && dy < 8f) { drops[i].remainingLifetime = 0f; drops[i].startSize = 0f; changed = true; }
            }
            if (changed) rain.SetParticles(drops, n);
        }

        const float CAR_LAMP = 260f;
        public void Follow(Vector3 camera, Vector3 car, float dt, bool now)
        {
            if (streetLights[0].enabled)
            {
                lampSpots.Sort((a, b) => (a - camera).sqrMagnitude.CompareTo((b - camera).sqrMagnitude));
                for (int i = 0; i < streetLights.Count; i++) streetLights[i].transform.position = lampSpots[i];
            }
            rain.transform.position = camera + Vector3.up * 18f;
            // Every third frame: a drop falls under a metre in that time, and it enters the cleared column 8 m up.
            if (now || ++rainFrame % 3 == 0) ClearNearCamera(camera);
            if (trafficCars != null && carLights[0].enabled)
            {
                trafficCars.Sort((a, b) => (World.ToUnity(a.x, 0f, a.z) - camera).sqrMagnitude.CompareTo((World.ToUnity(b.x, 0f, b.z) - camera).sqrMagnitude));
                for (int i = 0; i < carLights.Count; i++)
                {
                    var tc = i < trafficCars.Count ? trafficCars[i] : null;
                    bool on = tc != null;
                    carLights[i].gameObject.SetActive(on);
                    // A bus's lamps stand 2.2 m apart: one wider beam covers both sides of its front (the narrow one
                    // lit only the road ahead of one of them; the critic, round 16).
                    if (on) carLights[i].spotAngle = tc.Bus ? 62f : 40f;
                    // From the car's pose in the simulator: the detailed model's own transform is not nose-forward.
                    if (on) carLights[i].transform.SetPositionAndRotation(
                        World.ToUnity(tc.x + Mathf.Sin(tc.heading) * (tc.halfL - 0.1f), 0.66f, tc.z + Mathf.Cos(tc.heading) * (tc.halfL - 0.1f)),
                        World.Yaw(tc.heading) * Quaternion.Euler(5f, 0f, 0f));
                    // Close behind something, a dipped beam meets it low down and spreads; one spot of light at bumper height burnt the ego's
                    // whole tail white from 3 m. Dimmer the nearer the ego stands in front of it.
                    if (on)
                    {
                        var lamp = carLights[i].transform; Vector3 to = car - lamp.position; to.y = 0f;
                        float ahead = Vector3.Dot(to, lamp.forward), side = Mathf.Abs(Vector3.Dot(to, lamp.right)), gap = ahead - World.CAR_HALF_L;
                        float near = ahead > 0f && side < 3.5f ? Mathf.Clamp01(gap / 14f) : 1f;
                        carLights[i].intensity = CAR_LAMP * Mathf.Lerp(0.06f, 1f, near * near);
                    }
                }
            }

            // Point each tail-lamp streak from under its lamp towards the camera, as a reflection runs.
            foreach (var st in streaks)
            {
                if (!st.t.gameObject.activeSelf) continue;
                Vector3 foot = egoCar.transform.TransformPoint(st.at); foot.y = 0.02f;
                Vector3 to = camera - foot; to.y = 0f;
                // A lamp ~0.95 m up is mirrored where the road is h/(h+H) of the way to a camera H above it.
                float mirror = to.magnitude * 0.95f / (0.95f + Mathf.Max(0.3f, camera.y - foot.y));
                float len = Mathf.Clamp(mirror * 2.2f, 1.5f, 6f);
                if (to.sqrMagnitude < 0.01f) continue;
                st.t.SetPositionAndRotation(foot + to.normalized * (len / 2f), Quaternion.LookRotation(to) * Quaternion.Euler(90f, 0f, 0f));
                st.t.localScale = new Vector3(0.63f, len, 1f);
            }

            // Reflections: all six faces at once only when asked; otherwise one face a frame, so there is
            // never one heavy frame (that caused a stutter twice a second), and only every other frame: the whole
            // cube is then 0.2 s old at 60 frames a second, too little to see on the paint.
            probeCamera.transform.position = car + Vector3.up * 3.5f; // above the roof, clear of the trees beside the car
            if (now) probeCamera.RenderToCubemap(cube);
            else if ((probeTick++ & 1) == 0) { probeCamera.RenderToCubemap(cube, 1 << probeFace); probeFace = (probeFace + 1) % 6; }
        }
    }
}
