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
        public const string Sky = "Assets/UnityTechnologies/UnityHDRI/KirbyCove/KirbyCoveWhiteBalanced.mat"; // clear sky for the sunny day
        public const string RainSky = "Assets/UnityTechnologies/UnityHDRI/Seaside/SeasideWhiteBalanced.mat"; // overcast (its chimney smoke is lost in the rain)

        public const string EgoCar = "Assets/Cars/E63/E63s.fbx";

        /// <summary>Lists each office model's parts near the ground (shop fronts), to Captures/shops.txt.</summary>
        public static void ShopReport()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { Buildings }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var inst = Object.Instantiate(go);
                sb.AppendLine("== " + path);
                foreach (var r in inst.GetComponentsInChildren<Renderer>())
                {
                    var b = r.bounds;
                    if (b.min.y > 6f) continue;
                    var mats = string.Join(",", System.Linq.Enumerable.Select(r.sharedMaterials, m => m == null ? "null" : m.name + "[" + m.shader.name + "]"));
                    sb.AppendLine($"  {r.name} min {b.min} max {b.max} mats {mats}");
                }
                Object.DestroyImmediate(inst);
            }
            System.IO.Directory.CreateDirectory("Captures");
            System.IO.File.WriteAllText("Captures/shops.txt", sb.ToString());
        }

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

        /// <summary>Each part of the car with its triangles, largest first, to Captures/car-parts.txt.</summary>
        public static void CarParts()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(EgoCar);
            var inst = Object.Instantiate(go);
            var rows = new List<(long tris, string line)>();
            foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
            {
                var r = mf.GetComponent<Renderer>(); var m = mf.sharedMesh;
                if (m == null) continue;
                long t = 0; for (int i = 0; i < m.subMeshCount; i++) t += m.GetIndexCount(i) / 3;
                string mats = string.Join(",", System.Array.ConvertAll(r.sharedMaterials, x => x == null ? "null" : x.name));
                rows.Add((t, $"{t,9} {mf.name} | {mats} | centre {r.bounds.center} size {r.bounds.size} | lods {m.lodCount}"));
            }
            rows.Sort((a, b) => b.tris.CompareTo(a.tris));
            var sb = new StringBuilder();
            foreach (var row in rows) sb.AppendLine(row.line);
            Object.DestroyImmediate(inst);
            Directory.CreateDirectory("Captures");
            File.WriteAllText("Captures/car-parts.txt", sb.ToString());
        }

        /// <summary>Checks the car's surfaces: faces whose winding disagrees with their normals, or that face inwards.</summary>
        public static void CarFaces()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(EgoCar);
            var inst = Object.Instantiate(go);
            var sb = new System.Text.StringBuilder();
            Bounds all = default; bool first = true;
            foreach (var r in inst.GetComponentsInChildren<Renderer>()) if (first) { all = r.bounds; first = false; } else all.Encapsulate(r.bounds);
            foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = mf.sharedMesh; var r = mf.GetComponent<Renderer>();
                var v = mesh.vertices; var n = mesh.normals; var tr = mf.transform;
                string mats = string.Join(",", System.Array.ConvertAll(r.sharedMaterials, m => m == null ? "null" : m.name));
                if (!mats.Contains("car colour") && !mats.Contains("Lit")) continue;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    var t = mesh.GetTriangles(sub);
                    int total = t.Length / 3, disagree = 0, inward = 0;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 a = tr.TransformPoint(v[t[i]]), b = tr.TransformPoint(v[t[i + 1]]), c = tr.TransformPoint(v[t[i + 2]]);
                        var f = Vector3.Cross(b - a, c - a);
                        var vn = n.Length > 0 ? tr.TransformDirection(n[t[i]] + n[t[i + 1]] + n[t[i + 2]]) : f;
                        if (Vector3.Dot(f, vn) < 0) disagree++;
                        var mid = (a + b + c) / 3 - all.center;
                        if (Vector3.Dot(f, mid) < 0) inward++;
                    }
                    sb.AppendLine($"{mf.name} sub{sub} {r.sharedMaterials[Mathf.Min(sub, r.sharedMaterials.Length - 1)]?.name}: tris {total}, winding≠normal {disagree}, facing in {inward}  size {r.bounds.size}");
                }
            }
            Object.DestroyImmediate(inst);
            File.WriteAllText("Captures/car-faces.txt", sb.ToString());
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
