using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

if (args.Length is < 1 or > 2)
{
    Console.Error.WriteLine("Usage: GameSurface <mainline sts2.dll> [<public beta sts2.dll>]");
    return 2;
}

bool passed = CheckGameSurface(args[0], "mainline", publicBeta: false);
if (args.Length == 2)
    passed &= CheckGameSurface(args[1], "public beta", publicBeta: true);
return passed ? 0 : 1;

// Check version-sensitive reflection and Harmony targets without loading the game or Godot.
// Keep these bindings in sync with the corresponding mod adapters.
//
// Only bindings the compiler cannot see belong here: a private member read by name, a Harmony
// target named by string, a member reached through `GetInstanceFieldValue`, or a type a build may
// not have. A direct call is checked by building the mod against that build's assemblies. Each
// check group is a named function so the game-update ledger (docs/game-update-*/mod.md) can cite
// the one that pins a row.
static bool CheckGameSurface(string path, string branch, bool publicBeta)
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

        void RequireFields(string ns, string typeName, params string[] names)
        {
            foreach (var name in names)
                Require(ns, typeName, name);
        }

        // For a binding whose TYPE the compiler already pins (a `typeof(...)` in the mod) or that
        // the mod itself finds by type name: only the member is version-sensitive, so the type is
        // matched by name in any namespace.
        void RequireOnTypeNamed(string typeName, string name, int? parameters = null)
        {
            foreach (var ((_, candidate), type) in types)
            {
                if (candidate != typeName)
                    continue;
                if (parameters == null && type.GetFields().Any(handle =>
                        metadata.GetString(metadata.GetFieldDefinition(handle).Name) == name))
                    return;
                if (parameters != null && type.GetMethods().Any(handle =>
                        MatchesMethod(metadata, handle, name, parameters.Value)))
                    return;
            }
            missing.Add($"{typeName}.{name}" + (parameters == null ? "" : $" ({parameters} parameters)"));
        }

        const string core = "MegaCrit.Sts2.Core.";
        const string mainMenu = core + "Nodes.Screens.MainMenu";
        const string cardSelection = core + "Nodes.Screens.CardSelection";
        const string characterSelect = core + "Nodes.Screens.CharacterSelect";
        const string timeline = core + "Nodes.Screens.Timeline";
        const string settings = core + "Nodes.Screens.Settings";

        // McpMod.Merchant.cs picks the purchase API by reflection, so each branch must expose
        // exactly one of the two: the beta's synchronized purchase, or mainline's entry wrapper.
        void CheckMerchant()
        {
            if (publicBeta)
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
        }

        // McpMod.CardGridSelection.cs and the card_select / card_reward builders in
        // McpMod.StateBuilder.cs. `_selectedCards` is each screen's own HashSet (read with
        // GetField on the runtime type, so it must sit on the screen class itself);
        // `_openedTicks` is NChooseACardSelectionScreen.SelectHolder's 350 ms deadzone;
        // `_completionSource` is the TaskCompletionSource<int?> NCardRewardSelectionScreen resolves.
        void CheckCardSelectionScreens()
        {
            Require(core + "Nodes.Cards", "NCardGrid", "_cards");
            Require(cardSelection, "NCardGridSelectionScreen", "_grid");
            Require(cardSelection, "NCardGridSelectionScreen", "OnCardClicked", 1);
            Require(cardSelection, "NDeckEnchantSelectScreen", "PreviewSelection", 0);
            Require(cardSelection, "NDeckEnchantSelectScreen", "ConfirmSelection", 1);
            foreach (var screen in new[]
                     {
                         "NDeckUpgradeSelectScreen", "NDeckTransformSelectScreen", "NDeckEnchantSelectScreen",
                         "NDeckCardSelectScreen", "NSimpleCardSelectScreen", "NCombatPileCardSelectScreen",
                     })
                Require(cardSelection, screen, "_selectedCards");
            Require(cardSelection, "NChooseACardSelectionScreen", "_openedTicks");
            Require(cardSelection, "NCardRewardSelectionScreen", "_completionSource");
        }

        // RewardsSetIsOutstanding reads NRewardsScreen's private `_isTerminal` and `_rewardsSet`;
        // BuildSpecialCardReward reads SpecialCardReward's `_card`.
        void CheckRewardScreens()
        {
            RequireFields(core + "Nodes.Screens", "NRewardsScreen", "_isTerminal", "_rewardsSet");
            Require(core + "Rewards", "SpecialCardReward", "_card");
        }

        // McpMod.CrystalSphere.cs patches CrystalSphereMinigame by type NAME (its three-argument
        // constructor and CellClicked); CrystalSphereIsOutstanding reads NCrystalSphereScreen's
        // `_entity` and then the minigame's `_completionSource`.
        void CheckCrystalSphere()
        {
            const string sphere = core + "Events.Custom.CrystalSphereEvent";
            Require(sphere, "CrystalSphereMinigame", ".ctor", 3);
            Require(sphere, "CrystalSphereMinigame", "CellClicked", 1);
            Require(sphere, "CrystalSphereMinigame", "_completionSource");
            Require(core + "Nodes.Events.Custom.CrystalSphere", "NCrystalSphereScreen", "_entity");
        }

        // The menu, submenu, join, profile and game-over handlers in McpMod.StateBuilder.cs,
        // McpMod.Actions.cs and McpMod.Profile.cs read every button by its private field name.
        // `_backButton` and `_stack` are NSubmenu's, inherited by every submenu and NTimelineScreen.
        void CheckMenus()
        {
            RequireFields(mainMenu, "NMainMenu", "_continueButton", "_abandonRunButton", "_singleplayerButton",
                "_multiplayerButton", "_compendiumButton", "_timelineButton", "_settingsButton", "_quitButton");
            RequireFields(mainMenu, "NSubmenu", "_backButton", "_stack");
            RequireFields(mainMenu, "NSingleplayerSubmenu", "_standardButton", "_dailyButton", "_customButton");
            RequireFields(mainMenu, "NMultiplayerHostSubmenu", "_standardButton", "_dailyButton", "_customButton");
            RequireFields(mainMenu, "NMultiplayerSubmenu", "_hostButton", "_joinButton", "_loadButton", "_abandonButton");
            RequireFields(mainMenu, "NJoinFriendScreen", "_loadingFriendsIndicator", "_loadingOverlay",
                "_noFriendsLabel", "_buttonContainer", "_refreshButton");
            Require(core + "Nodes.Screens.ProfileScreen", "NProfileScreen", "_profileButtons");
            Require(core + "Nodes.Screens.ProfileScreen", "NProfileButton", "_profileId");
            Require(core + "Nodes.Screens.ProfileScreen", "NProfileButton", "SwitchToThisProfile", 0);
            Require(core + "Nodes.Screens.GameOverScreen", "NGameOverScreen", "_mainMenuButton");
            Require(core + "Nodes.Ftue", "NAcceptTutorialsFtue", "_verticalPopup");
            RequireFields(core + "Nodes.CommonUi", "NVerticalPopup", "<YesButton>k__BackingField",
                "<NoButton>k__BackingField");
        }

        // Character select, custom run and the multiplayer load lobby, all read by private field.
        void CheckCharacterSelect()
        {
            RequireFields(characterSelect, "NCharacterSelectScreen", "_selectedButton", "_ascensionPanel",
                "_embarkButton", "_backButton", "_unreadyButton");
            Require(characterSelect, "NAscensionPanel", "_maxAscension");
            RequireFields(core + "Nodes.Screens.CustomRun", "NCustomRunScreen", "_selectedButton", "_seedInput",
                "_confirmButton", "_backButton", "_unreadyButton");
            RequireFields(characterSelect, "NMultiplayerLoadGameScreen", "_runLobby", "_confirmButton",
                "_backButton", "_unreadyButton");
        }

        // BuildStartRunLobbyState and GetLoadLobbyPlayers read both rosters reflectively, because
        // v0.111 renamed StartRunLobby's element type (LobbyPlayer -> StartRunLobbyPlayer), demoted
        // MaxPlayers to the constructor's `_maxPlayers`, and folded LoadRunLobby's connected ids and
        // ready flags into a Players list of LoadRunLobbyPlayer. Naming either struct would bake a
        // typeref another build cannot resolve.
        void CheckLobbies()
        {
            const string lobby = core + "Multiplayer.Game.Lobby";
            const string players = core + "Entities.Multiplayer";
            Require(lobby, "StartRunLobby", "get_Players", 0);
            Require(lobby, "StartRunLobby", "get_LocalPlayer", 0);
            Require(lobby, "StartRunLobby", "_maxPlayers");
            Require(lobby, "StartRunLobby", "IsAboutToBeginGame", 0);
            RequireFields(players, "StartRunLobbyPlayer", "id", "slotId", "character", "isReady");
            Require(lobby, "LoadRunLobby", "get_Players", 0);
            RequireFields(players, "LoadRunLobbyPlayer", "id", "isReady");
        }

        // The timeline handlers in McpMod.Actions.cs: NTimelineScreen's queue and input gate, the
        // inspect screen's close button, the tutorial's acknowledge button, and the epoch ids each
        // queued unlock screen holds.
        void CheckTimeline()
        {
            RequireFields(timeline, "NTimelineScreen", "_backButton", "_unlockScreens", "_isUiVisible", "_inputBlocker");
            Require(timeline, "NEpochInspectScreen", "_closeButton");
            Require(timeline, "NTimelineTutorial", "_acknowledgeButton");
            // Mainline only: the public beta removed NUnlockEpochScreen, and these reads are
            // best-effort (a missing field contributes no ids rather than failing the action).
            if (publicBeta)
                return;
            const string unlocks = timeline + ".UnlockScreens";
            Require(unlocks, "NUnlockCharacterScreen", "_epoch");
            Require(unlocks, "NUnlockEpochScreen", "_unlockedEpochs");
            Require(unlocks, "NUnlockTimelineScreen", "_erasToUnlock");
        }

        // McpMod.SettingsUI.cs: the Instant Mode line is injected from NSettingsScreen._Ready into
        // NSettingsPanel.Content, and its tickbox and hover tip are patched by name.
        void CheckSettings()
        {
            Require(settings, "NSettingsScreen", "_Ready", 0);
            Require(settings, "NSettingsPanel", "get_Content", 0);
            Require(settings, "NFastModeTickbox", "SetFromSettings", 0);
            Require(settings, "NFastModeTickbox", "OnTick", 0);
            Require(settings, "NFastModeTickbox", "OnUntick", 0);
            Require(settings, "NFastModeHoverTip", "_Ready", 0);
            Require(settings, "NFastModeHoverTip", "_hoverTip");
        }

        // GetProfileProgressPath picks GetProgressPathForProfile's arity at runtime (v0.111 added
        // `bool? forceModState`). RngCoords exports a stream through Rng.ToSerializable(), whose
        // SerializableRng carries the live xoshiro state as `state0..3` plus `counter`.
        void CheckSaves()
        {
            Require(core + "Saves.Managers", "ProgressSaveManager", "GetProgressPathForProfile", 2);
            Require(core + "Random", "Rng", "ToSerializable", 0);
            RequireFields(core + "Saves", "SerializableRng", "counter", "state0", "state1", "state2", "state3");
        }

        // Static `?? throw` field bindings: each is resolved in McpMod's type initializer, so a
        // rename throws there and takes the whole mod down at load, not just one export.
        void CheckStaticFieldBindings()
        {
            Require(core + "Combat.History", "CombatHistoryEntry", "_playerTurnNumbers");
            Require(core + "Combat", "CombatState", "_nextCreatureId");
            Require(core + "Combat", "CombatManager", "_cardOrPotionEffectDepth");
            Require(core + "Entities.Cards", "CardEnergyCost", "_localModifiers");
            RequireFields(core + "Models", "CardModel", "_temporaryStarCosts", "_hasSingleTurnRetain", "_hasSingleTurnSly");
            Require(core + "Models.Orbs", "GlassOrb", "_passiveVal");
        }

        // Saved counters BuildCardInfo exports beside a card: Guilty's `combats_seen` and v0.111
        // Dowsing's `rooms_entered` (Dowsing.RoomsEntered, its [SavedProperty]), both read by the
        // route's deck model.
        void CheckCardExports()
        {
            Require(core + "Models.Cards", "Guilty", "get_CombatsSeen", 0);
            Require(core + "Models.Cards", "Dowsing", "get_RoomsEntered", 0);
        }

        // Harmony targets in McpMod.CombatReplay.cs, McpMod.RelicBagGeneration.cs and
        // McpMod.LoadingDiagnostics.cs, and the relic bag fields McpMod.RngStreams.cs reads.
        void CheckPatchTargets()
        {
            Require(core + "Multiplayer.Replay", "CombatReplayWriter", "WriteReplay", 2);
            RequireFields(core + "Multiplayer.Replay", "CombatReplayWriter", "_replay", "_writer");
            Require(core + "Multiplayer.Serialization", "PacketWriter", "get_Buffer", 0);
            Require(core + "Multiplayer.Serialization", "PacketWriter", "get_BytePosition", 0);
            Require(core + "GameActions", "EndPlayerTurnAction", ".ctor", 2);
            Require(core + "GameActions", "DiscardPotionGameAction", ".ctor", 3);
            Require(core + "Runs", "RelicGrabBag", "RemoveDisallowedRelicsFromDeques", 1);
            Require(core + "Runs", "RelicGrabBag", "RefreshRarity", 1);
            RequireFields(core + "Runs", "RelicGrabBag", "_deques", "_mpFallbackDequeue", "_refreshAllowed", "_originalRelics");
            Require(core + "Multiplayer.Game", "NetLoadingHandle", ".ctor", 1);
            Require(core + "Multiplayer.Game", "NetLoadingHandle", "Dispose", 0);
        }

        // Stale-proceed guards in McpMod.StrayMapGuard.cs: every handler that opens the map from a
        // room's or overlay's Proceed. A rename leaves that guard silently unapplied.
        void CheckStaleProceedGuards()
        {
            Require(core + "Nodes.Rooms", "NRestSiteRoom", "OnProceedButtonReleased", 1);
            Require(core + "Nodes.Rooms", "NTreasureRoom", "OnProceedButtonReleased", 1);
            Require(core + "Nodes.Rooms", "NMerchantRoom", "HideScreen", 1);
            Require(core + "Nodes.Rooms", "NEventRoom", "Proceed", 0);
            Require(core + "Nodes.Events.Custom", "NFakeMerchant", "HideScreen", 1);
            Require(core + "Nodes.Screens", "NRewardsScreen", "OnProceedButtonPressed", 1);
        }

        // McpMod.Prediction.cs builds each enemy's intent_machine from MonsterMoveStateMachine's
        // private cursor fields and ConditionalBranchState's private States; McpMod.MoveEffects.cs
        // reads each MoveState's `_onPerform` callback. Every read is null-tolerant, so a rename
        // drops intent_machine (or a move's effects) for every enemy without an error.
        void CheckIntentMachine()
        {
            const string machine = core + "MonsterMoves.MonsterMoveStateMachine";
            RequireFields(machine, "MonsterMoveStateMachine", "_currentState", "_initialState", "_performedFirstMove");
            Require(machine, "ConditionalBranchState", "get_States", 0);
            Require(machine, "MoveState", "_onPerform");
        }

        // Private model state exported beside a creature, power or act, each read null-tolerantly:
        // the Fabricator's `_lastSpawned` (matched by type name in McpMod.StateBuilder.cs),
        // PowerModel's `_internalData`, ActModel's `_rooms` (BuildActState) and
        // CombatHistoryEntry's private RoundNumber (McpMod.MultiplayerState.cs).
        void CheckModelExports()
        {
            RequireOnTypeNamed("Fabricator", "_lastSpawned");
            RequireOnTypeNamed("PowerModel", "_internalData");
            RequireOnTypeNamed("ActModel", "_rooms");
            Require(core + "Combat.History", "CombatHistoryEntry", "get_RoundNumber", 0);
        }

        CheckMerchant();
        CheckCardSelectionScreens();
        CheckRewardScreens();
        CheckCrystalSphere();
        CheckMenus();
        CheckCharacterSelect();
        CheckLobbies();
        CheckTimeline();
        CheckSettings();
        CheckSaves();
        CheckStaticFieldBindings();
        CheckCardExports();
        CheckPatchTargets();
        CheckStaleProceedGuards();
        CheckIntentMachine();
        CheckModelExports();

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
