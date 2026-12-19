// Prepares the imported Asset Store packs: converts their Built-in materials to URP and
// reports the size of every building and tree, so the city builder can fit them on its lots.
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Rendering.Universal;
using UnityEngine;

namespace OctoDrive.EditorTools
{
    public static class AssetPacks
    {
        public const string Buildings = "Assets/Versatile Studio Assets/Demo City By Versatile Studio/Prefabs";
        public const string Trees = "Assets/Realistic Tree/Prefabs/URP";
        public const string Sky = "Assets/UnityTechnologies/UnityHDRI/Seaside/SeasideWhiteBalanced.mat";

        public const string EgoCar = "Assets/Cars/E63/E63s.fbx";

        /// <summary>Writes the downloaded car's size, parts and materials to Captures/car-model.txt.</summary>
        public static void CarReport()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(EgoCar);
            var sb = new System.Text.StringBuilder();
            if (go == null) { sb.AppendLine("not found"); }
            else
            {
                var inst = Object.Instantiate(go);
                var b = new Bounds(); bool first = true; long tris = 0;
                var mats = new Dictionary<string, int>();
                foreach (var r in inst.GetComponentsInChildren<Renderer>())
                {
                    if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null) tris += mf.sharedMesh.triangles.LongLength / 3;
                    foreach (var m in r.sharedMaterials) { string n = m == null ? "null" : m.name; mats[n] = mats.TryGetValue(n, out int c) ? c + 1 : 1; }
                }
                sb.AppendLine($"bounds centre {b.center} size {b.size}  triangles {tris}  renderers {inst.GetComponentsInChildren<Renderer>().Length}");
                sb.AppendLine("root scale " + inst.transform.localScale + " rot " + inst.transform.rotation.eulerAngles);
                foreach (var kv in mats) sb.AppendLine($"material {kv.Key} x{kv.Value}");
                void Walk(Transform t, int depth)
                {
                    if (depth > 3) return;
                    var r = t.GetComponent<Renderer>();
                    sb.AppendLine(new string(' ', depth * 2) + t.name + (r != null ? $"  [{r.bounds.center} {r.bounds.size}]" : ""));
                    foreach (Transform c in t) Walk(c, depth + 1);
                }
                Walk(inst.transform, 0);
                Object.DestroyImmediate(inst);
            }
            Directory.CreateDirectory("Captures");
            File.WriteAllText("Captures/car-model.txt", sb.ToString());
            Debug.Log("OctoDrive car report written");
        }

        [MenuItem("OctoDrive/Convert asset packs to URP")]
        public static void Convert()
        {
#pragma warning disable 618
            Converters.RunInBatchMode(ConverterContainerId.BuiltInToURP, new List<ConverterId> { ConverterId.Material }, ConverterFilter.Inclusive);
#pragma warning restore 618
            AssetDatabase.SaveAssets();
            Debug.Log("OctoDrive: asset pack materials converted.");
            Report();
        }

        [MenuItem("OctoDrive/Report asset pack sizes")]
        public static void Report()
        {
            var sb = new StringBuilder();
            foreach (var folder in new[] { Buildings, Trees })
                foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    var b = Bounds(prefab);
                    var shaders = new HashSet<string>();
                    foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
                        foreach (var m in r.sharedMaterials) if (m != null) shaders.Add(m.shader.name);
                    sb.AppendLine($"{Path.GetFileNameWithoutExtension(path)} | size {b.size.x:0.0} x {b.size.y:0.0} x {b.size.z:0.0} | centre {b.center.x:0.0},{b.center.y:0.0},{b.center.z:0.0} | {string.Join(", ", shaders)}");
                }
            File.WriteAllText("Captures/asset-sizes.txt", sb.ToString());
            Debug.Log("OctoDrive asset sizes:\n" + sb);
        }

        /// <summary>Bounds of a prefab's renderers, relative to its root.</summary>
        public static Bounds Bounds(GameObject prefab)
        {
            var go = Object.Instantiate(prefab);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds(Vector3.zero, Vector3.zero);
            foreach (var r in rs) if (!(r is ParticleSystemRenderer)) b.Encapsulate(r.bounds);
            Object.DestroyImmediate(go);
            return b;
        }
    }
}
