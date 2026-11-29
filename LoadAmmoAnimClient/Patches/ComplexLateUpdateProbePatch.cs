using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Manimal.LoadAmmoAnim.Patches
{
    /// <summary>
    /// DIAGNOSTIC ONLY. Logs the player state right before vanilla Player.ComplexLateUpdate
    /// runs, once per distinct player, so the NRE storm can be attributed to a concrete null
    /// reference. Never skips the original method. Turn off with Debug/ProbeComplexLateUpdate.
    /// </summary>
    internal sealed class ComplexLateUpdateProbePatch : ModulePatch
    {
        private static readonly HashSet<IntPtr> Seen = new HashSet<IntPtr>();
        private static int _lines;
        private static int _calls;
        private static int _callsWithNullHands;
        private static int _summaries;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.GetDeclaredMethods(typeof(Player))
                       .FirstOrDefault(m => m.Name == "ComplexLateUpdate")
                   ?? AccessTools.Method(typeof(Player), "ComplexLateUpdate");
        }

        [PatchPrefix]
        private static void Prefix(Player __instance)
        {
            if (!Plugin.ProbeEnabled) return;

            try
            {
                _calls++;
                if (__instance == null) return;

                var handsNull = false;
                try { handsNull = __instance.HandsController == null; } catch { }
                if (handsNull) _callsWithNullHands++;

                IntPtr ptr;
                try { ptr = __instance.Pointer; }
                catch { return; }

                if (!Seen.Contains(ptr) && _lines < 20)
                {
                    Seen.Add(ptr);
                    _lines++;
                    Plugin.LogSource?.LogInfo(Describe(__instance, ptr));
                }

                if (_calls % 300 == 0 && _summaries < 10)
                {
                    _summaries++;
                    Plugin.LogSource?.LogInfo(
                        $"[probe] calls={_calls} handsNull={_callsWithNullHands} players={Seen.Count}");
                }
            }
            catch
            {
                // never interfere with the vanilla update
            }
        }

        private static string Describe(Player player, IntPtr ptr)
        {
            var animating = false;
            try { animating = Driver.IsAnimating(player); } catch { }

            return $"[probe] player=0x{ptr.ToInt64():X} local={Flag(() => player.IsYourPlayer)} " +
                   $"hands={Null(() => player.HandsController)} pwa={Null(() => player.ProceduralWeaponAnimation)} " +
                   $"container={Null(() => player.ProceduralWeaponAnimation.HandsContainer)} " +
                   $"root={Null(() => player.ProceduralWeaponAnimation.HandsContainer.WeaponRootAnim)} " +
                   $"movement={Null(() => player.MovementContext)} profile={Null(() => player.Profile)} " +
                   $"animating={animating}";
        }

        private static string Flag(Func<bool> get)
        {
            try { return get() ? "True" : "False"; } catch { return "err"; }
        }

        private static string Null<T>(Func<T> get) where T : class
        {
            try { return get() == null ? "NULL" : "ok"; } catch { return "err"; }
        }
    }
}
