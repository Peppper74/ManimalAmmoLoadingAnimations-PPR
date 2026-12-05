using System;
using System.Collections.Generic;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace Manimal.LoadAmmoAnim
{
    /// <summary>
    /// Static facts about the virtual "animation bundle" item plus the resolver for a
    /// usable ItemFactory. SPT 5.0 has no Singleton&lt;ItemFactory&gt; guarantee, so the
    /// resolver walks a fallback chain and logs which rung worked.
    /// </summary>
    internal static class BundleSpec
    {
        /// <summary>Bundle path shipped in bundles.json (kept for diagnostics).</summary>
        public const string BundlePath = "manimal/stanags_container.bundle";

        public static string TemplateId => BuildInfo.BundleItemTpl;

        private static ItemFactory _factory;
        private static string _factorySource = "unresolved";

        public static string FactorySource => _factorySource;

        /// <summary>Template-id check. Replaces the Mono-era `item is LoadAmmoBundleItem`.</summary>
        public static bool IsBundleItem(Item item)
        {
            if (item == null) return false;
            try
            {
                var tpl = item.StringTemplateId;
                return !string.IsNullOrEmpty(tpl) && tpl == TemplateId;
            }
            catch
            {
                return false;
            }
        }

        public static ItemFactory Factory
        {
            get
            {
                if (_factory != null) return _factory;

                // 1) The game's own factory, when EFT keeps it in a Comfort singleton.
                try
                {
                    if (Singleton<ItemFactory>.Instantiated)
                    {
                        _factory = Singleton<ItemFactory>.Instance;
                        if (_factory != null) _factorySource = "Singleton<ItemFactory>";
                    }
                }
                catch (Exception e)
                {
                    Plugin.LogSource?.LogDebug($"[spec] Singleton<ItemFactory> unavailable: {e.GetType().Name}");
                }

                // 2) Build a throwaway factory on top of the live template table.
                if (_factory == null)
                {
                    try
                    {
                        var templates = ObjectsFactory.CurrentItemTemplates;
                        if (templates != null)
                        {
                            _factory = new ItemFactory(templates);
                            _factorySource = "new ItemFactory(ObjectsFactory.CurrentItemTemplates)";
                        }
                    }
                    catch (Exception e)
                    {
                        Plugin.LogSource?.LogDebug($"[spec] own ItemFactory failed: {e.GetType().Name}: {e.Message}");
                    }
                }

                // 3) Reflection: any reachable field of type ItemFactory on the app object.
                if (_factory == null)
                {
                    try
                    {
                        // Unity 6 removed Object.FindObjectOfType; FindFirstObjectByType is the
                        // replacement (the old call threw MissingMethodException and silently
                        // killed this fallback rung, leaving ItemFactory unresolved).
                        var app = UnityEngine.Object.FindFirstObjectByType<EFT.TarkovApplication>();
                        _factory = FindField<ItemFactory>(app, 2);
                        if (_factory != null) _factorySource = "reflection:TarkovApplication";
                    }
                    catch (Exception e)
                    {
                        Plugin.LogSource?.LogDebug($"[spec] reflection search failed: {e.GetType().Name}");
                    }
                }

                if (_factory == null)
                    Plugin.LogSource?.LogDebug("[spec] ItemFactory not reachable yet - retried on first use");
                else
                    Plugin.LogSource?.LogInfo($"[spec] ItemFactory source: {_factorySource}");
                return _factory;
            }
        }

        /// <summary>Builds a throwaway bundle item. It never enters any inventory.</summary>
        public static Item CreateBundleItem()
        {
            var factory = Factory;
            if (factory == null) return null;
            var id = MongoID.Generate(false).ToString();
            return factory.CreateItem(id, TemplateId, null);
        }

        private static T FindField<T>(object root, int depth) where T : class
        {
            if (root == null || depth < 0) return null;
            var type = root.GetType();
            for (var t = type; t != null && t != typeof(object); t = t.BaseType)
            {
                FieldInfo[] fields;
                try { fields = t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly); }
                catch { continue; }

                foreach (var f in fields)
                {
                    if (f.FieldType == typeof(T))
                    {
                        try { return f.GetValue(root) as T; } catch { }
                    }
                }

                if (depth == 0) continue;
                foreach (var f in fields)
                {
                    if (!f.FieldType.IsClass || f.FieldType == typeof(string)) continue;
                    if (typeof(UnityEngine.Object).IsAssignableFrom(f.FieldType)) continue;
                    object child;
                    try { child = f.GetValue(root); } catch { continue; }
                    if (child == null) continue;
                    var hit = FindField<T>(child, depth - 1);
                    if (hit != null) return hit;
                }
            }
            return null;
        }
    }
}
