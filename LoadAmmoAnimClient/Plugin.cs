using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Manimal.LoadAmmoAnim.Patches;

namespace Manimal.LoadAmmoAnim
{
    [BepInPlugin(BuildInfo.ModGuid, "Manimal-LoadAmmoAnim", BuildInfo.Version)]
    [BepInDependency("com.ozen.continuousloadammo", BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BasePlugin
    {
        public static ManualLogSource LogSource;
        public static bool Enabled = true;
        public static bool GuardsEnabled = true;
        public static bool ProbeEnabled = false;
        public static bool GuardComplexLateUpdate = true;

        public override void Load()
        {
            LogSource = Log;

            var enabledEntry = Config.Bind("General", "Enabled", true,
                "Master switch for the magazine loading animations.");
            Enabled = enabledEntry.Value;

            var guardsEntry = Config.Bind("General", "PwaGuards", true,
                "Null-guard ProcessEffectors/VisualPass during the controller swap. Turn off to test vanilla behaviour.");
            GuardsEnabled = guardsEntry.Value;

            var probeEntry = Config.Bind("Debug", "ProbeComplexLateUpdate", false,
                "Diagnostic: log player state before Player.ComplexLateUpdate once per player.");
            ProbeEnabled = probeEntry.Value;

            var lateGuard = Config.Bind("General", "GuardComplexLateUpdate", true,
                "Skip Player.ComplexLateUpdate for AI players that have no ProceduralWeaponAnimation. " +
                "Those calls NRE inside vanilla code every frame; skipping them changes nothing because " +
                "the vanilla body threw on its first access anyway.");
            GuardComplexLateUpdate = lateGuard.Value;

            LogSource.LogInfo($"[LoadAmmoAnim] v{BuildInfo.Version} (SPT 5.0 / IL2CPP) loading");

            var failed = 0;
            void Group(string name, Action body)
            {
                try
                {
                    body();
                    LogSource.LogInfo($"[LoadAmmoAnim] patch group '{name}' enabled");
                }
                catch (Exception e)
                {
                    failed++;
                    LogSource.LogError($"[LoadAmmoAnim] patch group '{name}' failed: {e.GetType().Name}: {e.Message}");
                }
            }

            Ticker.Install(LogSource, _ => failed++);

            Group("warm", () => new RaidStartWarmPatch().Enable());
            Group("loadmag", () => new LoadMagazineStartPatch().Enable());
            Group("usableinit", () => new UsableItemInitPatch().Enable());
            // Guard patches are intentionally NOT enabled. Under IL2CPP a detour on
            // ProceduralWeaponAnimation.ProcessEffectors or Player.VisualPass makes
            // Player.ComplexLateUpdate throw an NRE every frame from raid start, so the
            // 4.1-era null guards are worse than the problem they guarded against.
            // The detours are only needed with a late controller swap, which no longer happens.
            Group("cla", () => ClaCompat.Enable());
            Group("lateguard", () => new ComplexLateUpdateGuardPatch().Enable());
            Group("probe", () => new ComplexLateUpdateProbePatch().Enable());

            LogSource.LogInfo(
                $"[LoadAmmoAnim] ready. patch groups failed: {failed}; " +
                $"CLA installed: {ClaCompat.IsInstalled}; ItemFactory: {BundleSpec.FactorySource}");
        }
    }
}
