using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Manimal.LoadAmmoAnim.Patches
{
    /// <summary>
    /// Binds and drives the bundle's Animator right after the usable-item controller has
    /// finished its vanilla setup. The bundle prefab is spawned from the item's UsePrefab
    /// by ObjectsFactory.CreateItemUsablePrefab, so nothing else has to be overridden.
    /// </summary>
    internal sealed class UsableItemInitPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(
                typeof(Player.UsableItemController),
                "InitializeController",
                new[] { typeof(Player), typeof(WeaponPrefab) });

        [PatchPostfix]
        private static void Postfix(Player.UsableItemController __instance, Player player, WeaponPrefab weaponPrefab)
        {
            if (!Plugin.Enabled) return;

            try
            {
                if (__instance == null) return;
                var item = __instance.GetItem();
                if (!BundleSpec.IsBundleItem(item)) return;

                Driver.BindAnimator(player, __instance, weaponPrefab);
            }
            catch (Exception e)
            {
                Plugin.LogSource?.LogError($"[usableinit] {e.GetType().Name}: {e.Message}");
            }
        }
    }
}
