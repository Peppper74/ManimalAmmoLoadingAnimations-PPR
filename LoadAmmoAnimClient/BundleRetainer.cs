using System;
using Comfort.Common;
using Diz.Resources;
using EFT;

namespace Manimal.LoadAmmoAnim
{
    /// <summary>
    /// SPT registers mod bundles in the EasyAssets manifest, but a bundle is only resident
    /// after someone retains it. ObjectsFactory.CreateItemUsablePrefab throws
    /// "&lt;key&gt; is not loaded. You should load it first." otherwise, so the driver retains
    /// the bundle once per raid and re-retains it after a scene unload.
    /// </summary>
    internal static class BundleRetainer
    {
        private static bool _retainedThisRaid;
        private static IntPtr _assetsForRetain;
        private static object _token; // keeps whatever handle the retain returned alive

        private static void Info(string s) => Plugin.LogSource?.LogInfo(s);
        private static void Warn(string s) => Plugin.LogSource?.LogWarning(s);

        /// <summary>True once this raid scene has already asked for the bundle.</summary>
        public static bool AlreadyRetained => _retainedThisRaid && _assetsForRetain != IntPtr.Zero;

        public static IEasyAssets Assets()
        {
            try
            {
                var objectsFactory = Singleton<ObjectsFactory>.Instance;
                return objectsFactory != null ? objectsFactory.EasyAssets : null;
            }
            catch
            {
                return null;
            }
        }

        public static bool IsLoaded()
        {
            try
            {
                var assets = Assets();
                if (assets == null) return false;
                return EasyAssetsExtensions.IsAssetLoaded(assets, BundleSpec.BundlePath);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Retains the bundle exactly once per raid scene.</summary>
        public static void Ensure()
        {
            var assets = Assets();
            if (assets == null) return;

            var ptr = assets.Pointer;

            // A new EasyAssets instance means the raid scene was rebuilt and bundles were freed.
            if (_assetsForRetain != ptr) _retainedThisRaid = false;
            if (_retainedThisRaid) return;

            if (TryRetain(assets))
            {
                _retainedThisRaid = true;
                _assetsForRetain = ptr;
            }
        }

        private static bool TryRetain(IEasyAssets assets)
        {
            // 1) Synchronous convenience overload: (assets, key, filter, progress).
            try
            {
                _token = EasyAssetsExtensions.Retain(assets, BundleSpec.BundlePath, null, null);
                Info($"[bundle] retained '{BundleSpec.BundlePath}' (Retain)");
                return true;
            }
            catch (Exception e)
            {
                Warn($"[bundle] Retain failed: {e.GetType().Name}: {e.Message}");
            }

            // 2) Separate retain: (assets, keys, progress, token).
            try
            {
                var keys = new Il2CppSystem.Collections.Generic.List<string>();
                keys.Add(BundleSpec.BundlePath);
                _token = EasyAssetsExtensions.RetainSeparate(
                    assets, keys, null, Il2CppSystem.Threading.CancellationToken.None);
                Info($"[bundle] retained '{BundleSpec.BundlePath}' (RetainSeparate)");
                return true;
            }
            catch (Exception e)
            {
                Warn($"[bundle] RetainSeparate failed: {e.GetType().Name}: {e.Message}");
            }

            return false;
        }
    }
}
