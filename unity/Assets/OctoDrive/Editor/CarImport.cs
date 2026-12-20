// Import settings for the downloaded car models (Assets/Cars): Unity's Mesh LODs, so a car far from the camera
// is drawn with a fraction of its triangles (the E63 is 3.6 million), and the panels that face into the car
// turned out here, before the LODs are made (turning them at run time made copies without LODs).
using UnityEditor;
using UnityEngine;

namespace OctoDrive.EditorTools
{
    class CarImport : AssetPostprocessor
    {
        public override uint GetVersion() => 1;

        static bool IsCar(string path) => path.StartsWith("Assets/Cars/");

        void OnPreprocessModel()
        {
            if (!IsCar(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            mi.generateMeshLods = true;
            mi.isReadable = true; // the run time checks the panels' faces
        }

        void OnPostprocessModel(GameObject root)
        {
            if (!IsCar(assetPath)) return;
            Bounds b = default; bool first = true;
            foreach (var r in root.GetComponentsInChildren<Renderer>())
                if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
            var centre = new Vector3(b.center.x, b.min.y + b.size.y * 0.45f, b.center.z);
            int turned = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                var v = mesh.vertices; var tr = mf.transform;
                long inward = 0, total = 0;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    var t = mesh.GetTriangles(sub);
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 a = tr.TransformPoint(v[t[i]]), bb = tr.TransformPoint(v[t[i + 1]]), c = tr.TransformPoint(v[t[i + 2]]);
                        if (Vector3.Dot(Vector3.Cross(bb - a, c - a), (a + bb + c) / 3 - centre) < 0) inward++;
                        total++;
                    }
                }
                if (total == 0 || inward < total * 0.6f) continue;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    var t = mesh.GetTriangles(sub);
                    for (int i = 0; i < t.Length; i += 3) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
                    mesh.SetTriangles(t, sub, false);
                }
                var n = mesh.normals;
                for (int i = 0; i < n.Length; i++) n[i] = -n[i];
                mesh.normals = n;
                var tan = mesh.tangents;
                for (int i = 0; i < tan.Length; i++) tan[i] = new Vector4(-tan[i].x, -tan[i].y, -tan[i].z, tan[i].w);
                if (tan.Length > 0) mesh.tangents = tan;
                turned++;
            }
            Debug.Log($"OctoDrive car import {assetPath}: {turned} panels turned out");
        }

        /// <summary>Imports the cars again with these settings.</summary>
        public static void Reimport()
        {
            AssetDatabase.ImportAsset(AssetPacks.EgoCar, ImportAssetOptions.ForceUpdate);
            AssetPacks.CarParts();
        }
    }
}
