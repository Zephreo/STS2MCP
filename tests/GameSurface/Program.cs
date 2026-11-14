using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: GameSurface <mainline sts2.dll> <public beta sts2.dll>");
    return 2;
}

bool mainlinePassed = CheckGameSurface(args[0], "mainline", synchronizedMerchant: false);
bool betaPassed = CheckGameSurface(args[1], "public beta", synchronizedMerchant: true);
return mainlinePassed && betaPassed ? 0 : 1;

// Check version-sensitive reflection and Harmony targets without loading the game or Godot.
// Keep these bindings in sync with the corresponding mod adapters.
static bool CheckGameSurface(string path, string branch, bool synchronizedMerchant)
{
    try
    {
        using var stream = File.OpenRead(path);
        using var assembly = new PEReader(stream);
        var metadata = assembly.GetMetadataReader();
        var types = metadata.TypeDefinitions.Select(metadata.GetTypeDefinition)
            .Where(type => type.GetDeclaringType().IsNil).ToDictionary(
            type => (metadata.GetString(type.Namespace), metadata.GetString(type.Name)),
            type => type);
        var missing = new List<string>();

        void Require(string ns, string typeName, string name, int? parameters = null)
        {
            if (types.TryGetValue((ns, typeName), out var type))
            {
                if (parameters == null && type.GetFields().Any(handle =>
                        metadata.GetString(metadata.GetFieldDefinition(handle).Name) == name))
                    return;
                if (parameters != null && type.GetMethods().Any(handle =>
                        MatchesMethod(metadata, handle, name, parameters.Value)))
                    return;
            }
            missing.Add($"{ns}.{typeName}.{name}" + (parameters == null ? "" : $" ({parameters} parameters)"));
        }

        const string core = "MegaCrit.Sts2.Core.";
        if (synchronizedMerchant)
        {
            Require(core + "Runs", "RunManager", "get_MerchantSynchronizer", 0);
            Require(core + "Multiplayer.Game", "MerchantSynchronizer", "PurchaseLocalEntry", 1);
            Require(core + "Entities.Merchant", "MerchantInventory", "get_IsBlitzShop", 0);
        }
        else
        {
            Require(core + "Rooms", "MerchantRoom", "GetLocalInventory", 0);
            Require(core + "Entities.Merchant", "MerchantEntry", "OnTryPurchaseWrapper", 2);
        }

        Require(core + "Nodes.Rooms", "NMerchantRoom", "get_Inventory", 0);
        Require(core + "Nodes.Screens.Shops", "NMerchantInventory", "get_Inventory", 0);
        Require(core + "Nodes.Cards", "NCardGrid", "_cards");
        Require(core + "Nodes.Screens.CardSelection", "NCardGridSelectionScreen", "_grid");
        Require(core + "Nodes.Screens.CardSelection", "NCardGridSelectionScreen", "OnCardClicked", 1);
        Require(core + "Nodes.Screens.CardSelection", "NDeckEnchantSelectScreen", "PreviewSelection", 0);
        Require(core + "Nodes.Screens.CardSelection", "NDeckEnchantSelectScreen", "ConfirmSelection", 1);
        Require(core + "Multiplayer.Replay", "CombatReplayWriter", "WriteReplay", 2);
        Require(core + "Multiplayer.Replay", "CombatReplayWriter", "_replay");
        Require(core + "Multiplayer.Replay", "CombatReplayWriter", "_writer");
        Require(core + "Multiplayer.Serialization", "PacketWriter", "get_Buffer", 0);
        Require(core + "Multiplayer.Serialization", "PacketWriter", "get_BytePosition", 0);
        Require(core + "GameActions", "EndPlayerTurnAction", ".ctor", 2);
        Require(core + "GameActions", "DiscardPotionGameAction", ".ctor", 3);
        Require(core + "Runs", "RelicGrabBag", "RemoveDisallowedRelicsFromDeques", 1);
        Require(core + "Runs", "RelicGrabBag", "RefreshRarity", 1);
        Require(core + "Models", "CardModel", "_hasSingleTurnRetain");
        Require(core + "Models", "CardModel", "_hasSingleTurnSly");
        Require(core + "Nodes.Screens.Settings", "NSettingsScreen", "_Ready", 0);
        Require(core + "Nodes.Screens.Settings", "NFastModeTickbox", "SetFromSettings", 0);
        Require(core + "Nodes.Screens.Settings", "NFastModeTickbox", "OnTick", 0);
        Require(core + "Nodes.Screens.Settings", "NFastModeTickbox", "OnUntick", 0);
        Require(core + "Nodes.Screens.Settings", "NFastModeHoverTip", "_Ready", 0);
        Require(core + "Multiplayer.Game", "NetLoadingHandle", ".ctor", 1);
        Require(core + "Multiplayer.Game", "NetLoadingHandle", "Dispose", 0);

        if (missing.Count == 0)
        {
            Console.WriteLine($"{branch}: game bindings passed ({path})");
            return true;
        }

        foreach (var binding in missing)
            Console.Error.WriteLine($"{branch}: missing {binding}");
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException)
    {
        Console.Error.WriteLine($"{branch}: could not inspect {path}: {ex.Message}");
    }
    return false;
}

static bool MatchesMethod(MetadataReader metadata, MethodDefinitionHandle handle, string name, int parameters)
{
    var method = metadata.GetMethodDefinition(handle);
    if (metadata.GetString(method.Name) != name)
        return false;

    var signature = metadata.GetBlobReader(method.Signature);
    if (signature.ReadSignatureHeader().IsGeneric)
        signature.ReadCompressedInteger();
    return signature.ReadCompressedInteger() == parameters;
}
