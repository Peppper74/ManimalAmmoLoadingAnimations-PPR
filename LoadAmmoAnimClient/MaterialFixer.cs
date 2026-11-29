using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace Manimal.LoadAmmoAnim
{
    /// <summary>
    /// The shipped bundle's materials lose their shader on newer client builds (Unity falls
    /// back to the magenta InternalErrorShader). We cannot re-export the bundle, so broken
    /// materials get a working shader borrowed from the live client, keeping their textures.
    /// </summary>
    internal static class MaterialFixer
    {
        private static readonly HashSet<string> LoggedBroken = new HashSet<string>();
        private static Shader _referenceShader;
        private static string _referenceSource = "?";
        private static Shader _fallback;
        private static bool _resolved;
        private static bool _warnedNoFallback;

        /// <summary>
        /// Grabs a shader from a vanilla object while the player still holds real gear, so the
        /// bundle can be rendered with the game's own shader instead of Unity's built-in Standard
        /// (which makes the magazines look plasticky).
        /// </summary>
        public static void CaptureReference()
        {
            if (_referenceShader != null) return;

            try
            {
                var world = Singleton<GameWorld>.Instance;
                var player = world != null ? world.MainPlayer : null;
                if (player == null) return;

                // Hands first: those renderers use the same item shaders our magazines need.
                try
                {
                    var hands = player.HandsController;
                    var go = hands != null ? hands.ControllerGameObject : null;
                    if (go != null && TakeFrom(go.GetComponentsInChildren<MeshRenderer>(true), "hands")) return;
                }
                catch { }

                try
                {
                    var body = player.PlayerBody;
                    if (body != null)
                    {
                        var list = new Il2CppSystem.Collections.Generic.List<Renderer>();
                        body.GetRenderersNonAlloc(list);
                        var arr = new Renderer[list.Count];
                        for (var i = 0; i < list.Count; i++) arr[i] = list[i];
                        if (TakeFrom(arr, "body")) return;
                    }
                }
                catch { }
            }
            catch (Exception e)
            {
                Driver.Warn($"[material] reference capture failed: {e.GetType().Name}: {e.Message}");
            }
        }

        private static bool TakeFrom(Renderer[] renderers, string source)
        {
            if (renderers == null) return false;

            for (var i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                if (renderer == null) continue;

                var materials = renderer.sharedMaterials;
                if (materials == null) continue;

                for (var m = 0; m < materials.Length; m++)
                {
                    var material = materials[m];
                    if (material == null) continue;

                    Shader shader = null;
                    var name = "null";
                    try
                    {
                        shader = material.shader;
                        if (shader != null) name = shader.name;
                    }
                    catch { }

                    if (shader == null || string.IsNullOrEmpty(name)) continue;
                    if (name.IndexOf("InternalError", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    _referenceShader = shader;
                    _referenceSource = source;
                    // Drop any earlier resolution (e.g. Standard) so the next repair uses this.
                    _resolved = false;
                    _fallback = null;
                    Driver.Info($"[material] reference shader from {source}: {name}");
                    return true;
                }
            }

            return false;
        }

        public static void FixAll(GameObject root)
        {
            if (root == null) return;
            try
            {
                var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
                for (var i = 0; i < renderers.Length; i++)
                    Fix(renderers[i]);
            }
            catch (Exception e)
            {
                Driver.Warn($"[material] scan failed: {e.GetType().Name}: {e.Message}");
            }
        }

        private static void Fix(MeshRenderer renderer)
        {
            if (renderer == null) return;

            try
            {
                var materials = renderer.sharedMaterials;
                if (materials == null) return;

                for (var i = 0; i < materials.Length; i++)
                {
                    var material = materials[i];
                    if (material == null) continue;

                    Shader shader = null;
                    var name = "null";
                    try
                    {
                        shader = material.shader;
                        if (shader != null) name = shader.name;
                    }
                    catch { }

                    var broken = shader == null ||
                                 string.IsNullOrEmpty(name) ||
                                 name.IndexOf("InternalError", StringComparison.OrdinalIgnoreCase) >= 0;

                    if (!broken) continue;

                    var objectName = "?";
                    try { objectName = renderer.gameObject.name; } catch { }

                    if (LoggedBroken.Add(objectName + "|" + name))
                        Driver.Warn($"[material] broken shader on '{objectName}': {name}");

                    var fallback = Fallback();
                    if (fallback == null) return;

                    // The bundle's own shader is gone, so the material may keep an alpha of 0 in
                    // properties the new shader understands - that renders the mag invisible.
                    // Grab whatever texture survived, then force an opaque look.
                    var texture = GrabTexture(material, objectName);
                    var hadMainTex = false;
                    try { hadMainTex = material.GetTexture("_MainTex") != null; } catch { }

                    try
                    {
                        material.shader = fallback;
                    }
                    catch (Exception e)
                    {
                        Driver.Warn($"[material] assign failed on '{objectName}': {e.GetType().Name}: {e.Message}");
                        return;
                    }

                    ForceOpaque(material, texture, objectName, hadMainTex);
                }
            }
            catch (Exception e)
            {
                Driver.Warn($"[material] fix failed: {e.GetType().Name}: {e.Message}");
            }
        }

        private static Texture GrabTexture(Material material, string objectName)
        {
            try
            {
                if (material.HasProperty("_MainTex"))
                {
                    var main = material.GetTexture("_MainTex");
                    if (main != null) return main;
                }
            }
            catch { }

            try
            {
                var names = material.GetTexturePropertyNames();
                for (var i = 0; i < names.Length; i++)
                {
                    var name = names[i];
                    if (string.IsNullOrEmpty(name)) continue;

                    Texture texture;
                    try { texture = material.GetTexture(name); } catch { continue; }
                    if (texture == null) continue;

                    Driver.Info($"[material] texture on '{objectName}' lives in '{name}'");
                    return texture;
                }
            }
            catch (Exception e)
            {
                Driver.Warn($"[material] texture scan failed on '{objectName}': {e.GetType().Name}");
            }

            return null;
        }

        private static void ForceOpaque(Material material, Texture texture, string objectName, bool hadMainTex)
        {
            try
            {
                if (material.HasProperty("_Color"))
                    material.SetColor("_Color", Color.white);
                else if (material.HasProperty("_TintColor"))
                    material.SetColor("_TintColor", new Color(1f, 1f, 1f, 1f));

                if (material.HasProperty("_Mode")) material.SetFloat("_Mode", 0f);
                if (material.HasProperty("_Cutoff")) material.SetFloat("_Cutoff", 0.01f);
                if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0.1f);
                if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0.65f);

                if (material.HasProperty("_SrcBlend")) material.SetInt("_SrcBlend", 1);
                if (material.HasProperty("_DstBlend")) material.SetInt("_DstBlend", 0);
                if (material.HasProperty("_ZWrite")) material.SetInt("_ZWrite", 1);

                if (texture != null && material.HasProperty("_MainTex"))
                {
                    material.SetTexture("_MainTex", texture);
                    if (!hadMainTex) Driver.Info($"[material] moved texture into _MainTex on '{objectName}'");
                }

                material.renderQueue = -1;
                material.DisableKeyword("_ALPHATEST_ON");
                material.DisableKeyword("_ALPHABLEND_ON");
                material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            }
            catch (Exception e)
            {
                Driver.Warn($"[material] opaque fix failed on '{objectName}': {e.GetType().Name}");
            }
        }

        private static string SafeName(Shader shader)
        {
            try { return shader != null ? shader.name : "null"; }
            catch { return "?"; }
        }

        private static Shader Fallback()
        {
            if (_resolved) return _fallback;
            _resolved = true;

            foreach (var candidate in new[]
                     {
                         "pureshader",
                         "Marmoset/Transparent/Simple Copy Texture",
                         "Standard",
                         "Legacy Shaders/Diffuse"
                     })
            {
                try
                {
                    var found = Shader.Find(candidate);
                    if (found != null)
                    {
                        _fallback = found;
                        Driver.Info($"[material] fallback shader: {candidate}");
                        return _fallback;
                    }
                }
                catch { }
            }

            // Last resort: borrow any valid shader already loaded by the client.
            try
            {
                var all = Resources.FindObjectsOfTypeAll<Material>();
                for (var i = 0; i < all.Length; i++)
                {
                    var material = all[i];
                    if (material == null) continue;

                    Shader shader = null;
                    var name = "null";
                    try
                    {
                        shader = material.shader;
                        if (shader != null) name = shader.name;
                    }
                    catch { }

                    if (shader == null || string.IsNullOrEmpty(name)) continue;
                    if (name.IndexOf("InternalError", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    _fallback = shader;
                    Driver.Info($"[material] fallback shader borrowed: {name}");
                    return _fallback;
                }
            }
            catch (Exception e)
            {
                Driver.Warn($"[material] shader scan failed: {e.GetType().Name}: {e.Message}");
            }

            if (!_warnedNoFallback)
            {
                _warnedNoFallback = true;
                Driver.Error("[material] no usable shader found - bundle stays purple");
            }

            return null;
        }
    }
}
