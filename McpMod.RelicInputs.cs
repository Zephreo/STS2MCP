using System.Collections.Generic;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;

namespace STS2_MCP;

public static partial class McpMod
{
    // Shared by held relics and configured Ancient previews. Display text is
    // not an identity: Dusty Tome has selected its card before it is obtained.
    private static Dictionary<string, object?> BuildRelicInput(RelicModel relic)
    {
        var runtime = BuildRelicRuntimeState(relic);
        if (relic is DustyTome tome)
            runtime["ancient_card_id"] = tome.AncientCard?.Entry;
        return new Dictionary<string, object?>
        {
            ["id"] = relic.Id.Entry,
            // Golden Compass hides its counter, but this is its saved act.
            ["counter"] = relic is GoldenCompass compass
                ? compass.GoldenPathAct
                : (relic.ShowCounter ? relic.DisplayAmount : (int?)null),
            ["is_used_up"] = relic.IsUsedUp,
            ["is_wax"] = relic.IsWax,
            ["is_melted"] = relic.IsMelted,
            ["runtime"] = runtime
        };
    }
}
