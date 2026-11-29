using System;
using System.Linq;
using System.Reflection;
using BepInEx.Unity.IL2CPP;
using Comfort.Common;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Manimal.LoadAmmoAnim.Patches
{
    /// <summary>
    /// Compat shim for ozen's ContinuousLoadAmmo. CLA cancels its loading session whenever
    /// the hands controller changes, and our controller swap trips that listener.
    /// </summary>
    internal static class ClaCompat
    {
        private const string ClaToken = "continuousloadammo";
        private static int _state = -1;

        public static bool IsInstalled
        {
            get
            {
                if (_state < 0) Detect();
                return _state == 1;
            }
        }

        private static void Detect()
        {
            _state = 0;
            try
            {
                var chainloader = IL2CPPChainloader.Instance;
                if (chainloader == null) return;
                foreach (var key in chainloader.Plugins.Keys)
                {
                    if (key == null) continue;
                    if (key.ToLowerInvariant().Contains(ClaToken))
                    {
                        _state = 1;
                        return;
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.LogSource?.LogDebug($"[cla] detect failed: {e.GetType().Name}");
            }
        }

        public static void Enable()
        {
            if (!IsInstalled)
            {
                Plugin.LogSource?.LogInfo("[cla] ContinuousLoadAmmo not installed - compat patches skipped");
                return;
            }

            new ClaSetEmptyHandsPatch().Enable();
            new ClaStopOnHandsChangePatch().Enable();
            new ClaTrySetLastEquippedWeaponPatch().Enable();
            Plugin.LogSource?.LogInfo("[cla] compat patches enabled");
        }

        private static Player LocalPlayer()
        {
            var world = Singleton<GameWorld>.Instance;
            return world != null ? world.MainPlayer : null;
        }
    }

    /// <summary>CLA calls SetEmptyHands to holster the gun; block it while our animation runs.</summary>
    internal sealed class ClaSetEmptyHandsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(Player), "SetEmptyHands",
                new[] { typeof(Comfort.Common.Callback<EFT.IEmptyHandsController>) });

        [PatchPrefix]
        private static bool Prefix(Player __instance)
        {
            if (!Plugin.Enabled) return true;
            try
            {
                return __instance == null || !Driver.IsAnimating(__instance);
            }
            catch
            {
                return true;
            }
        }
    }

    /// <summary>Suppresses CLA's hands-change teardown while our animation owns the hands.</summary>
    internal sealed class ClaStopOnHandsChangePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a =>
                {
                    try { return a.GetTypes(); }
                    catch { return Array.Empty<Type>(); }
                })
                .FirstOrDefault(t => t.FullName == "ContinuousLoadAmmo.Controllers.LoadAmmoController");

            if (type == null)
            {
                Plugin.LogSource?.LogDebug("[cla] LoadAmmoController type not found");
                return null;
            }

            var method = type.GetMethod("StopLoadingOnHandsChange",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

            if (method == null)
                Plugin.LogSource?.LogDebug("[cla] StopLoadingOnHandsChange not found");

            return method;
        }

        [PatchPrefix]
        private static bool Prefix()
        {
            if (!Plugin.Enabled) return true;
            try
            {
                return !Driver.IsAnimating(ClaCompatLocalPlayer());
            }
            catch
            {
                return true;
            }
        }

        private static Player ClaCompatLocalPlayer()
        {
            var world = Singleton<GameWorld>.Instance;
            return world != null ? world.MainPlayer : null;
        }
    }

    /// <summary>CLA re-equips the weapon when it finishes; tear our controller down first.</summary>
    internal sealed class ClaTrySetLastEquippedWeaponPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(Player), "TrySetLastEquippedWeapon",
                new[] { typeof(bool), typeof(Comfort.Common.Callback) });

        [PatchPrefix]
        private static void Prefix(Player __instance)
        {
            if (!Plugin.Enabled) return;
            try
            {
                if (__instance == null) return;
                if (!Driver.IsAnimating(__instance)) return;
                Driver.StopAnimationInstantly(__instance);
            }
            catch (Exception e)
            {
                Plugin.LogSource?.LogError($"[cla] re-equip hook: {e.GetType().Name}: {e.Message}");
            }
        }
    }
}
