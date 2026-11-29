using System;
using System.Reflection;
using Comfort.Common;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Manimal.LoadAmmoAnim.Patches
{
    /// <summary>
    /// Catches LoadMagazineProcess.Start to grab the mag template id + per-round speed and
    /// kick off the animation on the first session edge.
    /// </summary>
    internal sealed class LoadMagazineStartPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(Player.PlayerInventoryController.LoadMagazineProcess), "Start");

        [PatchPrefix]
        private static void Prefix(Player.PlayerInventoryController.LoadMagazineProcess __instance)
        {
            if (!Plugin.Enabled) return;
            try
            {
                var world = Singleton<GameWorld>.Instance;
                var player = world != null ? world.MainPlayer : null;
                if (player == null) return;
                Driver.OnLoadStarted(player, __instance);
            }
            catch (Exception e)
            {
                Plugin.LogSource?.LogError($"[loadmag] {e.GetType().Name}: {e.Message}");
            }
        }

        /// <summary>
        /// Start() returns the task that resolves when the loading session ends. Polling it is
        /// the only exact "loading finished" signal; the mag counter does not tick per round.
        /// </summary>
        [PatchPostfix]
        private static void Postfix(
            Player.PlayerInventoryController.LoadMagazineProcess __instance,
            Il2CppSystem.Threading.Tasks.Task<Comfort.Common.IResult> __result)
        {
            if (!Plugin.Enabled) return;
            try
            {
                var world = Singleton<GameWorld>.Instance;
                var player = world != null ? world.MainPlayer : null;
                if (player == null) return;

                var session = Session.TryGet(player);
                if (session == null) return;
                session.LoadTask = __result;
            }
            catch (Exception e)
            {
                Plugin.LogSource?.LogError($"[loadmag] postfix {e.GetType().Name}: {e.Message}");
            }
        }
    }
}
