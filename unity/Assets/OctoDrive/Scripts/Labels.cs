using System;
using UnityEngine;

namespace OctoDrive
{
    /// <summary>Draws flat graphics with text (number plates, street signs) once into a texture, with a
    /// throwaway orthographic camera. The result goes on a lit quad, so it is depth-tested and shaded.</summary>
    public static class Labels
    {
        const int LAYER = 31;

        public class Stage
        {
            internal GameObject root;
            internal Material unlit;
            internal Font font;
            float z;

            /// <summary>A filled rectangle; later ones are drawn over earlier ones.</summary>
            public void Rect(float x, float y, float w, float h, Color c, Texture tex = null)
            {
                var m = new Material(unlit);
                m.SetColor("_BaseColor", c);
                if (tex != null) m.SetTexture("_BaseMap", tex);
                var q = new GameObject("rect", typeof(MeshFilter), typeof(MeshRenderer));
                q.transform.SetParent(root.transform, false);
                q.transform.localPosition = new Vector3(x, y, z -= 0.01f);
                q.transform.localScale = new Vector3(w, h, 1f);
                q.GetComponent<MeshFilter>().sharedMesh = Look.Quad;
                q.GetComponent<MeshRenderer>().sharedMaterial = m;
            }

            /// <summary>Text centred on (x, y); `height` is roughly the capital height in stage units.</summary>
            public void Text(string text, float x, float y, float height, Color c, bool bold = true)
            {
                var g = new GameObject("text");
                g.transform.SetParent(root.transform, false);
                g.transform.localPosition = new Vector3(x, y, z -= 0.01f);
                var tm = g.AddComponent<TextMesh>();
                tm.font = font; tm.fontSize = 120; tm.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
                // At fontSize 120 a capital is about 0.76 * 120 / 10 = 9 units tall per unit of characterSize.
                tm.characterSize = height / 9.1f;
                tm.text = text; tm.color = c;
                tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
                g.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }
        }

        static Font font;

        /// <summary>Renders a w x h (stage units) picture `pixels` wide; `draw` places its parts, centred on 0.</summary>
        public static Texture2D Render(string name, float w, float h, int pixels, Color background, Action<Stage> draw)
        {
            if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Bahnschrift SemiBold", "Bahnschrift", "DIN Alternate", "Arial Narrow", "Arial" }, 120);
            var stage = new Stage { root = new GameObject("Label stage"), unlit = new Material(Shader.Find("Universal Render Pipeline/Unlit")), font = font };
            stage.root.transform.position = new Vector3(0f, -5000f, 0f);
            draw(stage);
            foreach (var t in stage.root.GetComponentsInChildren<Transform>()) t.gameObject.layer = LAYER;

            int px = pixels, py = Mathf.Max(8, Mathf.RoundToInt(pixels * h / w));
            var camGo = new GameObject("Label camera");
            camGo.transform.position = stage.root.transform.position + new Vector3(0f, 0f, -1f);
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true; cam.orthographicSize = h / 2f; cam.aspect = w / h;
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 5f;
            cam.cullingMask = 1 << LAYER; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = background;
            var rt = new RenderTexture(px, py, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(px, py, TextureFormat.RGBA32, true) { name = name, anisoLevel = 8, wrapMode = TextureWrapMode.Clamp };
            tex.ReadPixels(new UnityEngine.Rect(0, 0, px, py), 0, 0);
            tex.Apply(true);
            RenderTexture.active = prev;
            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(camGo);
            foreach (var r in stage.root.GetComponentsInChildren<MeshRenderer>())
                if (r.sharedMaterial != null && r.sharedMaterial.shader == stage.unlit.shader) UnityEngine.Object.DestroyImmediate(r.sharedMaterial);
            UnityEngine.Object.DestroyImmediate(stage.unlit);
            UnityEngine.Object.DestroyImmediate(stage.root);
            return tex;
        }
    }
}
