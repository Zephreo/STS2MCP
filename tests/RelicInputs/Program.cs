using System.Reflection;
using System.Security.Cryptography;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Relics;
using STS2_MCP;

const string expectedHash = "3FB1FA1BF0249087B706A5D0F062A60579E2F5B08DF4EE477DDD6F2607F654D5";
if (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(RelicModel).Assembly.Location))) != expectedHash)
    throw new InvalidOperationException("Use the repository-matching game assembly.");
typeof(ModManager).GetField("<State>k__BackingField", BindingFlags.NonPublic | BindingFlags.Static)!
    .SetValue(null, ModManagerState.Skipped);
ModelDb.Init();
var tome = (DustyTome)ModelDb.Relic<DustyTome>().ToMutable();
// Set the saved backing field without running localization/preview UI setup.
typeof(DustyTome).GetField("_ancientCard", BindingFlags.NonPublic | BindingFlags.Instance)!
    .SetValue(tome, ModelDb.Card<Corruption>().Id);
var input = McpMod.TestRelicInput(tome);
var runtime = (Dictionary<string, object?>)input["runtime"]!;
Check((string?)input["id"] == "DUSTY_TOME", "stable relic id");
Check((string?)runtime["ancient_card_id"] == "CORRUPTION", "configured card id without display text");
Check((bool)runtime["existing_runtime"]!, "existing runtime survives normalization");
Check(input["counter"] == null && !(bool)input["is_used_up"]! && !(bool)input["is_melted"]!, "ordinary physical flags");
typeof(DustyTome).GetField("_ancientCard", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(tome, null);
Check(((Dictionary<string, object?>)McpMod.TestRelicInput(tome)["runtime"]!)["ancient_card_id"] == null,
    "unconfigured Tome stays explicitly unconfigured");
var plain = McpMod.TestRelicInput(ModelDb.Relic<Anchor>().ToMutable());
Check(!((Dictionary<string, object?>)plain["runtime"]!).ContainsKey("ancient_card_id"), "other relics gain no Tome payload");
Console.WriteLine("6 production relic-input normalization checks passed against the matching game types.");
void Check(bool value, string message) { if (!value) throw new Exception(message); }

namespace STS2_MCP
{
    public static partial class McpMod
    {
        public static Dictionary<string, object?> TestRelicInput(RelicModel relic) => BuildRelicInput(relic);
        // The existing runtime serializer is outside this isolated helper test.
        private static Dictionary<string, object?> BuildRelicRuntimeState(RelicModel relic)
            => new() { ["existing_runtime"] = true };
    }
}
