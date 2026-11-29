using System.Reflection;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Services.Modding.Custom;

namespace LoadAmmoAnimMod;

/// <summary>
/// Registers the hidden animation-bundle item on the server. Replaces WTT-ServerCommonLib:
/// SPT 5.0 has a native CustomItemService, so the item is created directly from the
/// PortableRangeFinder template instead of going through JSONC files.
/// </summary>
public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = BuildInfo.ModGuid;
    public string Name { get; init; } = "LoadAmmoAnim";
    public string Author { get; init; } = "Manimal";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new(BuildInfo.Version);
    public SemanticVersioning.Range SptVersion { get; init; } = new(BuildInfo.SptVersion);
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; } = "";
    public bool HasPrepatcher { get; init; }
    public string License { get; init; } = "MIT";
}

[Injectable(TypePriority = OnLoadOrder.Preload + 2)]
public class LoadAmmoAnimServer(
    CustomItemService customItemService,
    ISptLogger<LoadAmmoAnimServer> logger) : IOnLoad
{
    private const string BundlePath = "manimal/stanags_container.bundle";

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            var details = new NewItemFromCloneDetails
            {
                ItemTplToClone = BuildInfo.CloneSourceTpl,
                ParentId = BuildInfo.CloneParentId,
                NewId = BuildInfo.BundleItemTpl,
                NewItemName = "LoadAmmoAnimBundle",
                HandbookParentId = BuildInfo.HandbookParentId,
                AddToHandbook = false,
                AddToFleaPriceDb = false,
                FleaPriceRoubles = 0,
                HandbookPriceRoubles = 0,
                OverrideProperties = new TemplateItemProperties
                {
                    // Without an ItemSound the client logs "FATAL There is no handler for hash: 0"
                    // every time the item is created (it looked up sound handler 0).
                    ItemSound = "spec_multitool",
                    Weight = 0,
                    // OverrideProperties REPLACES the cloned _props instead of merging, so
                    // anything not listed here becomes 0/null (probe showed size 0x0).
                    Width = 1,
                    Height = 1,
                    StackMaxSize = 1,
                    Prefab = new Prefab
                    {
                        Path = "assets/content/weapons/usable_items/item_ranger_1500/item_ranger_1500_container.bundle",
                        Rcid = ""
                    },
                    ExaminedByDefault = true,
                    QuestItem = true,
                    CanSellOnRagfair = false,
                    Unlootable = true,
                    InsuranceDisabled = true,
                    UsePrefab = new Prefab { Path = BundlePath, Rcid = "" }
                },
                Locales = new Dictionary<string, LocaleDetails>
                {
                    ["en"] = new LocaleDetails
                    {
                        Name = "[LoadAmmoAnim] Animation Bundle",
                        ShortName = "AnimBundle",
                        Description = "Internal placeholder item used by LoadAmmoAnim for magazine loading animations. Do not remove."
                    }
                }
            };

            var result = customItemService.CreateItemFromClone(details, Assembly.GetExecutingAssembly());

            if (result != null && result.Success)
                logger.Info($"[LoadAmmoAnim] bundle item {BuildInfo.BundleItemTpl} registered");
            else
                logger.Error($"[LoadAmmoAnim] bundle item registration failed: {result?.Errors}");
        }
        catch (Exception e)
        {
            logger.Error($"[LoadAmmoAnim] server mod failed: {e.GetType().Name}: {e.Message}");
        }

        return Task.CompletedTask;
    }
}
