using System;
using System.Collections.Generic;
using UnityEngine;

namespace Manimal.LoadAmmoAnim
{
    /// <summary>
    /// The shipped bundle's materials lose their shader on Unity 6 clients (Unity falls back to
    /// the magenta InternalErrorShader). The bundle cannot be re-exported, so broken materials get
    /// Unity's Standard shader with the bundle's own textures carried over.
    ///
    /// The work is spread over frames on purpose: repairing all 17 materials at once froze the main
    /// thread long enough for the game to finish the first magazine load with a single round.
    /// </summary>
    internal static class MaterialFixer
    {
        private const int MaterialsPerFrame = 2;

        private static readonly HashSet<string> Logged = new HashSet<string>();
        private static readonly Queue<Pending> Queue = new Queue<Pending>();
        private static bool _jobQueued;
        private static Shader _fallback;
        private static bool _resolved;

        private sealed class Pending
        {
            public Material Material;
            public string Name;
        }

        private sealed class FixJob : IJob
        {
            public bool Tick()
            {
                var done = 0;
                while (Queue.Count > 0 && done < MaterialsPerFrame)
                {
                    FixMaterial(Queue.Dequeue());
                    done++;
                }

                if (Queue.Count != 0) return false;

                _jobQueued = false;
                Driver.Info("[material] repair pass finished");
                return true;
            }
        }

        public static void FixAll(GameObject root)
        {
            if (root == null) return;

            var broken = 0;
            try
            {
                var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
                for (var i = 0; i < renderers.Length; i++)
                {
                    var renderer = renderers[i];
                    if (renderer == null) continue;

                    var objectName = "?";
                    try { objectName = renderer.gameObject.name; } catch { }

                    var materials = renderer.sharedMaterials;
                    if (materials == null) continue;

                    for (var m = 0; m < materials.Length; m++)
                    {
                        var material = materials[m];
                        if (material == null || !IsBroken(material)) continue;

                        Logged.Add(objectName);
                        broken++;
                        Queue.Enqueue(new Pending { Material = material, Name = objectName });
                    }
                }

                if (broken > 0)
                    Driver.Info($"[material] {broken} bundle materials need shader repair");

                if (Queue.Count > 0 && !_jobQueued)
                {
                    _jobQueued = true;
                    Ticker.Add(new FixJob());
                }
            }
            catch (Exception e)
            {
                Driver.Warn($"[material] scan failed: {e.GetType().Name}: {e.Message}");
            }
        }

        private static bool IsBroken(Material material)
        {
            Shader shader = null;
            var name = "null";
            try
            {
                shader = material.shader;
                if (shader != null) name = shader.name;
            }
            catch { }

            return shader == null ||
                   string.IsNullOrEmpty(name) ||
                   name.IndexOf("InternalError", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void FixMaterial(Pending pending)
        {
            var material = pending.Material;
            if (material == null) return;

            // Read the bundle's values before the swap. The original shader was an EFT take on
            // Unity Standard, so the property names line up: _MainTex, _BumpMap, _SpecMap, _Cube,
            // _Glossiness, _Metallic, _Color.
            var main = GetTextureOrNull(material, "_MainTex");
            var bump = GetTextureOrNull(material, "_BumpMap");
            var spec = GetTextureOrNull(material, "_SpecMap");
            var cube = GetTextureOrNull(material, "_Cube");
            var gloss = GetFloatOr(material, "_Glossiness", 0.6f);
            var metallic = GetFloatOr(material, "_Metallic", 0f);
            var bumpScale = GetFloatOr(material, "_BumpScale", 1f);
            var color = GetColorOr(material, "_Color", Color.white);

            var fallback = Fallback();
            if (fallback == null) return;

            try
            {
                material.shader = fallback;
            }
            catch (Exception e)
            {
                Driver.Warn($"[material] assign failed on '{pending.Name}': {e.GetType().Name}");
                return;
            }

            try
            {
                if (color.a < 0.05f) color = new Color(color.r, color.g, color.b, 1f);
                color.a = 1f;

                material.SetColor("_Color", color);
                if (material.HasProperty("_Mode")) material.SetFloat("_Mode", 0f);
                if (material.HasProperty("_Cutoff")) material.SetFloat("_Cutoff", 0.01f);
                if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", gloss);
                if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
                if (material.HasProperty("_SrcBlend")) material.SetInt("_SrcBlend", 1);
                if (material.HasProperty("_DstBlend")) material.SetInt("_DstBlend", 0);
                if (material.HasProperty("_ZWrite")) material.SetInt("_ZWrite", 1);

                if (main != null && material.HasProperty("_MainTex"))
                    material.SetTexture("_MainTex", main);

                if (bump != null && material.HasProperty("_BumpMap"))
                {
                    material.SetTexture("_BumpMap", bump);
                    if (material.HasProperty("_BumpScale")) material.SetFloat("_BumpScale", bumpScale);
                    material.EnableKeyword("_NORMALMAP");
                }

                if (spec != null && material.HasProperty("_MetallicGlossMap"))
                {
                    material.SetTexture("_MetallicGlossMap", spec);
                    material.EnableKeyword("_METALLICGLOSSMAP");
                }

                if (cube != null && material.HasProperty("_Cube"))
                    material.SetTexture("_Cube", cube);

                material.renderQueue = -1;
                material.DisableKeyword("_ALPHATEST_ON");
                material.DisableKeyword("_ALPHABLEND_ON");
                material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            }
            catch (Exception e)
            {
                Driver.Warn($"[material] props failed on '{pending.Name}': {e.GetType().Name}");
            }
        }

        private static Texture GetTextureOrNull(Material material, string prop)
        {
            try { return material.HasProperty(prop) ? material.GetTexture(prop) : null; }
            catch { return null; }
        }

        private static float GetFloatOr(Material material, string prop, float fallback)
        {
            try { return material.HasProperty(prop) ? material.GetFloat(prop) : fallback; }
            catch { return fallback; }
        }

        private static Color GetColorOr(Material material, string prop, Color fallback)
        {
            try { return material.HasProperty(prop) ? material.GetColor(prop) : fallback; }
            catch { return fallback; }
        }

        private static Shader Fallback()
        {
            if (_resolved) return _fallback;
            _resolved = true;

            foreach (var candidate in new[]
                     {
                         "pureshader",
                         "Marmoset/Transparent/Simple Copy Texture",
                         "Standard"
                     })
            {
                try
                {
                    var found = Shader.Find(candidate);
                    if (found == null) continue;

                    _fallback = found;
                    Driver.Info($"[material] fallback shader: {candidate}");
                    return _fallback;
                }
                catch { }
            }

            Driver.Error("[material] no usable shader found - bundle stays purple");
            return null;
        }
    }
}
