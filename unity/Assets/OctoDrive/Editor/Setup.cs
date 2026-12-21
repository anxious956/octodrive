// One-time project setup, runnable from the menu (OctoDrive > Set up project) or from the command
// line with -executeMethod OctoDrive.EditorTools.Setup.Run. It creates the URP pipeline with
// realistic settings, the post-processing profile, the materials and the main scene.
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OctoDrive.EditorTools
{
    public static class Setup
    {
        const string Root = "Assets/OctoDrive";
        const string Settings = Root + "/Settings";
        const string Textures = Root + "/Textures";
        const string Materials = "Assets/Resources/" + Look.Folder;
        public const string ScenePath = "Assets/Scenes/OctoDrive.unity";

        [MenuItem("OctoDrive/Set up project")]
        public static void Run()
        {
            foreach (var dir in new[] { Settings, Textures, Materials, "Assets/Scenes" }) Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();
            var pipeline = MakePipeline();
            GraphicsSettings.defaultRenderPipeline = pipeline;
            for (int q = 0; q < QualitySettings.names.Length; q++)
            {
                QualitySettings.SetQualityLevel(q, false);
                QualitySettings.renderPipeline = pipeline;
            }
            QualitySettings.SetQualityLevel(QualitySettings.names.Length - 1, false);
            SaveMaterials();
            var profile = MakeProfile();
            MakeScene(profile);
            AssetDatabase.SaveAssets();
            Debug.Log("OctoDrive setup finished.");
        }

        static UniversalRenderPipelineAsset MakePipeline()
        {
            string path = Settings + "/OctoDrive URP.asset";
            var existing = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if (existing != null) { TuneOcclusion(Settings + "/OctoDrive Renderer.asset"); TuneShadows(existing); return existing; }

            // URP's own helper, so the renderer gets its default post-processing data.
            var create = typeof(UniversalRenderPipelineAsset).GetMethod("CreateRendererAsset", BindingFlags.NonPublic | BindingFlags.Static);
            var renderer = (UniversalRendererData)create.Invoke(null, new object[] { Settings + "/OctoDrive Renderer.asset", RendererType.UniversalRenderer, false, "Renderer" });

            // Ambient occlusion darkens corners and contact points, which helps a lot with realism.
            var ssao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
            ssao.name = "Ambient Occlusion";
            AssetDatabase.AddObjectToAsset(ssao, renderer);
            renderer.rendererFeatures.Add(ssao);
            var ssaoSo = new SerializedObject(ssao);
            Set(ssaoSo, "m_Settings.Intensity", 1.0f);
            Set(ssaoSo, "m_Settings.Radius", 0.3f);
            Set(ssaoSo, "m_Settings.DirectLightingStrength", 0.25f);
            Set(ssaoSo, "m_Settings.Samples", 0); // high: fewer blotches on the car's panels
            ssaoSo.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(ssao, out string _, out long localId);
            var map = typeof(ScriptableRendererData).GetField("m_RendererFeatureMap", BindingFlags.NonPublic | BindingFlags.Instance);
            ((System.Collections.Generic.List<long>)map.GetValue(renderer)).Add(localId);
            // Forward+ so the many street lights at night all count.
            var rso = new SerializedObject(renderer);
            Set(rso, "m_RenderingMode", 2);
            rso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(renderer);

            var asset = UniversalRenderPipelineAsset.Create(renderer);
            AssetDatabase.CreateAsset(asset, path);
            var so = new SerializedObject(asset);
            Set(so, "m_SupportsHDR", true);
            Set(so, "m_MSAA", 4);
            Set(so, "m_RenderScale", 1f);
            Set(so, "m_MainLightShadowsSupported", true);
            Set(so, "m_MainLightShadowmapResolution", 4096);
            Set(so, "m_ShadowDistance", 100f); // sharper cascades near the car
            Set(so, "m_ShadowCascadeCount", 2);
            Set(so, "m_Cascade2Split", 0.2f);
            Set(so, "m_SoftShadowsSupported", true);
            Set(so, "m_SoftShadowQuality", 2);
            Set(so, "m_ShadowDepthBias", 1.3f);
            Set(so, "m_ShadowNormalBias", 0.4f); // at 1.6 it shrank every caster and sun leaked through the seams between them as thin bright lines over the road (critic, round 6); the car's paint stays clean at 0.4
            Set(so, "m_SupportsCameraDepthTexture", true);
            Set(so, "m_SupportsCameraOpaqueTexture", true);
            Set(so, "m_AdditionalLightsPerObjectLimit", 8);
            so.ApplyModifiedPropertiesWithoutUndo();
            return asset;
        }

        /// <summary>Sun shadows to 100 m in two cascades (the first 20 m) at medium softness: 220 m in four at
        /// high softness drew every caster four times over, and the frame waited on the processor.</summary>
        static void TuneShadows(UniversalRenderPipelineAsset asset)
        {
            var so = new SerializedObject(asset);
            Set(so, "m_ShadowDistance", 100f);
            Set(so, "m_ShadowCascadeCount", 2);
            Set(so, "m_Cascade2Split", 0.2f);
            Set(so, "m_SoftShadowQuality", 2);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        /// <summary>Stronger, wider ambient occlusion on the saved renderer: cars sat on the road without the dark
        /// band under them, and kerbs, wall feet and balcony undersides had no dark corners (critic, round 52).</summary>
        static void TuneOcclusion(string rendererPath)
        {
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (renderer == null) return;
            foreach (var f in renderer.rendererFeatures)
                if (f is ScreenSpaceAmbientOcclusion ao)
                {
                    var so = new SerializedObject(ao);
                    Set(so, "m_Settings.Intensity", 1.4f);
                    Set(so, "m_Settings.Radius", 0.45f);
                    Set(so, "m_Settings.DirectLightingStrength", 0.35f);
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(ao);
                }
        }

        static void Set(SerializedObject so, string name, object value)
        {
            var p = so.FindProperty(name);
            if (p == null) { Debug.LogWarning("OctoDrive setup: no setting " + name); return; }
            switch (value)
            {
                case bool b: p.boolValue = b; break;
                case int i: if (p.propertyType == SerializedPropertyType.Enum) p.intValue = i; else p.intValue = i; break;
                case float f: p.floatValue = f; break;
            }
        }

        static void SaveMaterials()
        {
            foreach (var name in Look.All)
            {
                string path = Materials + "/" + name + ".mat";
                if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) continue;
                int before = Look.Made.Count;
                var m = Look.Make(name);
                for (int t = before; t < Look.Made.Count; t++)
                {
                    var tex = Look.Made[t];
                    string tpath = Textures + "/" + name + "_" + tex.name + ".asset";
                    AssetDatabase.CreateAsset(tex, tpath);
                }
                AssetDatabase.CreateAsset(m, path);
                AssetDatabase.ImportAsset(path);
                var saved = AssetDatabase.LoadAssetAtPath<Material>(path);
                Look.Restore(saved);
                EditorUtility.SetDirty(saved);
            }
            AssetDatabase.SaveAssets();
        }

        static VolumeProfile MakeProfile()
        {
            string path = Settings + "/OctoDrive Look.asset";
            var existing = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (existing != null) { Grade(existing); return existing; }
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.65f);
            var color = profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(0f);
            color.contrast.Override(14f);
            color.saturation.Override(8f);
            var white = profile.Add<WhiteBalance>(true);
            white.temperature.Override(0f); // +6 gave a beige, dirty-filter cast to the day
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.45f);
            var grain = profile.Add<FilmGrain>(true);
            grain.intensity.Override(0f); grain.active = false; // grain made everything look soft
            foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            Grade(profile);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        /// <summary>Tone balance: shade lifted a little and cooled towards the blue sky that lights it,
        /// highlights held back, less contrast. Sunlit and shaded road should both keep their texture.</summary>
        static void Grade(VolumeProfile profile)
        {
            if (!profile.TryGet(out ShadowsMidtonesHighlights smh))
            {
                smh = profile.Add<ShadowsMidtonesHighlights>(true);
                AssetDatabase.AddObjectToAsset(smh, profile);
            }
            smh.shadows.Override(new Vector4(0.90f, 0.97f, 1.16f, 0.06f)); // blue-ish shade, barely lifted: sun to shade read as 1.5 stops, a photo has 3
            smh.highlights.Override(new Vector4(1f, 1f, 1f, -0.2f)); // sunlit patches no longer burn out
            if (profile.TryGet(out ColorAdjustments color)) { color.contrast.Override(16f); color.saturation.Override(8f); }
            if (profile.TryGet(out WhiteBalance wb)) wb.temperature.Override(0f); // +6 gave a beige, dirty-filter cast to the day
            if (!profile.TryGet(out LiftGammaGain lgg))
            {
                lgg = profile.Add<LiftGammaGain>(true);
                AssetDatabase.AddObjectToAsset(lgg, profile);
            }
            lgg.gain.Override(new Vector4(1.02f, 1f, 0.97f, 0f)); // a touch of warmth in the light
            if (profile.TryGet(out Bloom bloom)) { bloom.threshold.Override(0.9f); bloom.intensity.Override(0.42f); }
            if (profile.TryGet(out Vignette vig)) vig.intensity.Override(0.2f);
            // A real camera's marks: fine grain, a little lens fringing and barrel, bloom only on light
            // sources, motion blur from the camera's own movement. A spotless picture read as a game.
            T Get<T>() where T : VolumeComponent
            {
                if (!profile.TryGet(out T c)) { c = profile.Add<T>(true); AssetDatabase.AddObjectToAsset(c, profile); }
                c.active = true;
                return c;
            }
            var grain = Get<FilmGrain>();
            grain.type.Override(FilmGrainLookup.Medium1); grain.intensity.Override(0.2f); grain.response.Override(0.8f);
            Get<ChromaticAberration>().intensity.Override(0f); // even 0.03 drew rainbow fringes on window grids near the frame edge
            Get<LensDistortion>().intensity.Override(-0.08f);
            var blur = Get<MotionBlur>();
            blur.mode.Override(MotionBlurMode.CameraOnly); blur.quality.Override(MotionBlurQuality.High); blur.intensity.Override(0.35f);
            if (profile.TryGet(out Bloom bloomL)) { bloomL.threshold.Override(1.0f); bloomL.intensity.Override(0.3f); }
            // ACES crushed everything below ~5% to black; Neutral keeps the texture in the shade.
            if (profile.TryGet(out Tonemapping tone)) tone.mode.Override(TonemappingMode.Neutral);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Hands the Asset Store models to the simulation, if those packs are in the project.</summary>
        public static void FindModels(OctoDriveSim sim)
        {
            var buildings = new System.Collections.Generic.List<GameObject>();
            foreach (var name in new[] { "office_building_1", "office_building_2", "office_building_3", "office_building_4" })
            {
                var b = AssetDatabase.LoadAssetAtPath<GameObject>(AssetPacks.Buildings + "/" + name + ".prefab");
                if (b != null) buildings.Add(b);
            }
            var trees = new System.Collections.Generic.List<GameObject>();
            foreach (var kind in new[] { "Ash", "Chestnut" })
                foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { AssetPacks.Trees + "/" + kind }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    if (path.Contains("Great")) continue;
                    trees.Add(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                }
            sim.buildingPrefabs = buildings.ToArray();
            sim.treePrefabs = trees.ToArray();
            sim.daySky = AssetDatabase.LoadAssetAtPath<Material>(AssetPacks.Sky);
            sim.rainSky = AssetDatabase.LoadAssetAtPath<Material>(AssetPacks.RainSky);
            // The car's meshes must be readable so its inward-facing panels can be turned out at run time.
            if (AssetImporter.GetAtPath(AssetPacks.EgoCar) is ModelImporter car && !car.isReadable)
            {
                car.isReadable = true;
                car.SaveAndReimport();
            }
            sim.egoModel = AssetDatabase.LoadAssetAtPath<GameObject>(AssetPacks.EgoCar);
            Debug.Log($"OctoDrive setup: {buildings.Count} building models, {trees.Count} tree models, photo sky {(sim.daySky != null ? "yes" : "no")}.");
        }

        static void MakeScene(VolumeProfile profile)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<UnityEngine.Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.5f;
            sun.color = new Color(1f, 0.93f, 0.82f);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.9f;
            sunGo.transform.rotation = Quaternion.Euler(34f, -38f, 0f);

            var sky = new Material(Shader.Find("Skybox/Procedural")) { name = "OctoDrive Sky" };
            sky.SetFloat("_SunSize", 0.035f);
            sky.SetFloat("_AtmosphereThickness", 1.05f);
            sky.SetColor("_SkyTint", new Color(0.52f, 0.60f, 0.72f));
            sky.SetColor("_GroundColor", new Color(0.36f, 0.38f, 0.40f));
            sky.SetFloat("_Exposure", 1.15f);
            AssetDatabase.CreateAsset(sky, Settings + "/OctoDrive Sky.mat");
            RenderSettings.skybox = sky;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0028f;
            RenderSettings.fogColor = new Color(0.70f, 0.76f, 0.84f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 1500f;
            cam.allowHDR = true;
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camData.antialiasingQuality = AntialiasingQuality.High;
            camGo.AddComponent<AudioListener>();

            var volGo = new GameObject("Post-processing");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = profile;

            var simGo = new GameObject("OctoDrive");
            var sim = simGo.AddComponent<OctoDriveSim>();
            sim.mainCamera = cam;
            FindModels(sim);
            sim.sun = sun;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }
    }
}
