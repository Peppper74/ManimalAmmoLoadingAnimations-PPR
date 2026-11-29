using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Manimal.LoadAmmoAnim.Patches
{
    /// <summary>
    /// Kicks the bundle load off when the raid starts, so the first magazine load does not
    /// have to wait for it. A late controller swap aborts the game's load process, which is
    /// exactly what the first attempt used to suffer from.
    /// </summary>
    internal sealed class RaidStartWarmPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(GameWorld), "OnGameStarted");

        [PatchPostfix]
        private static void Postfix()
        {
            if (!Plugin.Enabled) return;
            try
            {
                MaterialFixer.CaptureReference();
                BundleRetainer.Ensure();
                Plugin.LogSource?.LogInfo($"[warm] bundle requested at raid start (loaded={BundleRetainer.IsLoaded()})");
            }
            catch (Exception e)
            {
                Plugin.LogSource?.LogError($"[warm] {e.GetType().Name}: {e.Message}");
            }
        }
    }
}
