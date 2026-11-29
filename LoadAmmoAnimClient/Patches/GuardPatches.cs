using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Manimal.LoadAmmoAnim.Patches
{
    /// <summary>
    /// Guards the brief controller-swap window where WeaponRootAnim is null. Both vanilla
    /// methods dereference it with no null check, which used to produce an NRE storm.
    /// </summary>
    internal sealed class PwaGuardPatch : ModulePatch
    {
        private static bool _loggedFirstSkip;

        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(EFT.Animations.ProceduralWeaponAnimation), "ProcessEffectors");

        [PatchPrefix]
        private static bool Prefix(EFT.Animations.ProceduralWeaponAnimation __instance)
        {
            if (!Plugin.Enabled || !Plugin.GuardsEnabled) return true;
            try
            {
                if (__instance == null) return true;
                var hands = __instance.HandsContainer;
                if (hands == null) return true;
                if (hands.WeaponRootAnim != null) return true;

                if (!_loggedFirstSkip)
                {
                    _loggedFirstSkip = true;
                    Plugin.LogSource?.LogInfo("[guards] suppressed ProcessEffectors (WeaponRootAnim is null)");
                }
                return false;
            }
            catch
            {
                return true;
            }
        }
    }

    internal sealed class VisualPassGuardPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(Player), "VisualPass");

        [PatchPrefix]
        private static bool Prefix(Player __instance)
        {
            if (!Plugin.Enabled || !Plugin.GuardsEnabled) return true;
            try
            {
                // Only intervene while our animation owns the hands.
                if (!Driver.IsAnimating(__instance)) return true;

                var pwa = __instance.ProceduralWeaponAnimation;
                if (pwa == null) return true;
                var hands = pwa.HandsContainer;
                if (hands == null) return true;
                return hands.WeaponRootAnim == null ? false : true;
            }
            catch
            {
                return true;
            }
        }
    }
}
