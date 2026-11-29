using System;
using System.Linq;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Manimal.LoadAmmoAnim.Patches
{
    /// <summary>
    /// AI players reach Player.ComplexLateUpdate without a ProceduralWeaponAnimation /
    /// HandsController / MovementContext (probe: 15 of 16 non-local players, ~59% of calls),
    /// and the vanilla body dereferences them unconditionally — that is the NRE flood.
    /// Skipping the method for exactly those players changes nothing behaviourally: the body
    /// already throws on its first access, so everything after it never ran anyway.
    /// </summary>
    internal sealed class ComplexLateUpdateGuardPatch : ModulePatch
    {
        private static int _skipped;
        private static bool _logged;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.GetDeclaredMethods(typeof(Player))
                       .FirstOrDefault(m => m.Name == "ComplexLateUpdate")
                   ?? AccessTools.Method(typeof(Player), "ComplexLateUpdate");
        }

        [PatchPrefix]
        private static bool Prefix(Player __instance)
        {
            if (!Plugin.Enabled || !Plugin.GuardComplexLateUpdate) return true;

            try
            {
                if (__instance == null) return true;

                var pwa = __instance.ProceduralWeaponAnimation;
                if (pwa != null) return true;

                _skipped++;
                if (!_logged)
                {
                    _logged = true;
                    Plugin.LogSource?.LogInfo(
                        "[guards] ComplexLateUpdate skipped for a player without ProceduralWeaponAnimation (bot) - vanilla would NRE here");
                }

                return false;
            }
            catch
            {
                return true;
            }
        }
    }
}
