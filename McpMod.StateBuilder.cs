using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Nodes.Events.Custom;
using MegaCrit.Sts2.Core.Nodes.Events.Custom.CrystalSphere;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Rewards;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Relics;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Nodes.Screens.TreasureRoomRelic;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.PotionPools;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Orbs;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.CustomRun;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Platform.Steam;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Screens.GameOverScreen;
using MegaCrit.Sts2.Core.Nodes.Screens.Timeline;
using MegaCrit.Sts2.Core.Timeline.Epochs;
using MegaCrit.Sts2.Core.ValueProps;
using MegaCrit.Sts2.Core.Nodes.Screens.Settings;
using MegaCrit.Sts2.Core.Nodes.Screens.ProfileScreen;
using Godot;

namespace STS2_MCP;

public static partial class McpMod
{
    private static Dictionary<string, object?> BuildGameState()
    {
        var result = new Dictionary<string, object?>();
        var tree = (Godot.Engine.GetMainLoop()) as SceneTree;

        if (tree?.Root != null)
        {
            var ftueState = BuildVisibleFtueState(tree.Root);
            if (ftueState != null)
                return ftueState;
        }

        if (!RunManager.Instance.IsInProgress)
        {
            result["state_type"] = "menu";

            // Detect which menu screen is active
            if (tree?.Root != null)
            {
                // Custom run setup screen (seed / ascension / modifiers + its own
                // character buttons). It is a submenu pushed over the singleplayer
                // or multiplayer-host submenu, and it is NOT an NCharacterSelectScreen,
                // so it needs its own detection before either of those.
                if (!result.ContainsKey("menu_screen"))
                {
                    var customRun = FindFirst<NCustomRunScreen>(tree.Root);
                    if (customRun != null && IsNodeVisible(customRun))
                    {
                        AddCustomRunMenuState(result, customRun);
                    }
                }

                if (!result.ContainsKey("menu_screen"))
                {
                // Check for singleplayer submenu (Standard / Daily / Custom)
                var spSubmenu = FindFirst<NSingleplayerSubmenu>(tree.Root);
                if (spSubmenu != null && IsNodeVisible(spSubmenu))
                {
                    result["menu_screen"] = "singleplayer";
                    result["message"] = "Select game mode.";

                    var modeOptions = new List<Dictionary<string, object?>>();
                    var modeFields = new[] { ("_standardButton", "standard"), ("_dailyButton", "daily"), ("_customButton", "custom") };
                    foreach (var (fieldName, label) in modeFields)
                    {
                        try
                        {
                            var btn = GetInstanceFieldValue(spSubmenu, fieldName);
                            if (btn is Control ctrl && IsNodeVisible(ctrl))
                            {
                                var isEnabled = btn.GetType().GetProperty("IsEnabled")?.GetValue(btn) as bool?;
                                modeOptions.Add(new Dictionary<string, object?>
                                {
                                    ["name"] = label,
                                    ["enabled"] = isEnabled ?? true
                                });
                            }
                        }
                        catch { }
                    }
                    AddMenuOptionIfVisible(modeOptions, spSubmenu, "_backButton", "back");
                    result["options"] = modeOptions;
                }
                // Check for multiplayer host submenu (Standard / Daily / Custom for multiplayer)
                else
                {
                    var mpHostSubmenu = FindFirst<NMultiplayerHostSubmenu>(tree.Root);
                    if (mpHostSubmenu != null && IsNodeVisible(mpHostSubmenu))
                    {
                        result["menu_screen"] = "multiplayer_host";
                        result["message"] = "Multiplayer host: select game mode.";

                        var modeOptions = new List<Dictionary<string, object?>>();
                        var modeFields = new[] { ("_standardButton", "standard"), ("_dailyButton", "daily"), ("_customButton", "custom") };
                        foreach (var (fieldName, label) in modeFields)
                        {
                            try
                            {
                                var btn = GetInstanceFieldValue(mpHostSubmenu, fieldName);
                                if (btn is Control ctrl && IsNodeVisible(ctrl))
                                {
                                    var isEnabled = btn.GetType().GetProperty("IsEnabled")?.GetValue(btn) as bool?;
                                    modeOptions.Add(new Dictionary<string, object?>
                                    {
                                        ["name"] = label,
                                        ["enabled"] = isEnabled ?? true
                                    });
                                }
                            }
                            catch { }
                        }
                        AddMenuOptionIfVisible(modeOptions, mpHostSubmenu, "_backButton", "back");
                        result["options"] = modeOptions;
                    }
                    else
                    {
                        // Check for multiplayer submenu (Host / Join / Load / Abandon)
                        var mpSubmenu = FindFirst<NMultiplayerSubmenu>(tree.Root);
                        if (mpSubmenu != null && IsNodeVisible(mpSubmenu))
                        {
                            result["menu_screen"] = "multiplayer";
                            result["message"] = "Multiplayer menu.";

                            var mpOptions = new List<Dictionary<string, object?>>();
                            var mpFields = new[] { ("_hostButton", "host"), ("_joinButton", "join"), ("_loadButton", "load"), ("_abandonButton", "abandon") };
                            foreach (var (fieldName, label) in mpFields)
                            {
                                try
                                {
                                    var btn = GetInstanceFieldValue(mpSubmenu, fieldName);
                                    if (btn is Control ctrl && IsNodeVisible(ctrl))
                                    {
                                        var isEnabled = btn.GetType().GetProperty("IsEnabled")?.GetValue(btn) as bool?;
                                        mpOptions.Add(new Dictionary<string, object?>
                                        {
                                            ["name"] = label,
                                            ["enabled"] = isEnabled ?? true
                                        });
                                    }
                                }
                                catch { }
                            }
                            AddMenuOptionIfVisible(mpOptions, mpSubmenu, "_backButton", "back");
                            result["options"] = mpOptions;
                        }
                    }
                }
                // Multiplayer Join Friend screen (lives in the same submenu stack as
                // NMultiplayerSubmenu; pushed when the user clicks "join")
                if (result.ContainsKey("menu_screen") == false)
                {
                    var joinScreen = FindFirst<NJoinFriendScreen>(tree.Root);
                    if (joinScreen != null && IsNodeVisible(joinScreen))
                    {
                        AddMultiplayerJoinMenuState(result, joinScreen);
                    }
                }

                // Multiplayer Load lobby — resume saved MP run. Pushed by NMultiplayerSubmenu
                // when "load" is clicked (host) or by JoinFlow when joining a save in progress (client).
                if (result.ContainsKey("menu_screen") == false)
                {
                    var loadLobby = FindFirst<NMultiplayerLoadGameScreen>(tree.Root);
                    if (loadLobby != null && IsNodeVisible(loadLobby))
                    {
                        AddMultiplayerLoadLobbyMenuState(result, loadLobby);
                    }
                }

                // Check for character select screen
                if (result.ContainsKey("menu_screen") == false)
                {
                    var charSelect = FindFirst<NCharacterSelectScreen>(tree.Root);
                    if (charSelect != null && IsNodeVisible(charSelect))
                    {
                        AddCharacterSelectMenuState(result, charSelect);
                    }
                    else
                    {
                        // Check for other screens
                        var timelineScreen = FindFirst<NTimelineScreen>(tree.Root);
                        var compendiumSubmenu = FindFirst<NCompendiumSubmenu>(tree.Root);
                        var settingsScreen = FindFirst<NSettingsScreen>(tree.Root);

                        if (timelineScreen != null && IsNodeVisible(timelineScreen))
                        {
                            result["menu_screen"] = "timeline";
                            result["message"] = "Timeline screen.";
                            result["options"] = new List<Dictionary<string, object?>>
                            {
                                new() { ["name"] = "advance", ["enabled"] = true },
                                new() { ["name"] = "back", ["enabled"] = true }
                            };

                            // Read epochs from ProgressState (stable, not hover-dependent)
                            try
                            {
                                var progress = SaveManager.Instance?.Progress;
                                if (progress != null)
                                {
                                    var epochList = new List<Dictionary<string, object?>>();
                                    var revealedCount = 0;
                                    var obtainedCount = 0;
                                    var lockedCount = 0;
                                    var noSlotCount = 0;
                                    foreach (var epoch in progress.Epochs)
                                    {
                                        var eraName = epoch.Id;
                                        var state = epoch.State.ToString();
                                        // Clean up ID to readable name
                                        var name = System.Text.RegularExpressions.Regex.Replace(eraName, @"(\d+)$", "");
                                        name = System.Text.RegularExpressions.Regex.Replace(name, @"(?<=[a-z])(?=[A-Z])", " ");

                                        switch (epoch.State)
                                        {
                                            case EpochState.Revealed:
                                                revealedCount++;
                                                break;
                                            case EpochState.Obtained:
                                            case EpochState.ObtainedNoSlot:
                                                obtainedCount++;
                                                break;
                                            case EpochState.NotObtained:
                                                lockedCount++;
                                                break;
                                            case EpochState.NoSlot:
                                                noSlotCount++;
                                                break;
                                        }

                                        epochList.Add(new Dictionary<string, object?>
                                        {
                                            ["id"] = eraName,
                                            ["name"] = name,
                                            ["state"] = state,
                                            ["obtained"] = epoch.ObtainDate
                                        });
                                    }

                                    result["epochs"] = epochList;
                                    result["total_slots"] = epochList.Count;
                                    result["completed_count"] = revealedCount;
                                    result["revealed_count"] = revealedCount;
                                    result["obtained_unrevealed_count"] = obtainedCount;
                                    result["locked_count"] = lockedCount;
                                    result["no_slot_count"] = noSlotCount;
                                }
                            }
                            catch { }
                        }
                        else if (compendiumSubmenu != null && IsNodeVisible(compendiumSubmenu))
                        {
                            result["menu_screen"] = "compendium";
                            result["message"] = "Compendium screen.";
                        }
                        else if (settingsScreen != null && IsNodeVisible(settingsScreen))
                        {
                            result["menu_screen"] = "settings";
                            result["message"] = "Settings screen.";
                        }
                        else
                        {
                            var profileScreen = FindFirst<NProfileScreen>(tree.Root);
                            if (profileScreen != null && IsNodeVisible(profileScreen))
                            {
                                result["menu_screen"] = "profile_select";
                                result["message"] = "Profile select screen.";
                                result["current_profile_id"] = SaveManager.Instance?.CurrentProfileId;

                                var options = new List<Dictionary<string, object?>>();
                                var buttons = GetInstanceFieldValue(profileScreen, "_profileButtons") as System.Collections.IEnumerable;
                                if (buttons != null)
                                {
                                    foreach (var btn in buttons)
                                    {
                                        var btnId = GetInstanceFieldValue(btn, "_profileId");
                                        if (btnId is int id)
                                        {
                                            var enabled = btn.GetType().GetProperty("IsEnabled")?.GetValue(btn) as bool?;
                                            options.Add(new Dictionary<string, object?>
                                            {
                                                ["name"] = $"profile_{id}",
                                                ["enabled"] = enabled ?? true
                                            });
                                        }
                                    }
                                }

                                var backBtn = GetInstanceFieldValue(profileScreen, "_backButton")
                                    ?? FindFirst<NBackButton>(profileScreen);
                                if (backBtn is NClickableControl backClickable && IsNodeVisible(backClickable))
                                {
                                    options.Add(new Dictionary<string, object?>
                                    {
                                        ["name"] = "back",
                                        ["enabled"] = backClickable.IsEnabled
                                    });
                                }

                                if (options.Count > 0)
                                    result["options"] = options;
                            }
                        }
                        if (!result.ContainsKey("menu_screen"))
                        {
                            result["menu_screen"] = "main";
                            result["message"] = "Main menu.";

                        var mainMenu = FindFirst<NMainMenu>(tree.Root);
                        if (mainMenu != null)
                        {
                            var options = new List<string>();
                            var blockedOptions = new List<Dictionary<string, object?>>();
                            var fields = new[] { "_continueButton", "_abandonRunButton", "_singleplayerButton", "_multiplayerButton", "_compendiumButton", "_timelineButton", "_settingsButton", "_quitButton" };
                            var labels = new[] { "continue", "abandon_run", "singleplayer", "multiplayer", "compendium", "timeline", "settings", "quit" };
                            var unrevealedEpochs = GetProgressEpochIdsByState("Obtained", "ObtainedNoSlot");
                            for (int i = 0; i < fields.Length; i++)
                            {
                                try
                                {
                                    var btn = GetInstanceFieldValue(mainMenu, fields[i]);
                                    if (btn is NClickableControl clickable &&
                                        clickable.IsEnabled &&
                                        clickable.Visible &&
                                        clickable.IsVisibleInTree())
                                    {
                                        if (labels[i] == "timeline" && unrevealedEpochs.Count > 0)
                                        {
                                            blockedOptions.Add(new Dictionary<string, object?>
                                            {
                                                ["name"] = "timeline",
                                                ["enabled"] = false,
                                                ["reason"] = "manual_epoch_reveal_required",
                                                ["pending_epoch_ids"] = unrevealedEpochs
                                            });
                                            continue;
                                        }

                                        options.Add(labels[i]);
                                    }
                                }
                                catch { }
                            }
                            if (options.Count > 0)
                                result["options"] = options;
                            if (blockedOptions.Count > 0)
                                result["blocked_options"] = blockedOptions;
                        }
                        }
                    }
                }
            }
            } // close if (!result.ContainsKey("menu_screen"))
            else
            {
                result["message"] = "No run in progress.";
            }

            return result;
        }

        var runState = RunManager.Instance.DebugOnlyGetState();
        if (runState == null)
        {
            if (tree?.Root != null)
            {
                var activeCharSelect = FindFirst<NCharacterSelectScreen>(tree.Root);
                if (activeCharSelect != null && IsNodeVisible(activeCharSelect))
                {
                    AddCharacterSelectMenuState(result, activeCharSelect);
                    return result;
                }
            }

            result["state_type"] = "unknown";
            return result;
        }

        // Overlays can appear on top of any room (events, rest sites, combat).
        // Rewards/card-reward overlays defer to the map - they may linger on the
        // overlay stack while the map opens after the player clicks proceed.
        var topOverlay = NOverlayStack.Instance?.Peek();
        var currentRoom = runState.CurrentRoom;
        bool mapIsOpen = IsMapScreenOpenOrVisible();
        if (topOverlay is NCardGridSelectionScreen cardSelectScreen)
        {
            result["state_type"] = "card_select";
            result["card_select"] = BuildCardSelectState(cardSelectScreen, runState);
        }
        else if (topOverlay is NChooseACardSelectionScreen chooseCardScreen)
        {
            result["state_type"] = "card_select";
            result["card_select"] = BuildChooseCardState(chooseCardScreen, runState);
        }
        else if (topOverlay is NChooseABundleSelectionScreen bundleScreen)
        {
            result["state_type"] = "bundle_select";
            result["bundle_select"] = BuildBundleSelectState(bundleScreen, runState);
        }
        else if (topOverlay is NChooseARelicSelection relicSelectScreen)
        {
            result["state_type"] = "relic_select";
            result["relic_select"] = BuildRelicSelectState(relicSelectScreen, runState);
        }
        else if (topOverlay is NCrystalSphereScreen crystalSphereScreen
                 && (!mapIsOpen || CrystalSphereIsOutstanding(crystalSphereScreen)))
        {
            // Mirror the NRewardsScreen guard below: the Crystal Sphere overlay
            // lingers on the stack after proceed is clicked (only ClearScreens
            // on the next room transition pops it). Once the map opens on top,
            // report "map" so state matches the screen the player can interact
            // with. See issue #73.
            //
            // ...but only once it HAS been answered. `CrystalSphere.UncoverFuture`
            // awaits `PlayMinigame()` before `SetEventFinished`, so a sphere still
            // being played blocks its event room, and masking it reported an
            // un-travellable map with nothing on it - the same deadlock Brain
            // Leech's card reward and Tiny Mailbox's potions produced.
            result["state_type"] = "crystal_sphere";
            result["crystal_sphere"] = BuildCrystalSphereState(crystalSphereScreen, runState);
        }
        else if (topOverlay is NCardRewardSelectionScreen cardRewardScreen
                 && (!mapIsOpen || CardRewardIsOutstanding(cardRewardScreen)))
        {
            // The map deference here is only correct for a card reward that has
            // already been answered - it lingers on the overlay stack while the
            // map opens underneath. A pick the run is still WAITING on must win
            // over the map, exactly as `RewardsSetIsOutstanding` makes it for a
            // rewards set: Brain Leech's RIP awaits `RewardsCmd.OfferCustom`
            // before `SetEventFinished`, so masking this screen reported an
            // un-travellable "map" (`travel_enabled: false`, no `next_options`,
            // because the room is unfinished) with nothing a client could act
            // on. Observed live at act 1 floor 14: `[STALL] map unchanged` with
            // "No map options" for the rest of the run.
            result["state_type"] = "card_reward";
            result["card_reward"] = BuildCardRewardState(cardRewardScreen);
        }
        else if (topOverlay is NRewardsScreen rewardsScreen
                 && (!mapIsOpen || RewardsSetIsOutstanding(rewardsScreen)))
        {
            // The map deference above is only correct for a rewards screen that
            // has already been answered - it lingers on the stack while the map
            // opens underneath. A set the run is still WAITING on must win over
            // the map: Tiny Mailbox offers two potions from inside the rest-site
            // heal (RewardsCmd.OfferCustom), and that heal is awaited before the
            // chosen option leaves the room's option list, so masking the
            // overlay reported "rest_site" with its (still enabled) options and
            // nothing a client could act on - the run cannot proceed until the
            // potions are taken or skipped, so nothing ever changed again.
            result["state_type"] = "rewards";
            result["rewards"] = BuildRewardsState(rewardsScreen, runState);
        }
        else if (topOverlay is NGameOverScreen gameOverScreen)
        {
            result["state_type"] = "game_over";
            result["game_over"] = new Dictionary<string, object?>
            {
                ["message"] = "Run ended.",
                ["options"] = new List<string> { "main_menu" }
            };
        }
        else if (topOverlay is IOverlayScreen
                 && topOverlay is not NRewardsScreen
                 && topOverlay is not NCardRewardSelectionScreen
                 && topOverlay is not NCrystalSphereScreen)
        {
            // Catch-all for unhandled overlays - prevents soft-locks.
            // Overlays that linger on the stack while the map takes over
            // (rewards, card reward, Crystal Sphere) are excluded so the
            // fallback below reports "map" once mapIsOpen is true.
            result["state_type"] = "overlay";
            result["overlay"] = new Dictionary<string, object?>
            {
                ["screen_type"] = topOverlay.GetType().Name,
                ["message"] = $"An overlay ({topOverlay.GetType().Name}) is active. It may require manual interaction in-game."
            };
        }
        else if (currentRoom is RestSiteRoom pendingRest
                 && pendingRest.Options != null
                 && pendingRest.Options.Any(o => o.IsEnabled))
        {
            // Priority over the map fallback below: after choose_map_node travels
            // onto a rest-site node, the game updates the map model but the map
            // SCREEN can linger visible for a while, so IsMapScreenOpenOrVisible()
            // stays true and we'd otherwise report "map" while the rest room is
            // actually loaded underneath (NRestSiteRoom.Instance != null). That
            // makes the bot travel straight past the rest into the boss. An
            // unfinished rest site (still has an enabled option) is reported as
            // rest_site regardless of the lingering map. Once the rest is used the
            // options disable and we fall through to "map" so the next node can be
            // chosen. See handle_rest_site / handle_map in the bot.
            result["state_type"] = "rest_site";
            result["rest_site"] = BuildRestSiteState(pendingRest, runState);
        }
        else if (currentRoom is EventRoom pendingEvent
                 && pendingEvent.CanonicalEvent is not FakeMerchant
                 && EventHasPendingAction())
        {
            // Same lingering-map masking as the rest branch above: after travelling
            // onto an "Unknown"/event node the map screen stays visible while the
            // event room loads underneath (NEventRoom.Instance != null), so the
            // mapIsOpen fallback would report "map" and the bot would travel past
            // the event. Report "event" while the event still has an actionable
            // choice or live dialogue; once it resolves (no pending action) we fall
            // through to "map" so the next node can be chosen (no deadlock).
            result["state_type"] = "event";
            result["event"] = BuildEventState(pendingEvent, runState);
        }
        else if (currentRoom is TreasureRoom pendingTreasure
                 && TreasureHasPendingAction())
        {
            // Same lingering-map masking as the rest/event branches above: after
            // travelling onto a treasure node the map stays visible while the
            // treasure room loads underneath, so the mapIsOpen fallback would
            // report "map" and the bot would skip the chest. Report "treasure"
            // while there is a chest still to open or a relic still to pick; once
            // the room is finished (nothing pending) we fall through to "map".
            result["state_type"] = "treasure";
            result["treasure"] = BuildTreasureState(pendingTreasure, runState);
        }
        else if (currentRoom is MerchantRoom pendingShop
                 && NMerchantRoom.Instance != null
                 && (!IsMapScreenDeliberatelyOpen() || IsRunTransitionInFlight()))
        {
            // Same lingering-map masking as the rest/event/treasure branches: after
            // travelling onto a shop node the map SCREEN stays visible while the
            // merchant room loads underneath, so a mapIsOpen fallback would report
            // "map" and the bot would skip the shop entirely.
            //
            // Outside that the mask still has to come off, because the singleton
            // is not a finished signal: NMerchantRoom.Instance is NRun's current
            // room scene, and proceeding out only calls NMapScreen.Open() — the
            // scene is replaced when the NEXT room is entered, which cannot happen
            // until we travel. Meanwhile ActiveScreenContext hands the map the
            // focus, so NMerchantRoom.OnActiveScreenUpdated disables the
            // ProceedButton and NMerchantInventory.OnActiveScreenUpdated disables
            // its BackButton: the whole merchant UI is inert and "proceed" can only
            // ever answer "No proceed button available or enabled". A bot that
            // trusted the mask sat there posting it forever.
            //
            // The signal for that is the map being DELIBERATELY open, not merely
            // on screen. IsMapScreenOpenOrVisible() also answers true through
            // Close()'s animate-out, which is exactly the arrival window — so
            // gating on it unmasked the shop about 0.75s after arriving, as soon as
            // IsRunTransitionInFlight() went false, and every merchant reported
            // "map" for the rest of the visit. Measured over a full seeded run:
            // three shops entered, "shop" reported for 0.75s each, three
            // "[MAP] room never opened after travel" guard releases, 783 gold
            // unspent at death. NMerchantRoom._Ready only calls SetTravelEnabled;
            // the one merchant path to NMapScreen.Open() is HideScreen on the
            // ProceedButton, so IsOpen means the shop is done and nothing else.
            result["state_type"] = "shop";
            var shopState = BuildShopState(pendingShop, runState);
            // Still exported for a client that wants to leave by travelling rather
            // than by proceeding — the map's next nodes stay travelable from a
            // merchant node whether or not the map screen is up.
            shopState["next_options"] = BuildMapNextOptions();
            result["shop"] = shopState;
        }
        else if (currentRoom is CombatRoom loadingCombat
                 && !CombatManager.Instance.IsInProgress
                 && (CombatManager.Instance.IsStarting
                     || IsMapTravelInFlight()
                     || IsRunTransitionInFlight()))
        {
            // Last of the lingering-map guards, and the one whose absence was a
            // real soft-lock. The combat room is entered but CombatManager has
            // not flipped IsInProgress yet (asset preload, deck shuffle,
            // spawn-ins, the combat-start banner). Without this branch a state
            // read landing in that window either:
            //   * hits the mapIsOpen fallback below and reports "map" - the map
            //     SCREEN is still visible during the transition - so a client
            //     travels a SECOND time, on top of the travel that is still
            //     resolving, which wedges the run; or
            //   * hits the CombatRoom branch below and is labelled "Combat
            //     ended. Waiting for rewards...", the exact opposite of what is
            //     happening, with no "battle" for the client to act on.
            // The three signals overlap deliberately and leave no gap.
            // EnterRoomInternal pushes the combat room onto the room stack
            // BEFORE awaiting its Enter, so from that moment the room is current
            // while SetUpCombat (and therefore IsStarting) is still several
            // awaits away, behind the combat asset preload - that is the window
            // an event "Fight" option lands in, where neither IsStarting nor the
            // map's IsTraveling is set and only the run-transition handle is.
            // It flips to a real battle in about a second, so clients only ever
            // have to wait.
            result["state_type"] = loadingCombat.RoomType.ToString().ToLower();
            result["combat_starting"] = true;
            result["message"] = "Combat is starting. Wait for the battle state; do not send actions yet.";
        }
        else if (mapIsOpen)
        {
            result["state_type"] = "map";
            result["map"] = BuildMapState(runState);
            AddBlockedMapDiagnostics(result, currentRoom, topOverlay);
        }
        else if (currentRoom is CombatRoom combatRoom)
        {
            if (CombatManager.Instance.IsInProgress)
            {
                // Check for in-combat hand card selection (e.g., "Select a card to exhaust")
                var playerHand = NPlayerHand.Instance;
                if (playerHand != null && playerHand.IsInCardSelection)
                {
                    result["state_type"] = "hand_select";
                    result["hand_select"] = BuildHandSelectState(playerHand, runState);
                    result["battle"] = BuildBattleState(runState, combatRoom);
                }
                else
                {
                    result["state_type"] = combatRoom.RoomType.ToString().ToLower(); // monster, elite, boss
                    result["battle"] = BuildBattleState(runState, combatRoom);
                }
            }
            else
            {
                // After combat ends - reward/card overlays are caught by top-level checks above.
                // Only handle map and the brief transition before rewards appear.
                if (IsMapScreenOpenOrVisible())
                {
                    result["state_type"] = "map";
                    result["map"] = BuildMapState(runState);
                }
                else
                {
                    result["state_type"] = combatRoom.RoomType.ToString().ToLower();
                    result["message"] = "Combat ended. Waiting for rewards...";
                }
            }
        }
        else if (currentRoom is EventRoom eventRoom)
        {
            if (IsMapScreenOpenOrVisible())
            {
                result["state_type"] = "map";
                result["map"] = BuildMapState(runState);
            }
            else if (eventRoom.CanonicalEvent is FakeMerchant)
            {
                result["state_type"] = "fake_merchant";
                result["fake_merchant"] = BuildFakeMerchantState(eventRoom, runState);
            }
            else
            {
                result["state_type"] = "event";
                result["event"] = BuildEventState(eventRoom, runState);
            }
        }
        else if (currentRoom is MapRoom)
        {
            result["state_type"] = "map";
            result["map"] = BuildMapState(runState);
        }
        else if (currentRoom is MerchantRoom merchantRoom)
        {
            if (IsMapScreenOpenOrVisible())
            {
                result["state_type"] = "map";
                result["map"] = BuildMapState(runState);
            }
            else
            {
                result["state_type"] = "shop";
                result["shop"] = BuildShopState(merchantRoom, runState);
            }
        }
        else if (currentRoom is RestSiteRoom restSiteRoom)
        {
            if (IsMapScreenOpenOrVisible())
            {
                result["state_type"] = "map";
                result["map"] = BuildMapState(runState);
            }
            else
            {
                result["state_type"] = "rest_site";
                result["rest_site"] = BuildRestSiteState(restSiteRoom, runState);
            }
        }
        else if (currentRoom is TreasureRoom treasureRoom)
        {
            if (IsMapScreenOpenOrVisible())
            {
                result["state_type"] = "map";
                result["map"] = BuildMapState(runState);
            }
            else
            {
                result["state_type"] = "treasure";
                result["treasure"] = BuildTreasureState(treasureRoom, runState);
            }
        }
        else if (currentRoom == null && tree?.Root != null)
        {
            var activeCharSelect = FindFirst<NCharacterSelectScreen>(tree.Root);
            if (activeCharSelect != null && IsNodeVisible(activeCharSelect))
            {
                AddCharacterSelectMenuState(result, activeCharSelect);
            }
            else
            {
                result["state_type"] = "unknown";
                result["room_type"] = currentRoom?.GetType().Name;
            }
        }
        else
        {
            result["state_type"] = "unknown";
            result["room_type"] = currentRoom?.GetType().Name;
        }

        // Overlay-first detection must not hide the combat snapshot. The Rust
        // planner needs the enemies, turn, history, and RNG streams both for a
        // fresh selection search and to validate reuse of the subtree that
        // opened the overlay.
        if (currentRoom is CombatRoom overlayCombat
            && CombatManager.Instance.IsInProgress
            && result.TryGetValue("state_type", out var overlayStateType)
            && overlayStateType is string overlayType
            && overlayType is "card_select" or "bundle_select")
        {
            result["battle"] = BuildBattleState(runState, overlayCombat);
        }

        // Common run info
        var runInfo = new Dictionary<string, object?>
        {
            ["act"] = runState.CurrentActIndex + 1,
            ["floor"] = runState.TotalFloor,
            ["ascension"] = runState.AscensionLevel
        };
        // Run RNG streams on every screen, not just in combat: map layout, "?"
        // node contents and the encounter order are all rolled outside a battle.
        // See McpMod.RngStreams.cs. battle.rng_streams carries the same block.
        var runRng = BuildRngStreams(runState);
        if (runRng != null)
            runInfo["rng"] = runRng;
        // Events already seen this run. RoomSet.EnsureNextEventIsValid skips
        // past these when serving the next event, so a client replaying the
        // event queue needs them to name the same event the game will.
        runInfo["visited_event_ids"] = runState.VisitedEventIds.Select(id => id.Entry).ToList();
        result["run"] = runInfo;

        // The act's pre-rolled room queues. These decide which fight and which
        // event sit behind each map node, and they are pure run state, so they
        // ride along on every screen rather than only on the map.
        var actInfo = BuildActState(runState);
        if (actInfo != null)
            result["act"] = actInfo;

        // Completed runs on this profile. UnknownMapPointOdds.Roll forces the
        // first three "?" rooms on a brand-new profile, so a client predicting
        // them has to know whether that override is active.
        try
        {
            result["profile"] = new Dictionary<string, object?>
            {
                ["number_of_runs"] = SaveManager.Instance.Progress.NumberOfRuns,
                ["first_run_ironclad_present"] = HasFirstRunIronclad(runState)
            };
        }
        catch { }

        // Always include full player data (relics, potions, deck, etc.) on every screen
        var _player = LocalContext.GetMe(runState);
        if (_player != null)
        {
            result["player"] = BuildPlayerState(_player);
        }

        return result;
    }

    /// <summary>Describe one character-select button, or null when it carries no
    /// visible character. Shared by the standard character select and the custom
    /// run screen, which build their button rows from the same scene.</summary>
    private static Dictionary<string, object?>? BuildCharacterButtonEntry(NCharacterSelectButton btn)
    {
        try
        {
            if (btn.Character is not { } cm || !IsNodeVisible(btn))
                return null;

            var charData = new Dictionary<string, object?>
            {
                ["name"] = SafeGetText(() => cm.Title),
                ["id"] = cm.Id.Entry,
                ["locked"] = btn.IsLocked,
                ["hp"] = cm.StartingHp,
                ["gold"] = cm.StartingGold,
                ["energy"] = cm.MaxEnergy,
                ["description"] = SafeGetText(() => cm.CardsModifierDescription),
            };

            var startRelics = new List<Dictionary<string, object?>>();
            foreach (var relic in cm.StartingRelics)
            {
                startRelics.Add(new Dictionary<string, object?>
                {
                    ["name"] = SafeGetText(() => relic.Title),
                    ["description"] = SafeGetText(() => relic.DynamicDescription)
                });
            }
            if (startRelics.Count > 0)
                charData["starting_relics"] = startRelics;

            var deckCards = new List<string>();
            foreach (var card in cm.StartingDeck)
                deckCards.Add(SafeGetText(() => card.Title) ?? "?");
            if (deckCards.Count > 0)
                charData["starting_deck"] = deckCards;

            try
            {
                var allCards = cm.CardPool?.AllCards;
                if (allCards != null)
                    charData["total_cards"] = System.Linq.Enumerable.Count(allCards);
            }
            catch { }

            try
            {
                var allRelics = cm.RelicPool?.AllRelics;
                if (allRelics != null)
                    charData["total_relics"] = System.Linq.Enumerable.Count(allRelics);
            }
            catch { }

            try
            {
                var allPotions = cm.PotionPool?.AllPotions;
                if (allPotions != null)
                    charData["total_potions"] = System.Linq.Enumerable.Count(allPotions);
            }
            catch { }

            return charData;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Custom run setup screen (NCustomRunScreen).
    ///
    /// Distinct from `character_select`: it owns the seed field, the modifier
    /// tickboxes and its own character buttons, and its confirm control is
    /// `_confirmButton` rather than `_embarkButton`. Standard singleplayer cannot
    /// take a seed at all (its screen has no lobby), so this is the only screen
    /// through which a seeded run can be started.</summary>
    private static void AddCustomRunMenuState(
        Dictionary<string, object?> result,
        NCustomRunScreen customRun)
    {
        result["state_type"] = "menu";
        result["menu_screen"] = "custom_run";
        result["message"] = "Custom run setup. Select a character, then 'embark' (pass 'seed' to fix the run).";

        var characters = new List<Dictionary<string, object?>>();
        var options = new List<Dictionary<string, object?>>();
        foreach (var btn in FindAll<NCharacterSelectButton>(customRun))
        {
            var charData = BuildCharacterButtonEntry(btn);
            if (charData == null)
                continue;
            options.Add(new Dictionary<string, object?>
            {
                ["name"] = charData["id"],
                ["enabled"] = !(bool)(charData["locked"] ?? false)
            });
            characters.Add(charData);
        }
        if (characters.Count > 0)
            result["characters"] = characters;

        // OnSubmenuOpened auto-selects the first button, so a selection always
        // exists — but it is only committed to the lobby through SelectCharacter,
        // which is what embark reads. Report the lobby's view.
        try
        {
            if (GetInstanceFieldValue(customRun, "_selectedButton") is NCharacterSelectButton selectedBtn &&
                selectedBtn.Character is { } selectedCharacter)
            {
                result["selected_character"] = selectedCharacter.Id.Entry;
            }
        }
        catch { }
        result["selection_busy"] = IsCharacterSelectionBusy();

        var lobby = customRun.Lobby;
        try
        {
            if (lobby != null)
            {
                result["seed"] = lobby.Seed;
                result["ascension"] = lobby.Ascension;
                result["max_ascension"] = lobby.MaxAscension;
                result["modifiers"] = lobby.Modifiers.Select(m => m.Id.ToString()).ToList();
                if (lobby.NetService != null && lobby.NetService.Type.IsMultiplayer())
                    result["lobby"] = BuildStartRunLobbyState(lobby);
            }
        }
        catch { }

        // The seed the game will actually use is Lobby.Seed; the text field is
        // reported too because a hand-typed seed reaches the lobby only through
        // the field's changed signal.
        try
        {
            if (GetInstanceFieldValue(customRun, "_seedInput") is LineEdit seedInput)
                result["seed_input"] = seedInput.Text;
        }
        catch { }

        foreach (var (fieldName, label) in new[]
                 {
                     ("_confirmButton", "confirm"),
                     ("_confirmButton", "embark"),
                     ("_backButton", "back"),
                     ("_unreadyButton", "unready")
                 })
        {
            if (GetInstanceFieldValue(customRun, fieldName) is NClickableControl clickable &&
                IsNodeVisible(clickable))
            {
                options.Add(new Dictionary<string, object?>
                {
                    ["name"] = label,
                    ["enabled"] = clickable.IsEnabled
                });
            }
        }

        if (options.Count > 0)
            result["options"] = options;
    }

    private static void AddCharacterSelectMenuState(
        Dictionary<string, object?> result,
        NCharacterSelectScreen charSelect)
    {
        result["state_type"] = "menu";
        result["menu_screen"] = "character_select";
        result["message"] = "Select a character.";

        var buttons = FindAll<NCharacterSelectButton>(charSelect);
        var characters = new List<Dictionary<string, object?>>();
        var options = new List<Dictionary<string, object?>>();
        foreach (var btn in buttons)
        {
            var charData = BuildCharacterButtonEntry(btn);
            if (charData == null)
                continue;
            options.Add(new Dictionary<string, object?>
            {
                ["name"] = charData["id"],
                ["enabled"] = !(bool)(charData["locked"] ?? false)
            });
            characters.Add(charData);
        }
        if (characters.Count > 0)
            result["characters"] = characters;

        // Which character the lobby will actually embark with, and whether the
        // pending-unlock animation may still overwrite selections. Lets clients
        // verify their pick committed before confirming (see the matching guard
        // in the menu_select character handler).
        try
        {
            if (GetInstanceFieldValue(charSelect, "_selectedButton") is NCharacterSelectButton selectedBtn &&
                selectedBtn.Character is { } selectedCharacter)
            {
                result["selected_character"] = selectedCharacter.Id.Entry;
            }
        }
        catch { }
        result["selection_busy"] = IsCharacterSelectionBusy();

        // Ascension picker state (SP: panel becomes visible once the selected
        // character has any ascension unlocked; max is per-character).
        try
        {
            if (GetInstanceFieldValue(charSelect, "_ascensionPanel") is NAscensionPanel ascPanel)
            {
                result["ascension"] = ascPanel.Ascension;
                if (GetInstanceFieldValue(ascPanel, "_maxAscension") is int maxAscension)
                    result["max_ascension"] = maxAscension;
            }
        }
        catch { }

        var embarkBtn = GetInstanceFieldValue(charSelect, "_embarkButton");
        if (embarkBtn is NClickableControl embarkClickable && IsNodeVisible(embarkClickable))
        {
            options.Add(new Dictionary<string, object?>
            {
                ["name"] = "confirm",
                ["enabled"] = embarkClickable.IsEnabled
            });
            options.Add(new Dictionary<string, object?>
            {
                ["name"] = "embark",
                ["enabled"] = embarkClickable.IsEnabled
            });
        }

        // _backButton and _unreadyButton are surfaced as distinct options so MP callers
        // can distinguish "leave the lobby" from "retract my ready vote". In SP, only
        // _backButton ever becomes enabled. See NCharacterSelectScreen.OnEmbarkPressed /
        // OnUnreadyPressed for the toggle logic.
        var backBtn = GetInstanceFieldValue(charSelect, "_backButton");
        if (backBtn is NClickableControl backClickable && IsNodeVisible(backClickable))
        {
            options.Add(new Dictionary<string, object?>
            {
                ["name"] = "back",
                ["enabled"] = backClickable.IsEnabled
            });
        }

        // MP lobby block — surfaces roster / ready state / ascension when this character
        // select is part of a host or client lobby. SP runs leave the field absent.
        bool isMpCharSelect = false;
        try
        {
            var lobby = charSelect.Lobby;
            if (lobby != null && lobby.NetService != null && lobby.NetService.Type.IsMultiplayer())
            {
                isMpCharSelect = true;
                result["lobby"] = BuildStartRunLobbyState(lobby);
            }
        }
        catch { }

        // _unreadyButton is part of the scene in SP too but never becomes enabled there.
        // Only surface it as an option in MP, where it has a real role.
        if (isMpCharSelect)
        {
            var unreadyBtn = GetInstanceFieldValue(charSelect, "_unreadyButton");
            if (unreadyBtn is NClickableControl unreadyClickable && IsNodeVisible(unreadyClickable))
            {
                options.Add(new Dictionary<string, object?>
                {
                    ["name"] = "unready",
                    ["enabled"] = unreadyClickable.IsEnabled
                });
            }
        }

        if (options.Count > 0)
            result["options"] = options;
    }

    private static Dictionary<string, object?> BuildStartRunLobbyState(StartRunLobby lobby)
    {
        // v0.111 renamed the roster's element type (LobbyPlayer ->
        // StartRunLobbyPlayer) and dropped the public MaxPlayers. Naming either
        // one directly would bake a typeref/memberref this DLL cannot resolve on
        // the main branch — and the rename is worse than a failed call, because
        // the lambdas over the roster put the element type on a compiler-
        // generated closure, which fails the whole assembly's type enumeration
        // and takes the entire mod down at load. Both are read reflectively; the
        // roster's own field names survived the rename.
        var roster = GetStartRunLobbyPlayers(lobby);

        var lobbyState = new Dictionary<string, object?>
        {
            ["type"] = lobby.NetService.Type switch
            {
                NetGameType.Host => "host",
                NetGameType.Client => "client",
                NetGameType.Singleplayer => "singleplayer",
                _ => lobby.NetService.Type.ToString().ToLowerInvariant()
            },
            ["game_mode"] = lobby.GameMode.ToString().ToLowerInvariant(),
            ["max_players"] = GetStartRunLobbyMaxPlayers(lobby),
            ["ascension"] = lobby.Ascension,
            ["max_ascension"] = lobby.MaxAscension,
            ["all_ready"] = roster.Count > 0 && roster.All(p => p.IsReady),
            ["is_about_to_begin"] = SafeIsAboutToBeginGame(lobby)
        };

        var local = GetStartRunLobbyLocalPlayer(lobby, roster);

        // is_local_ready === local player has hit Embark in MP and is now waiting.
        // Mirrors NCharacterSelectScreen._readyAndWaitingContainer.Visible.
        if (local != null)
        {
            lobbyState["is_local_ready"] = local.IsReady;
            lobbyState["local_player_id"] = local.Id.ToString();
        }

        var players = new List<Dictionary<string, object?>>();
        ulong localId = local?.Id ?? 0;
        ulong hostId = lobby.NetService.Type == NetGameType.Host ? localId : 0;

        foreach (var p in roster)
        {
            var entry = new Dictionary<string, object?>
            {
                ["id"] = p.Id.ToString(),
                ["slot_id"] = p.SlotId,
                ["is_local"] = p.Id == localId,
                // We can only positively identify the host as "us" when we ARE the host;
                // a client doesn't know which remote id is the host without inspecting
                // the net service. Keep it simple and only flag is_host=true for self
                // when hosting — clients can infer host-ness by player_id when needed.
                ["is_host"] = p.Id == hostId && hostId != 0,
                ["character"] = SafeGetText(() => p.Character?.Title)
                                ?? p.Character?.Id.Entry,
                ["character_id"] = p.Character?.Id.Entry,
                ["is_ready"] = p.IsReady,
                ["platform_name"] = SafeGetPlayerName(lobby.NetService.Platform, p.Id)
            };
            players.Add(entry);
        }
        lobbyState["players"] = players;
        lobbyState["player_count"] = players.Count;

        if (!string.IsNullOrEmpty(lobby.Seed))
            lobbyState["seed"] = lobby.Seed;

        return lobbyState;
    }

    /// <summary>
    /// One character-select lobby seat, read out of whichever struct this game
    /// build uses for the roster.
    /// </summary>
    private sealed class StartRunLobbySeat
    {
        internal ulong Id;
        internal int SlotId;
        internal bool IsReady;
        internal CharacterModel? Character;
    }

    /// <summary>
    /// The character-select lobby roster, in slot order as the game holds it.
    /// </summary>
    private static List<StartRunLobbySeat> GetStartRunLobbyPlayers(StartRunLobby lobby)
    {
        var seats = new List<StartRunLobbySeat>();
        if (SafeGet(() => GetInstanceMemberValue(lobby, "Players")) is not IEnumerable players)
            return seats;

        foreach (var player in players)
        {
            if (player == null)
                continue;
            var seat = ReadStartRunLobbySeat(player);
            if (seat != null)
                seats.Add(seat);
        }
        return seats;
    }

    /// <summary>
    /// The local player's seat. `LocalPlayer` returns the roster struct itself,
    /// so it is read the same reflective way; a build that ever stops exposing
    /// it falls back to matching the roster against our own net id.
    /// </summary>
    private static StartRunLobbySeat? GetStartRunLobbyLocalPlayer(StartRunLobby lobby, List<StartRunLobbySeat> roster)
    {
        var local = SafeGet(() => GetInstanceMemberValue(lobby, "LocalPlayer"));
        if (local != null)
        {
            var seat = ReadStartRunLobbySeat(local);
            // A struct roster returns default(T) rather than null for a missing
            // seat, which reads as id 0 — not a real player.
            if (seat != null && seat.Id != 0)
                return seat;
        }

        ulong netId;
        try { netId = lobby.NetService.NetId; }
        catch { return null; }
        return roster.Find(p => p.Id == netId);
    }

    private static StartRunLobbySeat? ReadStartRunLobbySeat(object player)
    {
        var id = SafeGet(() => GetInstanceMemberValue(player, "id"));
        if (id == null)
            return null;

        var seat = new StartRunLobbySeat
        {
            Character = SafeGet(() => GetInstanceMemberValue(player, "character")) as CharacterModel,
            IsReady = SafeGet(() => GetInstanceMemberValue(player, "isReady")) as bool? ?? false,
            SlotId = SafeGet(() => GetInstanceMemberValue(player, "slotId")) as int? ?? -1,
        };
        try { seat.Id = Convert.ToUInt64(id); }
        catch { return null; }
        return seat;
    }

    /// <summary>
    /// The lobby's player cap. v0.111 demoted the public MaxPlayers property to
    /// the private field the constructor stores, so the field is read too — the
    /// number is just as knowable there, and nothing downstream should lose a
    /// value over where the game happens to keep it. Null only if a future build
    /// renames both, which drops the key rather than reporting a made-up cap.
    /// </summary>
    private static int? GetStartRunLobbyMaxPlayers(StartRunLobby lobby)
    {
        var value = SafeGet(() => GetInstanceMemberValue(lobby, "MaxPlayers"))
                    ?? SafeGet(() => GetInstanceMemberValue(lobby, "_maxPlayers"));
        if (value == null)
            return null;
        try { return Convert.ToInt32(value); }
        catch { return null; }
    }

    private static bool SafeIsAboutToBeginGame(StartRunLobby lobby)
    {
        try { return lobby.IsAboutToBeginGame(); }
        catch { return false; }
    }

    private static string? SafeGetPlayerName(PlatformType platform, ulong playerId)
    {
        try { return PlatformUtil.GetPlayerName(platform, playerId); }
        catch { return null; }
    }

    private static void AddMultiplayerJoinMenuState(
        Dictionary<string, object?> result,
        NJoinFriendScreen joinScreen)
    {
        result["state_type"] = "menu";
        result["menu_screen"] = "multiplayer_join";

        // FastMP: when Steam isn't initialized OR --fastmp is set, OnSubmenuOpened auto-
        // joins localhost:33771 instead of presenting friends. This is a debug/local-dev
        // path. We surface it so callers don't try to hit "refresh" expecting a list.
        bool fastMp = !SteamInitializer.Initialized || CommandLineHelper.HasArg("fastmp");
        result["fast_mp"] = fastMp;

        var loadingFriends = GetInstanceFieldValue(joinScreen, "_loadingFriendsIndicator") as Control;
        var loadingOverlay = GetInstanceFieldValue(joinScreen, "_loadingOverlay") as Control;
        bool loading = (loadingFriends != null && loadingFriends.Visible)
                       || (loadingOverlay != null && loadingOverlay.Visible);
        result["loading"] = loading;

        var noFriendsLabel = GetInstanceFieldValue(joinScreen, "_noFriendsLabel") as Control;
        bool noFriends = noFriendsLabel != null && noFriendsLabel.Visible;
        result["no_friends"] = noFriends;

        var friends = new List<Dictionary<string, object?>>();
        var options = new List<Dictionary<string, object?>>();

        var buttonContainer = GetInstanceFieldValue(joinScreen, "_buttonContainer") as Control;
        if (buttonContainer != null)
        {
            int index = 0;
            foreach (var child in buttonContainer.GetChildren())
            {
                if (child is NJoinFriendButton friendBtn)
                {
                    string? name = null;
                    try { name = PlatformUtil.GetPlayerName(PlatformUtil.PrimaryPlatform, friendBtn.PlayerId); }
                    catch { }

                    friends.Add(new Dictionary<string, object?>
                    {
                        ["index"] = index,
                        ["name"] = name,
                        ["player_id"] = friendBtn.PlayerId.ToString(),
                        ["enabled"] = friendBtn.IsEnabled
                    });
                    options.Add(new Dictionary<string, object?>
                    {
                        ["name"] = $"join_{index}",
                        ["enabled"] = friendBtn.IsEnabled
                    });
                    index++;
                }
            }
        }
        result["friends"] = friends;

        var refreshBtn = GetInstanceFieldValue(joinScreen, "_refreshButton") as NClickableControl;
        if (refreshBtn != null && IsNodeVisible(refreshBtn))
        {
            options.Add(new Dictionary<string, object?>
            {
                ["name"] = "refresh",
                ["enabled"] = refreshBtn.IsEnabled && !loading
            });
        }
        AddMenuOptionIfVisible(options, joinScreen, "_backButton", "back");

        if (fastMp)
        {
            result["message"] = loading
                ? "FastMP join flow is connecting to localhost:33771..."
                : "FastMP mode (no Steam): join screen auto-connects to localhost:33771.";
        }
        else if (loading)
        {
            result["message"] = "Refreshing friend list...";
        }
        else if (noFriends)
        {
            result["message"] = "No friends with open lobbies. Use 'refresh' to retry, or 'back' to return.";
        }
        else
        {
            result["message"] = "Pick a friend to join, or 'refresh' to update the list.";
        }

        result["options"] = options;
    }

    private static void AddMultiplayerLoadLobbyMenuState(
        Dictionary<string, object?> result,
        NMultiplayerLoadGameScreen loadLobby)
    {
        result["state_type"] = "menu";
        result["menu_screen"] = "multiplayer_load_lobby";

        var lobby = GetInstanceFieldValue(loadLobby, "_runLobby") as LoadRunLobby;
        if (lobby != null)
        {
            var connectedPlayers = GetLoadLobbyPlayers(lobby);
            var info = new Dictionary<string, object?>
            {
                ["type"] = lobby.NetService.Type switch
                {
                    NetGameType.Host => "host",
                    NetGameType.Client => "client",
                    _ => lobby.NetService.Type.ToString().ToLowerInvariant()
                },
                ["game_mode"] = lobby.GameMode.ToString().ToLowerInvariant(),
                ["ascension"] = lobby.Run?.Ascension ?? 0,
                ["act"] = (lobby.Run?.CurrentActIndex ?? 0) + 1,
                ["floor"] = lobby.Run?.VisitedMapCoords?.Count ?? 0
            };

            try
            {
                var localPlayer = lobby.Run?.Players?.FirstOrDefault(p => p.NetId == lobby.NetService.NetId);
                if (localPlayer != null)
                {
                    info["character_id"] = localPlayer.CharacterId?.Entry;
                    info["current_hp"] = localPlayer.CurrentHp;
                    info["max_hp"] = localPlayer.MaxHp;
                    info["gold"] = localPlayer.Gold;
                }
            }
            catch { }

            info["expected_player_count"] = lobby.Run?.Players?.Count ?? 0;
            info["connected_player_count"] = connectedPlayers.Count;

            // LoadRunLobby no longer exposes IsAboutToBeginGame in the public game API,
            // so derive the same readiness summary from connected players and ready flags.
            // Without these fields, FormatLobbyMarkdown printed "All ready: false" unconditionally for load lobbies.
            bool aboutToBegin = false;
            try
            {
                var runPlayers = lobby.Run?.Players;
                aboutToBegin = runPlayers != null
                    && runPlayers.Count > 0
                    && runPlayers.All(player => connectedPlayers.TryGetValue(player.NetId, out var ready) && ready);
            }
            catch { }
            info["all_ready"] = aboutToBegin;
            info["is_about_to_begin"] = aboutToBegin;

            // Per-player ready/connected breakdown
            var players = new List<Dictionary<string, object?>>();
            try
            {
                if (lobby.Run?.Players != null)
                {
                    foreach (var sp in lobby.Run.Players)
                    {
                        bool isConnected = connectedPlayers.TryGetValue(sp.NetId, out var isReady);
                        players.Add(new Dictionary<string, object?>
                        {
                            ["id"] = sp.NetId.ToString(),
                            ["is_local"] = sp.NetId == lobby.NetService.NetId,
                            ["character_id"] = sp.CharacterId?.Entry,
                            ["is_connected"] = isConnected,
                            ["is_ready"] = isReady,
                            ["platform_name"] = SafeGetPlayerName(lobby.NetService.Platform, sp.NetId)
                        });
                    }
                }
            }
            catch { }
            info["players"] = players;

            result["lobby"] = info;
        }

        var options = new List<Dictionary<string, object?>>();

        var confirmBtn = GetInstanceFieldValue(loadLobby, "_confirmButton") as NClickableControl;
        if (confirmBtn != null && IsNodeVisible(confirmBtn))
        {
            options.Add(new Dictionary<string, object?>
            {
                ["name"] = "confirm",
                ["enabled"] = confirmBtn.IsEnabled
            });
            options.Add(new Dictionary<string, object?>
            {
                ["name"] = "embark",
                ["enabled"] = confirmBtn.IsEnabled
            });
        }

        var backBtn2 = GetInstanceFieldValue(loadLobby, "_backButton") as NClickableControl;
        if (backBtn2 != null && IsNodeVisible(backBtn2))
        {
            options.Add(new Dictionary<string, object?>
            {
                ["name"] = "back",
                ["enabled"] = backBtn2.IsEnabled
            });
        }

        var unreadyBtn2 = GetInstanceFieldValue(loadLobby, "_unreadyButton") as NClickableControl;
        if (unreadyBtn2 != null && IsNodeVisible(unreadyBtn2))
        {
            options.Add(new Dictionary<string, object?>
            {
                ["name"] = "unready",
                ["enabled"] = unreadyBtn2.IsEnabled
            });
        }

        result["options"] = options;
        result["message"] = "Multiplayer load lobby. Confirm to ready up; once everyone is connected and ready, the run resumes.";
    }

    /// <summary>
    /// Returns connected load-lobby player IDs and readiness across game versions.
    /// </summary>
    private static Dictionary<ulong, bool> GetLoadLobbyPlayers(LoadRunLobby lobby)
    {
        var result = new Dictionary<ulong, bool>();

        // v0.110 folds connection and readiness into a Players collection of
        // LoadRunLobbyPlayer structs. Read its fields without referencing that
        // beta-only type so the same DLL remains loadable on the main branch.
        if (SafeGet(() => GetInstanceMemberValue(lobby, "Players")) is IEnumerable players)
        {
            foreach (var player in players)
            {
                if (player == null)
                    continue;
                var id = SafeGet(() => GetInstanceMemberValue(player, "id"));
                var ready = SafeGet(() => GetInstanceMemberValue(player, "isReady"));
                if (id != null && ready is bool isReady)
                {
                    try { result[Convert.ToUInt64(id)] = isReady; }
                    catch { }
                }
            }
            return result;
        }

        // Main-branch builds expose the connected IDs separately and retain a
        // method for querying each player's ready flag.
        if (SafeGet(() => GetInstanceMemberValue(lobby, "ConnectedPlayerIds")) is not IEnumerable connectedIds)
            return result;

        var readyMethod = lobby.GetType().GetMethod(
            "IsPlayerReady",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            new[] { typeof(ulong) },
            null);
        foreach (var rawId in connectedIds)
        {
            try
            {
                var id = Convert.ToUInt64(rawId);
                var ready = SafeGet(() => readyMethod?.Invoke(lobby, new object[] { id })) as bool? ?? false;
                result[id] = ready;
            }
            catch { }
        }
        return result;
    }

    private static Dictionary<string, object?> BuildBattleState(RunState runState, CombatRoom combatRoom)
    {
        var combatState = CombatManager.Instance.DebugOnlyGetState();
        var battle = new Dictionary<string, object?>();

        if (combatState == null)
        {
            battle["error"] = "Combat state unavailable";
            return battle;
        }

        var localPlayer = LocalContext.GetMe(runState);
        battle["special_card_rewards"] = localPlayer != null && combatRoom.ExtraRewards.TryGetValue(localPlayer, out var extraRewards)
            ? extraRewards.OfType<SpecialCardReward>().Select(BuildSpecialCardReward).ToList()
            : new List<Dictionary<string, object?>>();
        battle["next_creature_id"] = NextCreatureId(combatState);
        battle["round"] = combatState.RoundNumber;
        battle["turn"] = combatState.CurrentSide.ToString().ToLower();
        battle["is_play_phase"] = IsPlayPhase(combatState);
        // Scripted combat moments disable player input while turn/is_play_phase still
        // look actionable; clients must wait on this instead of hammering errors.
        try { battle["actions_disabled"] = CombatManager.Instance.PlayerActionsDisabled; }
        catch { }

        // Enemies
        var enemies = new List<Dictionary<string, object?>>();
        var entityCounts = new Dictionary<string, int>();
        var localCreature = LocalContext.GetMe(runState)?.Creature;
        foreach (var creature in combatState.Enemies)
        {
            // A dead creature the fight is KEEPING is still part of the fight.
            // `CreatureCmd.Kill` only calls `RemoveCreature` when
            // `Hook.ShouldCreatureBeRemovedFromCombatAfterDeath` agrees, and
            // IllusionPower, AdaptablePower and DieForYouPower all veto it for
            // their own owner - so a killed Parafright sits at 0 HP in
            // `Enemies` until its REVIVE_MOVE heals it back to full. Filtering
            // on `IsAlive` alone hid it completely, and a consumer that never
            // saw the corpse could not predict the creature that came back:
            // six live divergences where an Obscura's illusion reappeared out
            // of nowhere. `is_alive` distinguishes it from the living ones, and
            // the ordinary death window is unaffected because a normal corpse
            // is removed rather than retained.
            if (creature.IsAlive || CombatRetainsDeadCreature(combatState, creature))
            {
                enemies.Add(BuildEnemyState(creature, entityCounts, localCreature));
            }
        }
        battle["enemies"] = enemies;

        // The encounter's slot list, in declaration order. `EncounterModel
        // .GetNextSlot` is `Slots.FirstOrDefault(s => Enemies.All(c => c.SlotName
        // != s), "")`, so a consumer holding this plus each enemy's own slot can
        // reproduce where a summoned creature lands — and, more importantly,
        // when the board is full and a move that summons produces nothing at
        // all. Without it a simulated Living Fog would keep bloating forever.
        try
        {
            var slots = combatState.Encounter?.Slots;
            if (slots != null && slots.Count > 0)
                battle["encounter_slots"] = new List<string>(slots);
        }
        catch { }

        // Run RNG stream coordinates (seed/counter per stream) so the planner
        // can resolve shuffle/target randomness exactly. See McpMod.RngStreams.cs.
        var rngStreams = BuildRngStreams(runState);
        if (rngStreams != null)
            battle["rng_streams"] = rngStreams;

        // Allies (summons)
        var allies = new List<Dictionary<string, object?>>();
        if (combatState.Allies != null)
        {
            foreach (var ally in combatState.Allies)
            {
                if (ally.IsAlive)
                {
                    allies.Add(new Dictionary<string, object?>
                    {
                        ["name"]   = SafeGetText(() => ally.Monster?.Title) ?? ally.GetType().Name,
                        ["hp"]     = ally.CurrentHp,
                        ["max_hp"] = ally.MaxHp,
                        ["block"]  = ally.Block,
                    });
                }
            }
        }
        battle["allies"] = allies;

        // Gold Axe and other combat-wide counters include every player's card
        // plays. Singleplayer now exposes the same history shape as MP.
        try { battle["card_plays"] = BuildCardPlaysState(combatState); }
        catch { /* history unavailable while combat is tearing down */ }

        // Where every card went this turn and last — drawn/discarded/exhausted/
        // generated, not just played. See BuildCardHistoryState.
        try { battle["card_history"] = BuildCardHistoryState(combatState); }
        catch { /* history unavailable while combat is tearing down */ }

        return battle;
    }

    /// <summary>
    /// Whether one of this player's card or potion effects is still resolving.
    /// </summary>
    /// <remarks>
    /// A polled client sees whatever frame it lands on, so it cannot tell a
    /// finished action from one the game is halfway through. This is the game's
    /// own answer to that, and it is the union of the two windows because
    /// neither covers the other:
    ///
    /// CombatManager.IsExecutingCardOrPotionEffect wraps the effect BODY --
    /// CardModel.OnPlay and PotionModel.OnUse, nested auto-plays included -- and
    /// is the only signal that covers potions at all, since nothing about a
    /// potion touches a card pile.
    ///
    /// The Play pile covers what surrounds that body. OnPlayWrapper puts the
    /// card there before the first execution and files it to its result pile
    /// only after the last one, so it spans the repeats of a Burst or Echo Form
    /// play and the pile-move animation on either side. That animation is why
    /// this is not academic at Instant speed: AppendPileLerpTween gives a card
    /// entering Play a hard-coded 0.25s scale tween that FastMode does not
    /// scale, and AddDuringManualCardPlay awaits it for Power cards.
    ///
    /// True while a selection overlay is up as well, since the play that opened
    /// it genuinely has not finished. Callers that gate on this must therefore
    /// exclude the overlay states, or they will wait for a screen that is
    /// waiting for them; HandleGetState does it by settling only plain combat
    /// state types.
    /// </remarks>
    private static bool PlayerIsResolvingEffect(Player player)
    {
        try
        {
            if (CombatManager.Instance.IsExecutingCardOrPotionEffect(player))
                return true;
            return player.PlayerCombatState?.PlayPile.Cards.Count > 0;
        }
        catch { return false; }
    }

    private static readonly FieldInfo NextCreatureIdField = typeof(CombatState)
        .GetField("_nextCreatureId", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new MissingFieldException(typeof(CombatState).FullName, "_nextCreatureId");

    private static uint NextCreatureId(object combatState) =>
        NextCreatureIdField.GetValue(combatState) is uint value
            ? value
            : throw new InvalidOperationException("CombatState next creature identity is unavailable");

    private static readonly FieldInfo OwnerEffectDepthField = typeof(CombatManager)
        .GetField("_cardOrPotionEffectDepth", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new MissingFieldException(typeof(CombatManager).FullName, "_cardOrPotionEffectDepth");

    private static int OwnerEffectDepth(Player player)
    {
        var depths = OwnerEffectDepthField.GetValue(CombatManager.Instance) as Dictionary<Player, int>
            ?? throw new InvalidOperationException("CombatManager owner effect depths are unavailable");
        var depth = depths.TryGetValue(player, out var value) ? value : 0;
        if (depth < 0) throw new InvalidOperationException("CombatManager owner effect depth is negative");
        return depth;
    }

    private static Dictionary<string, object?> BuildPlayerState(Player player)
    {
        var state = new Dictionary<string, object?>();
        var creature = player.Creature;
        var combatState = player.PlayerCombatState;

        state["character"] = SafeGetText(() => player.Character.Title);
        state["combat_id"] = creature.CombatId;
        state["hp"] = creature.CurrentHp;
        state["effect_depth"] = OwnerEffectDepth(player);
        state["turn_phase"] = combatState?.Phase.ToString() ?? "None";
        state["block_gains_this_turn"] = BuildOwnerBlockGains(player);
        state["max_hp"] = creature.MaxHp;
        state["block"] = creature.Block;

        // Player-scoped RNG (Rewards / Shops / Transformations) + the odds
        // accumulators those rolls are compared against, so card/potion/shop
        // rewards are predictable. See McpMod.RngStreams.cs.
        var playerRng = BuildPlayerRngStreams(player);
        if (playerRng != null)
            state["rng"] = playerRng;

        // Master deck (run deck, not combat piles) — needed by deck-building
        // policies outside combat (card rewards, shop removal, upgrades).
        try
        {
            var deck = new List<Dictionary<string, object?>>();
            int deckIndex = 0;
            foreach (var card in player.Deck.Cards)
            {
                var info = BuildCardInfo(card);
                info["index"] = deckIndex++;
                deck.Add(info);
            }
            state["deck"] = deck;
        }
        catch { /* deck serialization must never break state */ }

        // PlayerCombatState can linger after combat while on map/rest/shop. Energy/MaxEnergy getters
        // run hooks (e.g. Hook.ModifyMaxEnergy) that null-ref without a live combat - only serialize
        // combat fields when a fight is actually in progress.
        if (combatState != null && CombatManager.Instance.IsInProgress)
        {
            state["energy"] = combatState.Energy;
            state["max_energy"] = combatState.MaxEnergy;

            // This required history has a different predicate and lifetime
            // from Spite's actual HP loss during the current side's turn.
            state["damage_not_fully_blocked_this_owner_turn"] = DamageNotFullyBlockedThisOwnerTurn(
                player, CombatManager.Instance.History.Entries.OfType<DamageReceivedEntry>());

            // Card models query combat history directly for these conditions.
            // Export the owner-scoped values so the native forward model can
            // seed an exact mid-turn search instead of inferring from HP/piles.
            try
            {
                var history = CombatManager.Instance.History.Entries;
                state["lost_hp_this_turn"] = history.OfType<DamageReceivedEntry>().Any(entry =>
                    entry.HappenedThisTurn(creature.CombatState)
                    && entry.Receiver == creature
                    && entry.Result.UnblockedDamage > 0);
                state["cards_created_this_combat"] = history.OfType<CardGeneratedEntry>().Count(entry =>
                    entry.Creator == player);
                state["lightning_channeled_this_combat"] = history.OfType<OrbChanneledEntry>().Count(entry =>
                    entry.Actor.Player == player && entry.Orb is LightningOrb);
            }
            catch
            {
                // History can disappear while combat tears down. The Rust
                // builder treats omitted counters as zero on those inert states.
            }

            // Counts every turn THIS player takes, extra turns included (battle.round
            // only ticks on a normal side switch). Clients use it as the "a new player
            // turn began" edge, which they cannot get from is_play_phase alone: with
            // Instant Mode the enemy phase can start and finish between two polls.
            state["turn_number"] = combatState.TurnNumber;

            // Stars (The Regent's resource, conditionally shown)
            if (player.Character.ShouldAlwaysShowStarCounter || combatState.Stars > 0)
            {
                state["stars"] = combatState.Stars;
            }

            // Hand
            var hand = new List<Dictionary<string, object?>>();
            int cardIndex = 0;
            foreach (var card in combatState.Hand.Cards)
            {
                hand.Add(BuildCardState(card, cardIndex));
                cardIndex++;
            }
            state["hand"] = hand;

            // Pile counts
            state["draw_pile_count"] = combatState.DrawPile.Cards.Count;
            state["discard_pile_count"] = combatState.DiscardPile.Cards.Count;
            state["exhaust_pile_count"] = combatState.ExhaustPile.Cards.Count;
            state["play_pile_count"] = combatState.PlayPile.Cards.Count;
            state["is_resolving"] = PlayerIsResolvingEffect(player);

            // Turn-history counters for cards whose effects depend on what already
            // happened this turn (Finisher counts attacks; Forgotten Ritual checks
            // exhausts). Mirrors the game's own queries in those card models.
            try
            {
                var history = CombatManager.Instance.History;
                var combatStateShared = creature.CombatState;
                state["cards_started_this_turn"] = history.CardPlaysStarted.Count(en =>
                    en.HappenedThisTurn(combatStateShared) && en.CardPlay.Card.Owner == player);
                state["skills_started_this_turn"] = history.CardPlaysStarted.Count(en =>
                    en.HappenedThisTurn(combatStateShared) && en.CardPlay.Card.Owner == player
                    && en.CardPlay.Card.Type == CardType.Skill);
                state["card_series_started_this_turn"] = history.CardPlaysStarted.Count(en =>
                    en.HappenedThisTurn(combatStateShared) && en.CardPlay.Card.Owner == player && en.CardPlay.IsFirstInSeries);
                state["zero_cost_attacks_started_this_turn"] = history.CardPlaysStarted.Count(en =>
                    en.HappenedThisTurn(combatStateShared) && en.CardPlay.Card.Owner == player
                    && en.CardPlay.Card.Type == CardType.Attack && en.CardPlay.Resources.EnergyValue == 0);
                state["attacks_played_this_turn"] = history.CardPlaysFinished.Count(en =>
                    en.HappenedThisTurn(combatStateShared)
                    && en.CardPlay.Card.Type == CardType.Attack
                    && en.CardPlay.Card.Owner == player);
                state["energy_spent_this_turn"] = history.Entries.OfType<EnergySpentEntry>()
                    .Where(en => en.HappenedThisTurn(combatStateShared) && en.Actor.Player == player)
                    .Sum(en => en.Amount);
                state["exhausted_this_turn"] = history.Entries.OfType<CardExhaustedEntry>().Any(en =>
                    en.HappenedThisTurn(combatStateShared) && en.Card.Owner == player);
                state["cards_drawn_this_turn"] = history.Entries.OfType<CardDrawnEntry>().Count(en =>
                    en.HappenedThisTurn(combatStateShared) && en.Card.Owner == player && !en.FromHandDraw);
                state["cards_drawn_this_combat"] = history.Entries.OfType<CardDrawnEntry>().Count(en =>
                    en.Card.Owner == player);
                // Stars GAINED this turn (Radiate's hit count). The positive
                // StarsModifiedEntry sum, which is neither the current Star total
                // nor the Stars spent - a turn can gain and spend the same Star.
                state["stars_gained_this_turn"] = history.Entries.OfType<StarsModifiedEntry>()
                    .Where(en => en.HappenedThisTurn(combatStateShared) && en.Amount > 0 && en.Actor == creature)
                    .Sum(en => en.Amount);
                // Times this player took unblocked damage THIS COMBAT (Tear
                // Asunder's hit count). A count of events, not HP lost, and a
                // fully blocked hit does not count.
                state["unblocked_hits_taken_this_combat"] = history.Entries.OfType<DamageReceivedEntry>()
                    .Count(en => en.Receiver == creature && en.Result.UnblockedDamage > 0);
                state["doom_applied_this_turn"] = history.Entries.OfType<PowerReceivedEntry>().Any(en =>
                    en.HappenedThisTurn(combatStateShared)
                    && en.Applier == creature
                    && en.Power.GetType().Name == "DoomPower");
                // Whether the end-of-turn flush will run at all: a hook can
                // suppress it, in which case the WHOLE hand is kept and no card
                // left in it should read as discarded.
                if (combatStateShared != null)
                    state["hand_will_flush"] = Hook.ShouldFlush(combatStateShared, player);
            }
            catch
            {
                // History unavailable mid-transition - omit rather than fail the
                // whole state build; the bot treats missing keys as 0/false.
            }

            // Pile contents. Draw pile is serialized in true order (index 0 = next draw).
            // Note: the order is only valid until the next shuffle event (empty-pile
            // reshuffle or an effect that shuffles cards into the draw pile).
            state["draw_pile"] = BuildPileCardList(combatState.DrawPile.Cards, PileType.Draw);
            state["discard_pile"] = BuildPileCardList(combatState.DiscardPile.Cards, PileType.Discard);
            state["exhaust_pile"] = BuildPileCardList(combatState.ExhaustPile.Cards, PileType.Exhaust);
            state["play_pile"] = BuildPileCardList(combatState.PlayPile.Cards, PileType.Play);

            // Alchemize uses this exact ordered unlocked domain before its
            // rarity and item rolls on CombatPotionGeneration.
            try
            {
                state["combat_potion_generation_pool"] = player.Character.PotionPool
                    .GetUnlockedPotions(player.UnlockState)
                    .Concat(ModelDb.PotionPool<SharedPotionPool>().GetUnlockedPotions(player.UnlockState))
                    .Where(potion => potion.CanBeGeneratedInCombat)
                    .Select(BuildPotionInfo)
                    .ToList();
            }
            catch { /* an unavailable pool must not break combat state */ }
        // Card-generation and transformation domains are static for a run and
        // are served by GET /api/v1/cardpools instead; rebuilding them here
        // cost a full pool enumeration per distinct deck card, every poll.

            // Orbs
            AddOrbsState(state, player);

            // Pets (Osty for Necrobinder)
            var pets = BuildPetsState(player);
            if (pets.Count > 0)
            {
                state["pets"] = pets;
            }
        }

        state["gold"] = player.Gold;

        // Powers (status effects)
        state["status"] = BuildPowersState(creature);

        // Relics
        state["relics"] = BuildRelicsList(player);

        // Potions
        AddPotionsState(state, player);

        return state;
    }

    // Cached reflection handles for ActModel._rooms and the RoomSet fields.
    // RoomSet's lists are protected, but they are the only place the act's room
    // ORDER lives, and re-deriving it would mean replaying GenerateRooms.
    private static FieldInfo? _actRoomsField;
    private static readonly Dictionary<string, FieldInfo?> _roomSetFields = new();

    /// <summary>The act's pre-rolled encounter and event queues plus their
    /// consumed counters, or null when the run has not finished act setup.</summary>
    /// <remarks>
    /// PullNextEncounter is just <c>list[visited % count]</c>, so these two
    /// numbers name the exact fight behind every Monster and Elite node on the
    /// map. Nothing here mutates: EnsureNextEventIsValid would bump
    /// eventsVisited, so the raw list is exported and the skip is replayed
    /// client-side instead.
    /// </remarks>
    private static Dictionary<string, object?>? BuildActState(RunState runState)
    {
        try
        {
            var act = runState.Act;
            _actRoomsField ??= typeof(ActModel).GetField(
                "_rooms", BindingFlags.Instance | BindingFlags.NonPublic);
            var rooms = _actRoomsField?.GetValue(act);
            if (rooms == null)
                return null;

            List<string>? Ids(string field)
            {
                if (!_roomSetFields.TryGetValue(field, out var info))
                {
                    info = rooms.GetType().GetField(
                        field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    _roomSetFields[field] = info;
                }
                if (info?.GetValue(rooms) is not System.Collections.IEnumerable list)
                    return null;
                var ids = new List<string>();
                foreach (var item in list)
                {
                    var id = item?.GetType().GetProperty("Id")?.GetValue(item);
                    var entry = id?.GetType().GetProperty("Entry")?.GetValue(id) as string;
                    if (entry != null)
                        ids.Add(entry);
                }
                return ids;
            }

            int Visited(string field)
            {
                if (!_roomSetFields.TryGetValue(field, out var info))
                {
                    info = rooms.GetType().GetField(
                        field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    _roomSetFields[field] = info;
                }
                return info?.GetValue(rooms) is int value ? value : 0;
            }

            var normal = Ids("normalEncounters");
            var elite = Ids("eliteEncounters");
            var events = Ids("events");
            if (normal == null || elite == null || events == null)
                return null;

            EncounterModel? bossEncounter = null;
            try { bossEncounter = act.BossEncounter; } catch { }
            var secondBossEncounter = act.SecondBossEncounter;
            var encounters = new Dictionary<string, object?>
            {
                ["normal"] = normal,
                ["normal_visited"] = Visited("normalEncountersVisited"),
                ["elite"] = elite,
                ["elite_visited"] = Visited("eliteEncountersVisited"),
                ["events"] = events,
                ["events_visited"] = Visited("eventsVisited"),
                ["boss_visited"] = Visited("bossEncountersVisited")
            };
            var bossId = bossEncounter?.Id?.Entry;
            var secondBossId = secondBossEncounter?.Id?.Entry;
            if (!string.IsNullOrWhiteSpace(bossId))
                encounters["boss"] = bossId;
            if (!string.IsNullOrWhiteSpace(secondBossId))
                encounters["second_boss"] = secondBossId;

            bool isMultiplayer = runState.Players.Count > 1;
            return new Dictionary<string, object?>
            {
                ["index"] = runState.CurrentActIndex,
                ["id"] = act.Id.Entry,
                ["rooms_total"] = act.GetNumberOfRooms(isMultiplayer),
                ["floors_total"] = act.GetNumberOfFloors(isMultiplayer),
                ["encounters"] = encounters
            };
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Per map point visited this act: what it was, and which rooms and
    /// models it actually resolved into.</summary>
    /// <remarks>
    /// This is the only record of what a "?" turned into and which encounter was
    /// fought there, so it is both the ground truth for validating a client's
    /// "?" predictions and the input to RunManager.BuildRoomTypeBlacklist.
    /// </remarks>
    private static List<Dictionary<string, object?>> BuildMapPointHistory(RunState runState)
    {
        var history = new List<Dictionary<string, object?>>();
        var acts = runState.MapPointHistory;
        if (acts.Count == 0)
            return history;
        foreach (var entry in acts[acts.Count - 1])
        {
            var rooms = new List<Dictionary<string, object?>>();
            foreach (var room in entry.Rooms)
            {
                rooms.Add(new Dictionary<string, object?>
                {
                    ["room_type"] = room.RoomType.ToString(),
                    ["model_id"] = room.ModelId?.Entry,
                    ["monster_ids"] = room.MonsterIds.Select(m => m.Entry).ToList()
                });
            }
            history.Add(new Dictionary<string, object?>
            {
                ["map_point_type"] = entry.MapPointType.ToString(),
                ["rooms"] = rooms
            });
        }
        return history;
    }

    // Serializes a player's relics. Shared by the local player (BuildPlayerState)
    // and the teammate reveal (BuildAllPlayersState).
    private static List<Dictionary<string, object?>> BuildRelicsList(Player player)
    {
        var relics = new List<Dictionary<string, object?>>();
        foreach (var relic in player.Relics)
        {
            var entry = BuildRelicInput(relic);
            entry["name"] = SafeGetText(() => relic.Title);
            entry["description"] = SafeGetText(() => relic.DynamicDescription);
            entry["status"] = relic.Status.ToString();
            entry["vars"] = relic.DynamicVars.ToDictionary(
                pair => pair.Key,
                pair => (object?)new Dictionary<string, object?>
            {
                ["base"] = pair.Value.BaseValue,
                ["enchanted"] = pair.Value.EnchantedValue,
                ["preview"] = pair.Value.PreviewValue,
                ["rendered"] = pair.Value.ToString()
            });
            entry["keywords"] = BuildHoverTips(relic.HoverTipsExcludingRelic);
            relics.Add(entry);
        }
        return relics;
    }

    private sealed class CardObjectIdentity
    {
        public readonly long Value = System.Threading.Interlocked.Increment(ref _nextCardObjectIdentity);
    }

    private static long _nextCardObjectIdentity;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CardModel, CardObjectIdentity> CardObjectIdentities = new();

    private static long GetCardObjectIdentity(CardModel card) => CardObjectIdentities.GetValue(card, _ => new CardObjectIdentity()).Value;

    private sealed class CardPlayIdentity
    {
        public readonly long Value = System.Threading.Interlocked.Increment(ref _nextCardPlayIdentity);
    }

    private static long _nextCardPlayIdentity;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CardPlay, CardPlayIdentity> CardPlayIdentities = new();

    private static long GetCardPlayIdentity(CardPlay play) => CardPlayIdentities.GetValue(play, _ => new CardPlayIdentity()).Value;

    private static List<long?> BuildOwnerBlockGains(Player player)
    {
        var state = player.Creature.CombatState;
        if (state == null)
            return new List<long?>();
        return CombatManager.Instance.History.Entries.OfType<BlockGainedEntry>()
            .Where(entry => entry.Actor == player.Creature && entry.HappenedThisTurn(state) && entry.Props.IsCardOrMonsterMove())
            .Select(entry => entry.CardPlay == null ? (long?)null : GetCardPlayIdentity(entry.CardPlay)).ToList();
    }

    private static Dictionary<string, object?> BuildRelicRuntimeState(RelicModel relic)
    {
        var runtime = new Dictionary<string, object?>();
        if (relic is MegaCrit.Sts2.Core.Models.Relics.PaelsTooth tooth)
        {
            // Render fresh copies as they will return. UpgradeInternal changes
            // only this copy and runs no global hooks, deck additions, or RNG.
            var returns = new List<Dictionary<string, object?>>();
            foreach (var saved in tooth.SerializableCards)
            {
                var card = CardModel.FromSerializable(saved);
                card.Owner = tooth.Owner;
                if (card.IsUpgradable)
                {
                    card.UpgradeInternal();
                    card.FinalizeUpgradeInternal();
                }
                var returned = BuildCardInfo(card, PileType.Deck);
                returned["stored_upgrade_level"] = saved.CurrentUpgradeLevel;
                returns.Add(returned);
            }
            runtime["return_cards"] = returns;
        }
        if (relic is MegaCrit.Sts2.Core.Models.Relics.FurCoat furCoat)
        {
            var currentMapPoint = furCoat.Owner.RunState.CurrentMapPoint;
            runtime["active_combat"] = currentMapPoint != null
                && furCoat.GetMarkedCoords()?.Contains(currentMapPoint.coord) == true;
        }
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);

        // Concrete and intermediate relic classes carry saved counters and
        // combat-only latches that are not represented by DisplayAmount. The
        // planner re-plans mid-combat, so it needs those fields to avoid
        // replaying one-shot hooks or restarting persistent cycles.
        for (Type? type = relic.GetType(); type != null && type != typeof(RelicModel); type = type.BaseType)
        {
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (field.IsStatic || field.IsLiteral)
                    continue;
                // The normalized return_cards above replaces the opaque save
                // objects, retaining list order and exact rendered card values.
                if (relic is MegaCrit.Sts2.Core.Models.Relics.PaelsTooth && field.Name == "_serializableCards")
                    continue;
                runtime[field.Name] = SerializePowerRuntimeValue(field.GetValue(relic), seen, 0);
            }
        }
        return runtime;
    }

    // Writes "potions"/"max_potion_slots" into `state`. Shared by the local
    // player (BuildPlayerState) and the teammate reveal (BuildAllPlayersState).
    private static void AddPotionsState(Dictionary<string, object?> state, Player player)
    {
        var potions = new List<Dictionary<string, object?>>();
        int slotIndex = 0;
        foreach (var potion in player.PotionSlots)
        {
            if (potion != null)
            {
                var info = BuildPotionInfo(potion);
                info["slot"] = slotIndex;
                potions.Add(info);
            }
            slotIndex++;
        }
        state["potions"] = potions;
        state["max_potion_slots"] = player.MaxPotionCount;
    }

    private static Dictionary<string, object?> BuildPotionInfo(PotionModel potion)
    {
        return new Dictionary<string, object?>
        {
            ["id"] = potion.Id.Entry,
            ["name"] = SafeGetText(() => potion.Title),
            ["description"] = SafeGetText(() => potion.DynamicDescription),
            ["rarity"] = potion.Rarity.ToString(),
            ["pool"] = SafeGet(() => potion.Pool.Id.Entry),
            ["epoch"] = GetPotionEpoch(potion),
            ["usage"] = potion.Usage.ToString(),
            ["can_be_generated_in_combat"] = potion.CanBeGeneratedInCombat,
            ["can_use_in_combat"] = potion.Usage == PotionUsage.CombatOnly || potion.Usage == PotionUsage.AnyTime,
            ["target_type"] = potion.TargetType.ToString(),
            ["keywords"] = BuildHoverTips(potion.ExtraHoverTips)
        };
    }

    private static string? GetPotionEpoch(PotionModel potion)
    {
        var id = potion.Id;
        if (Potion1Epoch.Potions.Any(candidate => candidate.Id == id)) return "POTION1_EPOCH";
        if (Potion2Epoch.Potions.Any(candidate => candidate.Id == id)) return "POTION2_EPOCH";
        if (Ironclad4Epoch.Potions.Any(candidate => candidate.Id == id)) return "IRONCLAD4_EPOCH";
        if (Silent4Epoch.Potions.Any(candidate => candidate.Id == id)) return "SILENT4_EPOCH";
        if (Regent4Epoch.Potions.Any(candidate => candidate.Id == id)) return "REGENT4_EPOCH";
        if (Necrobinder4Epoch.Potions.Any(candidate => candidate.Id == id)) return "NECROBINDER4_EPOCH";
        if (Defect4Epoch.Potions.Any(candidate => candidate.Id == id)) return "DEFECT4_EPOCH";
        return null;
    }

    private static string GetCostDisplay(CardModel card)
        => card.EnergyCost.CostsX ? "X" : card.EnergyCost.GetAmountToSpend().ToString();

    // Cost display alone loses ordering, intrinsic upgrades, and independent
    // expiration flags. Reflection is required because this source list is private.
    private static readonly FieldInfo EnergyLocalModifiersField =
        typeof(CardEnergyCost).GetField("_localModifiers", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new MissingFieldException(typeof(CardEnergyCost).FullName, "_localModifiers");

    private static Dictionary<string, object?> BuildEnergyCostState(CardModel card)
    {
        var energy = card.EnergyCost;
        if (EnergyLocalModifiersField.GetValue(energy) is not List<LocalCostModifier> modifiers)
            throw new InvalidOperationException("CardEnergyCost._localModifiers has an unsupported shape.");
        return new Dictionary<string, object?>
        {
            ["canonical"] = energy.Canonical,
            ["base"] = energy.GetWithModifiers(CostModifiers.None),
            ["costs_x"] = energy.CostsX,
            ["captured_x"] = energy.CostsX ? energy.CapturedXValue : (int?)null,
            ["modifiers"] = modifiers.Select(modifier => new Dictionary<string, object?>
            {
                ["amount"] = modifier.Amount,
                ["kind"] = modifier.Type.ToString(),
                ["expiration"] = (int)modifier.Expiration,
                ["reduce_only"] = modifier.IsReduceOnly
            }).ToArray()
        };
    }

    private static readonly FieldInfo StarCostModifiersField =
        typeof(CardModel).GetField("_temporaryStarCosts", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new MissingFieldException(typeof(CardModel).FullName, "_temporaryStarCosts");

    private static Dictionary<string, object?> BuildStarCostState(CardModel card)
    {
        if (StarCostModifiersField.GetValue(card) is not List<TemporaryCardCost> modifiers)
            throw new InvalidOperationException("CardModel._temporaryStarCosts has an unsupported shape.");
        return new Dictionary<string, object?>
        {
            ["canonical"] = card.CanonicalStarCost,
            ["base"] = card.BaseStarCost,
            ["costs_x"] = card.HasStarCostX,
            ["last_spent"] = card.LastStarsSpent,
            ["modifiers"] = modifiers.Select(modifier => new Dictionary<string, object?>
            {
                ["cost"] = modifier.Cost,
                ["clears_when_turn_ends"] = modifier.ClearsWhenTurnEnds,
                ["clears_when_played"] = modifier.ClearsWhenCardIsPlayed
            }).ToArray()
        };
    }

    private static string? GetStarCostDisplay(CardModel card)
    {
        if (card.HasStarCostX) return "X";
        if (card.CurrentStarCost >= 0) return card.GetStarCostWithModifiers().ToString();
        return null;
    }

    private static readonly FieldInfo GlassOrbPassiveValueField = typeof(GlassOrb)
        .GetField("_passiveVal", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new MissingFieldException(typeof(GlassOrb).FullName, "_passiveVal");

    // Writes "orbs"/"orb_slots"/"orb_empty_slots" into `state` for a player's
    // orb queue (Defect). Shared by the local player (BuildPlayerState) and the
    // teammate reveal (BuildAllPlayersState) so orb serialization stays in sync.
    private static void AddOrbsState(Dictionary<string, object?> state, Player player)
    {
        state["base_orb_slots"] = player.Character.BaseOrbSlotCount;
        var combatState = player.PlayerCombatState;
        var orbQueue = combatState?.OrbQueue;
        if (orbQueue == null)
            return;

        var orbs = new List<Dictionary<string, object?>>();
        foreach (var orb in orbQueue.Orbs)
        {
            // Populate SmartDescription placeholders with Focus-modified values,
            // mirroring OrbModel.HoverTips getter (OrbModel.cs:92-94)
            string? description = SafeGetText(() =>
            {
                var desc = orb.SmartDescription;
                desc.Add("energyPrefix", orb.Owner.Character.CardPool.Title);
                desc.Add("Passive", orb.PassiveVal);
                desc.Add("Evoke", orb.EvokeVal);
                return desc;
            });
            var info = new Dictionary<string, object?>
            {
                ["id"] = orb.Id.Entry,
                ["name"] = SafeGetText(() => orb.Title),
                ["description"] = description,
                ["passive_val"] = orb.PassiveVal,
                ["evoke_val"] = orb.EvokeVal,
                ["keywords"] = BuildHoverTips(orb.HoverTips)
            };
            if (orb is GlassOrb)
            {
                // Focus clamps PassiveVal at zero, so its preview cannot
                // recover the orb's stored value when Focus later changes.
                info["base_passive_val"] = GlassOrbPassiveValueField.GetValue(orb) is decimal value
                    ? value
                    : throw new InvalidOperationException("GlassOrb stored passive value is unavailable");
            }
            orbs.Add(info);
        }
        state["orbs"] = orbs;
        state["orb_slots"] = orbQueue.Capacity;
        state["orb_empty_slots"] = orbQueue.Capacity - orbQueue.Orbs.Count;
    }

    /// <summary>
    /// Builds the common card display fields shared across all card serialization contexts.
    /// Callers merge context-specific fields (e.g. index, can_play, target_type) on top.
    /// </summary>
    private static Dictionary<string, object?> BuildCardInfo(CardModel card, PileType pile = PileType.None)
    {
        // NetDeckCard addresses the current deck order. A combat card can
        // retain a DeckVersion pointer after that parent left the deck.
        var deckCard = card.Pile?.Type == PileType.Deck ? card : card.DeckVersion;
        uint? deckCardIndex = deckCard?.Pile?.Type == PileType.Deck
            ? NetDeckCard.FromModel(deckCard).DeckIndex
            : null;
        var info = new Dictionary<string, object?>
        {
            ["id"] = card.Id.Entry,
            ["name"] = SafeGetText(() => card.Title),
            ["type"] = card.Type.ToString(),
            ["cost"] = GetCostDisplay(card),
            ["energy_cost_state"] = BuildEnergyCostState(card),
            ["star_cost"] = GetStarCostDisplay(card),
            ["star_cost_state"] = BuildStarCostState(card),
            ["description"] = SafeGetCardDescription(card, pile),
            ["rarity"] = card.Rarity.ToString(),
            ["enchantment"] = card.Enchantment?.GetType().Name,
            ["enchantment_state"] = BuildEnchantmentState(card),
            ["affliction"] = card.Affliction?.Id.Entry,
            ["has_deck_version"] = card.DeckVersion != null,
            ["deck_card_index"] = deckCardIndex,
            ["is_upgraded"] = card.IsUpgraded,
            ["base_replay_count"] = card.BaseReplayCount,
            ["exhaust_on_next_play"] = card.ExhaustOnNextPlay,
            ["tags"] = card.Tags.Select(tag => tag.ToString()).ToArray(),
            ["keywords"] = BuildHoverTips(card.HoverTips),
            // Machine-readable CardKeyword names beside the localized hover tips
            // above. `keywords` is display text and cannot be matched against
            // reliably; this is what a client tests for Sly/Ethereal/Retain.
            ["keyword_ids"] = BuildKeywordIds(card),
            ["has_retain_keyword"] = card.Keywords.Contains(CardKeyword.Retain),
            ["has_single_turn_retain"] = GetSingleTurnRetain(card),
            ["should_retain_this_turn"] = card.ShouldRetainThisTurn,
            ["has_sly_keyword"] = card.Keywords.Contains(CardKeyword.Sly),
            ["has_single_turn_sly"] = GetSingleTurnSly(card),
            ["is_sly_this_turn"] = card.IsSlyThisTurn
        };
        if (card.IsMutable)
            info["card_object_id"] = GetCardObjectIdentity(card);
        // Only present, and only false, when this build stripped the game's power
        // and relic baking out of the numbers above. A powered payload omits the key
        // entirely, which is the shape every existing consumer already assumes.
        if (UnpoweredValues)
            info["text_baked"] = false;
        var damageVar = BuildDamageVarState(card);
        if (damageVar != null)
            info["damage_var"] = damageVar;
        // Separate the card's own HP-loss variable from Corrupted's appended text.
        if (card.Enchantment is MegaCrit.Sts2.Core.Models.Enchantments.Corrupted)
            info["hp_loss_var"] = card.DynamicVars.ContainsKey("HpLoss")
                ? card.DynamicVars.HpLoss.BaseValue.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : null;
        if (card is MadScience madScience)
        {
            info["mad_science_type"] = madScience.TinkerTimeType.ToString();
            info["mad_science_rider"] = madScience.TinkerTimeRider.ToString();
        }
        if (card is GeneticAlgorithm geneticAlgorithm)
        {
            info["current_block"] = geneticAlgorithm.CurrentBlock;
            info["increased_block"] = geneticAlgorithm.IncreasedBlock;
        }
        if (card is Guilty guilty)
            info["combats_seen"] = guilty.CombatsSeen;
        // The multiplayer synchronizer already assigns every mutable combat
        // card a stable 16-bit identity. Export the same identity so an MCTS
        // selection can distinguish physical copies with equal card IDs.
        try
        {
            if (card.Pile?.IsCombatPile == true)
                info["combat_card_id"] = NetCombatCard.FromModel(card).CombatCardIndex;
        }
        catch { /* immutable/deck cards intentionally have no combat identity */ }
        return info;
    }

    private static Dictionary<string, object?>? BuildEnchantmentState(CardModel card)
    {
        if (card.Enchantment == null) return null;
        // Match description rendering, including the enchantment's own DynamicVars.
        using UnpoweredCardVars? scope = UnpoweredValues ? UnpoweredCardVars.Apply(card) : null;
        var text = card.Enchantment.DynamicExtraCardText?.GetFormattedText();
        return new Dictionary<string, object?>
        {
            ["amount"] = card.Enchantment.Amount,
            ["status"] = card.Enchantment.Status.ToString(),
            ["extra_text"] = text == null ? null : CleanCardDescription(text)
        };
    }

    // Canonical values are simulation inputs; description formatting can truncate them.
    private static Dictionary<string, object?>? BuildDamageVarState(CardModel card)
    {
        decimal damage;
        decimal? extra = null;
        ValueProp props;
        if (card.DynamicVars.ContainsKey("CalculatedDamage"))
        {
            damage = card.DynamicVars.CalculationBase.BaseValue;
            extra = card.DynamicVars.ExtraDamage.BaseValue;
            props = card.DynamicVars.CalculatedDamage.Props;
        }
        else if (card.DynamicVars.ContainsKey("Damage"))
        {
            damage = card.DynamicVars.Damage.BaseValue;
            props = card.DynamicVars.Damage.Props;
        }
        else if (card.DynamicVars.ContainsKey("OstyDamage"))
        {
            damage = card.DynamicVars.OstyDamage.BaseValue;
            props = card.DynamicVars.OstyDamage.Props;
        }
        else return null;
        var additive = card.Enchantment?.EnchantDamageAdditive(damage, props) ?? 0m;
        var multiplier = card.Enchantment?.EnchantDamageMultiplicative(damage + additive, props) ?? 1m;
        var state = new Dictionary<string, object?>
        {
            ["base"] = damage.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["enchantment_additive"] = additive.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["enchantment_multiplier"] = multiplier.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        if (extra.HasValue)
            state["extra"] = extra.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (card.Enchantment is MegaCrit.Sts2.Core.Models.Enchantments.Momentum momentum)
            state["after_play"] = new Dictionary<string, object?>
            {
                ["kind"] = "Momentum",
                ["amount"] = momentum.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)
            };
        else if (card.Enchantment is MegaCrit.Sts2.Core.Models.Enchantments.Vigorous vigorous
                 && vigorous.Status == MegaCrit.Sts2.Core.Entities.Enchantments.EnchantmentStatus.Normal)
            state["after_play"] = new Dictionary<string, object?> { ["kind"] = "Vigorous" };
        else if (card.Enchantment is MegaCrit.Sts2.Core.Models.Enchantments.Corrupted)
            state["after_play"] = new Dictionary<string, object?> { ["kind"] = "Corrupted" };
        return state;
    }

    private static readonly FieldInfo SingleTurnRetainField =
        typeof(CardModel).GetField("_hasSingleTurnRetain", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new MissingFieldException(typeof(CardModel).FullName, "_hasSingleTurnRetain");

    private static readonly FieldInfo SingleTurnSlyField =
        typeof(CardModel).GetField("_hasSingleTurnSly", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new MissingFieldException(typeof(CardModel).FullName, "_hasSingleTurnSly");

    private static bool GetSingleTurnSly(CardModel card)
    {
        if (SingleTurnSlyField.GetValue(card) is not bool temporarySly)
            throw new InvalidOperationException("CardModel._hasSingleTurnSly has an unsupported shape.");
        return temporarySly;
    }

    private static bool GetSingleTurnRetain(CardModel card)
    {
        // A positive predicate cannot reveal which part survives cleanup.
        // Missing or unsupported private state must refuse publication.
        if (SingleTurnRetainField.GetValue(card) is not bool temporaryRetain)
            throw new InvalidOperationException("CardModel._hasSingleTurnRetain has an unsupported shape.");
        return temporaryRetain;
    }

    private static Dictionary<string, object?> BuildCardState(CardModel card, int index)
    {
        card.CanPlay(out var unplayableReason, out _);

        var state = BuildCardInfo(card);
        state["index"] = index;
        state["description"] = SafeGetCardDescription(card); // hand cards use default pile
        state["target_type"] = card.TargetType.ToString();
        state["can_play"] = unplayableReason == UnplayableReason.None;
        state["unplayable_reason"] = unplayableReason != UnplayableReason.None ? unplayableReason.ToString() : null;
        return state;
    }

    private static void AddPreviewCardsFromContainer(
        Godot.Control? container,
        List<Dictionary<string, object?>> previewCards)
    {
        if (container?.Visible != true)
            return;

        var cardHolders = FindAllSortedByPosition<NCardHolder>(container);
        if (cardHolders.Count > 0)
        {
            foreach (var holder in cardHolders)
            {
                var card = holder.CardModel;
                if (card == null) continue;

                var cardInfo = BuildCardInfo(card);
                cardInfo["index"] = previewCards.Count;
                previewCards.Add(cardInfo);
            }
            return;
        }

        foreach (var holder in FindAll<NPreviewCardHolder>(container))
        {
            var card = holder.CardModel;
            if (card == null) continue;

            var cardInfo = BuildCardInfo(card);
            cardInfo["index"] = previewCards.Count;
            previewCards.Add(cardInfo);
        }
    }

    private static List<Dictionary<string, object?>> BuildPileCardList(IEnumerable<CardModel> cards, PileType pile)
    {
        var list = new List<Dictionary<string, object?>>();
        foreach (var card in cards)
        {
            var info = BuildCardInfo(card, pile);
            info["target_type"] = card.TargetType.ToString();
            list.Add(info);
        }
        return list;
    }

    /// <summary>Whether the fight is keeping a dead creature on the board.</summary>
    /// <remarks>
    /// `CreatureCmd.Kill` removes a dead creature from `ICombatState.Enemies`
    /// only when every hook listener agrees, and three powers veto it for their
    /// own owner: IllusionPower (which then heals the creature back to full on
    /// its own REVIVE_MOVE), AdaptablePower and DieForYouPower. Asking the same
    /// hook is what separates such a creature from an ordinary corpse still
    /// playing its death animation, which IS removed a moment later and must
    /// stay out of the export.
    /// </remarks>
    private static bool CombatRetainsDeadCreature(ICombatState combatState, Creature creature)
    {
        try
        {
            return !Hook.ShouldCreatureBeRemovedFromCombatAfterDeath(combatState, creature);
        }
        catch
        {
            return false;
        }
    }

    private static Dictionary<string, object?> BuildEnemyState(
        Creature creature,
        Dictionary<string, int> entityCounts,
        Creature? localCreature = null)
    {
        var monster = creature.Monster;
        string baseId = monster?.Id.Entry ?? "unknown";

        // Generate entity_id like "jaw_worm_0"
        if (!entityCounts.TryGetValue(baseId, out int count))
            count = 0;
        entityCounts[baseId] = count + 1;
        string entityId = $"{baseId}_{count}";

        var state = new Dictionary<string, object?>
        {
            ["entity_id"] = entityId,
            ["combat_id"] = creature.CombatId,
            // Which encounter slot this creature occupies. Fixed for its whole
            // life, and what `GetNextSlot` tests against when a move summons.
            ["slot_name"] = creature.SlotName,
            ["name"] = SafeGetText(() => monster?.Title),
            ["hp"] = creature.CurrentHp,
            ["max_hp"] = creature.MaxHp,
            ["hp_infinite"] = creature.HpDisplay.IsInfinite(),
            // False only for a corpse the fight is holding on to (see the
            // enemy loop in BuildBattleState). Every other exported creature is
            // alive, so a client that ignores this reads exactly what it read
            // before.
            ["is_alive"] = creature.IsAlive,
            ["is_performing_move"] = monster?.IsPerformingMove ?? false,
            ["block"] = creature.Block,
            ["status"] = BuildPowersState(creature)
        };
        try
        {
            if (localCreature != null)
            {
                var history = CombatManager.Instance.History;
                state["local_powered_hits_this_turn"] = history.Entries.OfType<DamageReceivedEntry>().Count(en =>
                    en.HappenedThisTurn(creature.CombatState)
                    && en.Receiver == creature
                    && en.Dealer == localCreature
                    && en.Result.Props.IsPoweredAttack());
                state["owner_side_powered_hits_this_turn"] = history.Entries.OfType<DamageReceivedEntry>().Count(en =>
                    en.HappenedThisTurn(creature.CombatState)
                    && en.Receiver == creature
                    && en.Dealer != null
                    && (en.Dealer == localCreature || en.Dealer.PetOwner?.Creature == localCreature)
                    && en.Result.Props.IsPoweredAttack());
                state["ally_powered_hits_this_turn"] = history.Entries.OfType<DamageReceivedEntry>().Count(en =>
                    en.HappenedThisTurn(creature.CombatState)
                    && en.Receiver == creature
                    && en.Dealer != null
                    && en.Dealer != localCreature
                    && en.Dealer.Side == localCreature.Side
                    && en.Result.Props.IsPoweredAttack());
            }
        }
        catch { }

        // Intents
        if (monster?.NextMove is MoveState moveState)
        {
            state["intents"] = BuildIntentList(moveState.Intents, creature);
            state["move_id"] = moveState.Id;
            // What the move actually does, read from its lambda's IL (see
            // McpMod.MoveEffects.cs): which powers it applies to whom and how
            // much, block gained, the status card class it shuffles in.
            var moveFx = GetMoveEffects(monster, moveState);
            if (moveFx != null)
                state["move_effects"] = moveFx;
        }

        // Numeric design stats declared on the concrete monster class
        // (SeaKickDamage, BubbleBlock, BubbleStr, IncantationAmount, ...).
        // Property names are the move id in CamelCase + an effect suffix, so
        // consumers can resolve what a Buff/Defend/Heal move actually does.
        if (monster != null)
        {
            var stats = BuildMonsterStats(monster);
            if (stats != null)
                state["model_stats"] = stats;
        }

        // Complete move graph plus its live cursor/history and the shared
        // MonsterAi RNG position. Consumers can advance this for any horizon.
        var intentMachine = BuildIntentMachine(creature);
        if (intentMachine != null)
            state["intent_machine"] = intentMachine;

        // This creature's own monster-local RNG stream, assigned at creation
        // from the run seed + map coordinate. See McpMod.RngStreams.cs.
        var monsterRng = BuildMonsterRng(creature);
        if (monsterRng != null)
            state["rng"] = monsterRng;

        return state;
    }

    private static readonly Dictionary<Type, PropertyInfo[]> _monsterStatProps = new();

    private static Dictionary<string, object?>? BuildMonsterStats(MonsterModel monster)
    {
        try
        {
            var t = monster.GetType();
            if (!_monsterStatProps.TryGetValue(t, out var props))
            {
                // NonPublic too: move-stat getters (SeaKickDamage, BubbleBlock,
                // ...) are typically protected — only the move definitions
                // read them.
                props = t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic
                                        | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Where(p => p.PropertyType == typeof(int) && p.CanRead
                                && p.GetIndexParameters().Length == 0)
                    .ToArray();
                _monsterStatProps[t] = props;
            }
            if (props.Length == 0)
                return null;
            var stats = new Dictionary<string, object?>();
            foreach (var p in props)
            {
                try { stats[p.Name] = (int)p.GetValue(monster)!; }
                catch { /* a getter may depend on combat state */ }
            }
            return stats.Count > 0 ? stats : null;
        }
        catch
        {
            return null;
        }
    }

    // AbstractIntent.IntentLabelFormat is protected, so reach it once by reflection
    // and cache it. There is no public unpowered label renderer to call instead.
    private static readonly PropertyInfo? _intentLabelFormat =
        typeof(AbstractIntent).GetProperty(
            "IntentLabelFormat",
            BindingFlags.Instance
                | BindingFlags.NonPublic
                | BindingFlags.Public);

    /// <summary>
    /// Reproduces SingleAttackIntent.GetIntentLabel / MultiAttackIntent.GetIntentLabel
    /// against the raw DamageCalc, i.e. without the Hook.ModifyDamage pass those go
    /// through. Returns null when the label cannot be rebuilt, in which case the
    /// caller keeps the game's own (powered) label and does NOT claim it is unbaked -
    /// a wrong claim is worse for a consumer than a baked number it expects.
    /// </summary>
    private static string? UnpoweredAttackLabel(AttackIntent attack)
    {
        try
        {
            var calc = attack.DamageCalc;
            if (calc == null || _intentLabelFormat == null)
                return null;
            if (_intentLabelFormat.GetValue(attack) is not LocString format)
                return null;

            format.Add("Damage", Math.Max(0, (int)calc()));
            format.Add("Repeat", attack.Repeats);
            return format.GetFormattedText();
        }
        catch { return null; }
    }

    private static List<Dictionary<string, object?>> BuildIntentList(
        IEnumerable<AbstractIntent> moveIntents, Creature creature)
    {
        var intents = new List<Dictionary<string, object?>>();
        foreach (var intent in moveIntents)
        {
            var intentData = new Dictionary<string, object?>
            {
                ["type"] = intent.IntentType.ToString()
            };
            // Structured effect numbers straight off the intent object —
            // exact, no label parsing needed downstream.
            try
            {
                if (intent is AttackIntent atk)
                {
                    var calc = atk.DamageCalc;
                    if (calc != null)
                        intentData["damage"] = (int)calc();
                    intentData["hits"] = Math.Max(1, atk.Repeats);
                    // Powers of the attacker's own that the damage calculation
                    // reads, so a consumer knows which of its in-sim changes
                    // move this number (see PowersScalingDamage).
                    var scaling = PowersScalingDamage(calc);
                    if (scaling != null)
                        intentData["scales_with"] = scaling;
                }
                else if (intent is StatusIntent status)
                {
                    intentData["card_count"] = status.CardCount;
                }
            }
            catch { /* damage calc may fail outside combat */ }
            try
            {
                var targets = creature.CombatState?.PlayerCreatures;
                if (targets != null)
                {
                    // AttackIntent.GetSingleDamage runs the label's number through
                    // Hook.ModifyDamage, which bakes in attacker Strength/Weak, target
                    // Vulnerable and the Back Attack x1.5. In unpowered mode rebuild the
                    // label from the raw DamageCalc instead. Nothing else bakes: the
                    // Defend/Debuff/Buff labels carry no numbers at all.
                    string? label = UnpoweredValues && intent is AttackIntent attack
                        ? UnpoweredAttackLabel(attack)
                        : null;
                    if (label != null)
                        intentData["unbaked"] = true;
                    else
                        label = intent.GetIntentLabel(targets, creature).GetFormattedText();
                    intentData["label"] = StripRichTextTags(label);

                    var hoverTip = intent.GetHoverTip(targets, creature);
                    if (hoverTip.Title != null)
                        intentData["title"] = StripRichTextTags(hoverTip.Title);
                    if (hoverTip.Description != null)
                        intentData["description"] = StripRichTextTags(hoverTip.Description);
                }
            }
            catch { /* intent label may fail for some types */ }
            intents.Add(intentData);
        }
        return intents;
    }

    // True while an event room is loaded and still needs the player: either live
    // dialogue to advance (ancient events) or at least one option that hasn't been
    // chosen yet. Used to report "event" over a lingering-visible map, without
    // deadlocking once the event has fully resolved (no buttons / all chosen).
    private static bool EventHasPendingAction()
    {
        var uiRoom = NEventRoom.Instance;
        if (uiRoom == null)
            return false;

        // Ancient-event dialogue phase (may precede any option buttons).
        var ancientLayout = FindFirst<NAncientEventLayout>(uiRoom);
        if (ancientLayout != null)
        {
            var hitbox = ancientLayout.GetNodeOrNull<NClickableControl>("%DialogueHitbox");
            if (hitbox != null && hitbox.Visible && hitbox.IsEnabled)
                return true;
        }

        // Any option still choosable (not already resolved).
        return FindAll<NEventOptionButton>(uiRoom).Any(b => !b.Option.WasChosen);
    }

    private static Dictionary<string, object?> BuildEventState(EventRoom eventRoom, RunState runState)
    {
        var state = new Dictionary<string, object?>();

        var eventModel = eventRoom.CanonicalEvent;
        bool isAncient = eventModel is AncientEventModel;
        state["event_id"] = eventModel.Id.Entry;
        state["event_name"] = SafeGetText(() => eventModel.Title);
        state["is_ancient"] = isAncient;
        // Repeated Linger pages reuse the option key while damage keeps rising.
        // Read the local mutable copy: CanonicalEvent always has base damage.
        if (eventModel.Id.Entry == "ABYSSAL_BATHS")
            state["next_damage"] = eventRoom.LocalMutableEvent.DynamicVars.Damage.BaseValue;

        // The next dish and card callbacks share this private stream. A later
        // option key alone cannot recover how far the event advanced it.
        if (eventModel.Id.Entry == "ENDLESS_CONVEYOR")
        {
            var local = eventRoom.LocalMutableEvent;
            var rolls = SafeGet(() => GetInstanceMemberValue(local, "NumOfGrabs"));
            var rng = RngCoords(SafeGet(() => GetInstanceMemberValue(local, "Rng")));
            if (rolls is int count && count > 0 && rng != null)
            {
                state["conveyor"] = new Dictionary<string, object?>
                {
                    ["rolls"] = count,
                    ["rng"] = rng,
                };
            }
        }

        // Check dialogue state for ancients
        bool inDialogue = false;
        var uiRoom = NEventRoom.Instance;
        if (isAncient && uiRoom != null)
        {
            var ancientLayout = FindFirst<NAncientEventLayout>(uiRoom);
            if (ancientLayout != null)
            {
                var hitbox = ancientLayout.GetNodeOrNull<NClickableControl>("%DialogueHitbox");
                inDialogue = hitbox != null && hitbox.Visible && hitbox.IsEnabled;
            }
        }
        state["in_dialogue"] = inDialogue;

        // Event body text
        state["body"] = SafeGetText(() => eventModel.Description);

        // A run transition in flight makes ExecuteChooseEventOption refuse EVERY
        // option, so the options must not be advertised as clickable during it -
        // otherwise a client re-picks the same option on every poll and gets one
        // API error per tick until the transition lands. The window is not just
        // the "option body is still resolving" case the action gate was written
        // for: it also covers entry into the event room itself, and that window
        // is wide open with Instant Mode, which draws the interactive event
        // immediately while the game's own room fade still runs (RoomFadeIn only
        // special-cases Fast, so Instant falls into the 0.8s branch).
        // Deliberately the same call the action uses, so the state can never
        // advertise an option the action would then refuse.
        bool transitionInFlight = IsRunTransitionInFlight();
        state["transition_in_flight"] = transitionInFlight;
        // The two halves of IsMapScreenOpenOrVisible(), separately, because the
        // difference between them decides whether a room behind a lingering map
        // is masked or reported as "map" — and when that goes wrong the symptom
        // is a room the client never sees at all, with nothing in the state
        // saying why. Close() clears IsOpen and only then animates out, so
        // screen_open false with screen_visible true IS the arrival window.
        state["screen_open"] = NMapScreen.Instance?.IsOpen == true;
        state["screen_visible"] = NMapScreen.Instance != null && IsNodeVisible(NMapScreen.Instance);

        // Options from UI
        var options = new List<Dictionary<string, object?>>();
        if (uiRoom != null)
        {
            var buttons = FindAll<NEventOptionButton>(uiRoom);
            int index = 0;
            foreach (var button in buttons)
            {
                // Choosing a non-shared option clears the option container
                // (RemoveChildSafely + QueueFreeSafely), so a poll landing on
                // that frame can meet a button that is already gone. Skip it
                // rather than letting ObjectDisposedException fail the whole
                // state build - the index still advances so it keeps lining up
                // with what choose_event_option sees.
                try
                {
                    var opt = button.Option;
                    var optData = new Dictionary<string, object?>
                    {
                        ["index"] = index,
                        // The option's stable, language-independent id
                        // ("SELF_HELP_BOOK.pages.INITIAL.options.READ_THE_BACK").
                        // Title and description are localized display text, so
                        // matching on them would break on a reworded or
                        // translated option; this does not.
                        ["option_key"] = opt.TextKey,
                        ["title"] = SafeGetText(() => opt.Title),
                        ["description"] = SafeGetText(() => opt.Description),
                        ["is_locked"] = opt.IsLocked,
                        ["is_proceed"] = opt.IsProceed,
                        ["was_chosen"] = opt.WasChosen,
                        // False while a choice is executing (DisableOptionButtons)
                        // or while a room transition is resolving.
                        // choose_event_option rejects the option in both windows,
                        // so clients must not re-pick it.
                        ["is_enabled"] = button.IsEnabled && !transitionInFlight
                    };
                    if (opt.Relic != null)
                    {
                        optData["relic"] = BuildRelicInput(opt.Relic);
                        optData["relic_id"] = opt.Relic.Id.Entry;
                        optData["relic_name"] = SafeGetText(() => opt.Relic.Title);
                        optData["relic_description"] = SafeGetText(() => opt.Relic.DynamicDescription);
                    }
                    optData["keywords"] = BuildHoverTips(opt.HoverTips);
                    options.Add(optData);
                }
                catch (ObjectDisposedException) { }
                index++;
            }
        }
        state["options"] = options;

        return state;
    }

    private static Dictionary<string, object?> BuildFakeMerchantState(EventRoom eventRoom, RunState runState)
    {
        var state = new Dictionary<string, object?>();
        // LocalMutableEvent holds the per-player mutable copy with populated inventory;
        // CanonicalEvent is the shared template which may not have it.
        var fakeMerchant = (FakeMerchant)(eventRoom.LocalMutableEvent ?? eventRoom.CanonicalEvent);

        state["event_id"] = fakeMerchant.Id.Entry;
        state["event_name"] = SafeGetText(() => fakeMerchant.Title);
        state["started_fight"] = fakeMerchant.StartedFight;

        // Find the NFakeMerchant UI node
        var uiRoom = NEventRoom.Instance;
        NFakeMerchant? fakeMerchantNode = null;
        if (uiRoom != null)
            fakeMerchantNode = FindFirst<NFakeMerchant>(uiRoom);

        if (fakeMerchant.StartedFight)
        {
            // After the foul potion fight, merchant is gone - just show proceed
            state["shop"] = new Dictionary<string, object?>
            {
                ["items"] = new List<Dictionary<string, object?>>(),
                ["inventory_open"] = false,
                ["can_proceed"] = true
            };
            state["message"] = "The fake merchant has been defeated. Proceed to map.";
            return state;
        }

        // Build shop inventory from the FakeMerchant model
        var shopState = BuildFakeMerchantShopItems(fakeMerchant.Inventory);
        var inventoryUi = fakeMerchantNode == null ? null : FindFirst<NMerchantInventory>(fakeMerchantNode);
        shopState["inventory_open"] = inventoryUi?.IsOpen ?? false;

        // Proceed button
        if (fakeMerchantNode != null)
        {
            var proceedButton = FindFirst<NProceedButton>(fakeMerchantNode);
            shopState["can_proceed"] = proceedButton?.IsEnabled ?? false;
        }
        else
        {
            shopState["can_proceed"] = false;
        }

        state["shop"] = shopState;
        return state;
    }

    private static Dictionary<string, object?> BuildFakeMerchantShopItems(MerchantInventory? inventory)
    {
        var state = new Dictionary<string, object?>();

        if (inventory == null)
        {
            state["items"] = new List<Dictionary<string, object?>>();
            state["error"] = "Fake merchant inventory is not ready yet; retry in a moment.";
            return state;
        }

        var items = new List<Dictionary<string, object?>>();
        int index = 0;

        // FakeMerchant only sells relics (no cards, potions, or card removal)
        foreach (var entry in inventory.RelicEntries)
        {
            var item = new Dictionary<string, object?>
            {
                ["index"] = index,
                ["category"] = "relic",
                ["price"] = entry.Cost,
                ["is_stocked"] = entry.IsStocked,
                ["can_afford"] = entry.EnoughGold
            };
            if (entry.Model is { } relic)
            {
                item["relic_id"] = relic.Id.Entry;
                item["relic_name"] = SafeGetText(() => relic.Title);
                item["relic_description"] = SafeGetText(() => relic.DynamicDescription);
                item["keywords"] = BuildHoverTips(relic.HoverTipsExcludingRelic);
            }
            items.Add(item);
            index++;
        }

        state["items"] = items;
        return state;
    }

    private static Dictionary<string, object?> BuildRestSiteState(RestSiteRoom restSiteRoom, RunState runState)
    {
        var state = new Dictionary<string, object?>();

        var openRoom = NRestSiteRoom.Instance;
        var options = new List<Dictionary<string, object?>>();
        int index = 0;
        foreach (var opt in restSiteRoom.Options)
        {
            // RestSiteOption.IsEnabled is a static property of the option (HEAL
            // is unconditionally true); the room's button carries the live gate,
            // which DisableOptions() takes down for as long as a chosen option is
            // resolving - and a heal that offers rewards (Tiny Mailbox's potions)
            // stays in the option list for that whole window. Report the stricter
            // of the two so no client reads an option as actionable while another
            // is mid-flight. The buttons are rebuilt, enabled, once it finishes;
            // while the room UI has not built them yet, the model stands alone.
            var button = openRoom?.GetButtonForOption(opt);
            options.Add(new Dictionary<string, object?>
            {
                ["index"] = index,
                ["id"] = opt.OptionId,
                ["name"] = SafeGetText(() => opt.Title),
                ["description"] = SafeGetText(() => opt.Description),
                ["is_enabled"] = opt.IsEnabled && (button?.IsEnabled ?? true)
            });
            index++;
        }
        state["options"] = options;

        state["room_open"] = openRoom != null;
        var proceedButton = openRoom?.ProceedButton;
        state["can_proceed"] = proceedButton?.IsEnabled ?? false;

        return state;
    }

    private static Dictionary<string, object?> BuildShopState(MerchantRoom merchantRoom, RunState runState)
    {
        var state = new Dictionary<string, object?>();

        var inventory = merchantRoom.GetLocalInventory();
        if (inventory == null)
        {
            state["items"] = new List<Dictionary<string, object?>>();
            state["inventory_open"] = NMerchantRoom.Instance?.Inventory?.IsOpen ?? false;
            state["can_proceed"] = NMerchantRoom.Instance?.ProceedButton?.IsEnabled ?? false;
            state["error"] =
                "Shop inventory is not ready yet (null). Often happens right after entering the merchant from the map; retry in a moment.";
            return state;
        }

        var items = new List<Dictionary<string, object?>>();
        int index = 0;

        // Cards
        foreach (var entry in inventory.CardEntries)
        {
            var item = new Dictionary<string, object?>
            {
                ["index"] = index,
                ["category"] = "card",
                ["price"] = entry.Cost,
                ["is_stocked"] = entry.IsStocked,
                ["can_afford"] = entry.EnoughGold,
                ["on_sale"] = entry.IsOnSale
            };
            if (entry.CreationResult?.Card is { } card)
            {
                var cardInfo = BuildCardInfo(card);
                item["card_id"] = cardInfo["id"];
                item["card_name"] = cardInfo["name"];
                item["card_type"] = cardInfo["type"];
                item["card_cost"] = cardInfo["cost"];
                item["card_star_cost"] = cardInfo["star_cost"];
                item["card_rarity"] = cardInfo["rarity"];
                item["card_description"] = cardInfo["description"];
                item["keywords"] = cardInfo["keywords"];
                item["is_upgraded"] = cardInfo["is_upgraded"];
                item["enchantment"] = cardInfo["enchantment"];
                item["enchantment_state"] = cardInfo["enchantment_state"];
            }
            items.Add(item);
            index++;
        }

        // Relics
        foreach (var entry in inventory.RelicEntries)
        {
            var item = new Dictionary<string, object?>
            {
                ["index"] = index,
                ["category"] = "relic",
                ["price"] = entry.Cost,
                ["is_stocked"] = entry.IsStocked,
                ["can_afford"] = entry.EnoughGold
            };
            if (entry.Model is { } relic)
            {
                item["relic_id"] = relic.Id.Entry;
                item["relic_name"] = SafeGetText(() => relic.Title);
                item["relic_description"] = SafeGetText(() => relic.DynamicDescription);
                item["keywords"] = BuildHoverTips(relic.HoverTipsExcludingRelic);
            }
            items.Add(item);
            index++;
        }

        // Potions
        foreach (var entry in inventory.PotionEntries)
        {
            var item = new Dictionary<string, object?>
            {
                ["index"] = index,
                ["category"] = "potion",
                ["price"] = entry.Cost,
                ["is_stocked"] = entry.IsStocked,
                ["can_afford"] = entry.EnoughGold
            };
            if (entry.Model is { } potion)
            {
                item["potion_id"] = potion.Id.Entry;
                item["potion_name"] = SafeGetText(() => potion.Title);
                item["potion_description"] = SafeGetText(() => potion.DynamicDescription);
                item["keywords"] = BuildHoverTips(potion.ExtraHoverTips);
            }
            items.Add(item);
            index++;
        }

        // Card removal
        if (inventory.CardRemovalEntry is { } removal)
        {
            items.Add(new Dictionary<string, object?>
            {
                ["index"] = index,
                ["category"] = "card_removal",
                ["price"] = removal.Cost,
                ["is_stocked"] = removal.IsStocked,
                ["can_afford"] = removal.EnoughGold
            });
        }

        state["items"] = items;

        var merchantRoomUi = NMerchantRoom.Instance;
        state["inventory_open"] = merchantRoomUi?.Inventory?.IsOpen ?? false;
        var proceedButton = merchantRoomUi?.ProceedButton;
        state["can_proceed"] = proceedButton?.IsEnabled ?? false;

        return state;
    }

    // The travelable next-node options read from the live map UI. Shared by
    // BuildMapState and the masked-shop state (the bot leaves a masked shop by
    // travelling to the next node, since the merchant ProceedButton isn't enabled
    // while the map lingers over the shop).
    private static List<Dictionary<string, object?>> BuildMapNextOptions()
    {
        var nextOptions = new List<Dictionary<string, object?>>();
        var mapScreen = NMapScreen.Instance;
        if (mapScreen == null)
            return nextOptions;

        var travelable = GetTravelableMapPoints(mapScreen);

        int index = 0;
        foreach (var nmp in travelable)
        {
            var pt = nmp.Point;
            var option = new Dictionary<string, object?>
            {
                ["index"] = index,
                ["col"] = pt.coord.col,
                ["row"] = pt.coord.row,
                ["type"] = pt.PointType.ToString()
            };

            // 1-level lookahead
            var children = pt.Children
                .OrderBy(c => c.coord.col)
                .Select(c => new Dictionary<string, object?>
                {
                    ["col"] = c.coord.col, ["row"] = c.coord.row,
                    ["type"] = c.PointType.ToString()
                }).ToList();
            if (children.Count > 0)
                option["leads_to"] = children;

            nextOptions.Add(option);
            index++;
        }
        return nextOptions;
    }

    private static Dictionary<string, object?> BuildMapState(RunState runState)
    {
        var state = new Dictionary<string, object?>();

        var map = runState.Map;
        var visitedCoords = runState.VisitedMapCoords;

        // Current position
        if (visitedCoords.Count > 0)
        {
            var cur = visitedCoords[visitedCoords.Count - 1];
            state["current_position"] = new Dictionary<string, object?>
            {
                ["col"] = cur.col, ["row"] = cur.row,
                ["type"] = map.GetPoint(cur)?.PointType.ToString()
            };
        }

        // Visited path
        var visited = new List<Dictionary<string, object?>>();
        foreach (var coord in visitedCoords)
        {
            visited.Add(new Dictionary<string, object?>
            {
                ["col"] = coord.col, ["row"] = coord.row,
                ["type"] = map.GetPoint(coord)?.PointType.ToString()
            });
        }
        state["visited"] = visited;

        // What each visited point actually resolved into. `visited` above only
        // carries the map-point TYPE, so this is the only place a "?" reports
        // the room it became.
        state["point_history"] = BuildMapPointHistory(runState);

        // Next options - read travelable state from UI nodes. Empty whenever the
        // current room is unfinished or a travel is already resolving, so the
        // two flags below say WHY rather than leaving a client guessing.
        state["next_options"] = BuildMapNextOptions();
        var mapScreen = NMapScreen.Instance;
        state["travel_enabled"] = mapScreen != null && mapScreen.IsTravelEnabled;
        state["travel_in_flight"] = IsMapTravelInFlight();
        // Third reason for an empty next_options: an act change is still
        // resolving behind this map. See GetTravelableMapPoints.
        state["transition_in_flight"] = IsRunTransitionInFlight();
        state["drawing_coordinate_space"] = BuildMapDrawingCoordinateSpace();

        // Map-point layout includes per-run jitter. Expose the live visual
        // anchors in the same normalized coordinate space accepted by map_draw.
        var drawingNodePositions = BuildMapDrawingNodePositions(mapScreen);

        // Full map - all nodes organized for planning
        var nodes = new List<Dictionary<string, object?>>();

        // Starting point
        var start = map.StartingMapPoint;
        nodes.Add(BuildMapNode(start, drawingNodePositions));

        // Grid nodes
        foreach (var pt in map.GetAllMapPoints())
            nodes.Add(BuildMapNode(pt, drawingNodePositions));

        // Boss identity comes from the live act's EncounterModel — BossEncounter
        // throws if the act hasn't finished setup yet, so guard the access.
        EncounterModel? bossEncounter = null;
        try { bossEncounter = runState.Act.BossEncounter; } catch { }
        var secondBossEncounter = runState.Act.SecondBossEncounter;

        var primaryBossId = bossEncounter?.Id?.Entry;
        var primaryBossName = SafeGetText(() => bossEncounter?.Title);
        var bossNode = BuildMapNode(map.BossMapPoint, drawingNodePositions);
        AddBossIdentity(bossNode, primaryBossId, primaryBossName);
        nodes.Add(bossNode);

        Dictionary<string, object?>? secondBoss = null;
        if (map.SecondBossMapPoint != null)
        {
            var secondBossId = secondBossEncounter?.Id?.Entry;
            var secondBossName = SafeGetText(() => secondBossEncounter?.Title);
            var secondBossNode = BuildMapNode(map.SecondBossMapPoint, drawingNodePositions);
            AddBossIdentity(secondBossNode, secondBossId, secondBossName);
            nodes.Add(secondBossNode);
            secondBoss = BuildBossInfo(map.SecondBossMapPoint, secondBossId, secondBossName);
        }

        state["nodes"] = nodes;
        var primaryBoss = BuildBossInfo(map.BossMapPoint, primaryBossId, primaryBossName);
        state["boss"] = primaryBoss;
        state["bosses"] = secondBoss != null
            ? new List<Dictionary<string, object?>> { primaryBoss, secondBoss }
            : new List<Dictionary<string, object?>> { primaryBoss };

        return state;
    }

    private static Dictionary<string, object?> BuildBossInfo(MapPoint pt, string? bossId, string? bossName)
    {
        var boss = new Dictionary<string, object?>
        {
            ["col"] = pt.coord.col,
            ["row"] = pt.coord.row
        };
        AddBossIdentity(boss, bossId, bossName);
        return boss;
    }

    private static void AddBossIdentity(Dictionary<string, object?> target, string? bossId, string? bossName)
    {
        if (string.IsNullOrWhiteSpace(bossId))
            return;

        target["id"] = bossId;
        if (!string.IsNullOrWhiteSpace(bossName))
            target["name"] = bossName;
    }

    private static Dictionary<string, object?> BuildMapNode(
        MapPoint pt,
        IReadOnlyDictionary<(int col, int row), Vector2>? drawingNodePositions = null)
    {
        var node = new Dictionary<string, object?>
        {
            ["col"] = pt.coord.col,
            ["row"] = pt.coord.row,
            ["type"] = pt.PointType.ToString(),
            ["children"] = pt.Children
                .OrderBy(c => c.coord.col)
                .Select(c => new List<int> { c.coord.col, c.coord.row })
                .ToList()
        };
        if (drawingNodePositions?.TryGetValue((pt.coord.col, pt.coord.row), out var drawPosition) == true)
            node["draw_position"] = BuildMapDrawingPoint(drawPosition);
        return node;
    }

    private static FieldInfo? _rewardsSetField;
    private static FieldInfo? _crystalSphereEntityField;
    private static FieldInfo? _crystalSphereCompletionField;
    private static FieldInfo? _cardRewardCompletionField;
    private static FieldInfo? _rewardsIsTerminalField;

    /// <summary>
    /// True while the run is still blocked on this rewards screen's set.
    /// </summary>
    /// <remarks>
    /// Lets the state builder tell a LIVE rewards screen from one that merely
    /// lingers on the overlay stack after the player proceeded (the reason the
    /// rewards branch otherwise defers to a visible map screen). The
    /// synchronizer is the authority: a set is marked completed only once every
    /// reward has been taken or the whole set was skipped, and until then
    /// whatever awaited <c>RewardsSet.Offer</c> - a combat room end, or the
    /// rest-site heal Tiny Mailbox hangs its potions off - cannot continue.
    ///
    /// A TERMINAL screen is excluded, because for it "outstanding" does not mean
    /// "blocking" and the two conditions deadlock: proceeding from a post-combat
    /// screen runs <c>RunManager.ProceedFromTerminalRewardsScreen</c>, which only
    /// OPENS THE MAP - the set is not completed until the run leaves the room,
    /// which needs a map click. So a set holding any declined reward (a potion
    /// refused into a full belt, a skipped card) stays outstanding, masks the map
    /// that would release it, and - since <c>AfterOverlayHidden</c> disables the
    /// proceed button once the map opens on top - leaves a screen with nothing
    /// claimable and can_proceed false, forever. Only a non-terminal set (a
    /// mid-room OfferCustom) is one the run genuinely waits on.
    ///
    /// Both fields are private on the screen; if a game update renames either we
    /// report false, which is exactly the pre-fix behaviour (defer to the map).
    /// Only the top-of-stack screen is inspected, so a card-reward selection
    /// opened FROM a live set is not covered - no known relic or event offers a
    /// card reward this way.
    /// </remarks>
    private static bool RewardsSetIsOutstanding(NRewardsScreen screen)
    {
        try
        {
            _rewardsIsTerminalField ??= typeof(NRewardsScreen)
                .GetField("_isTerminal", BindingFlags.NonPublic | BindingFlags.Instance);
            if (_rewardsIsTerminalField?.GetValue(screen) is not bool isTerminal || isTerminal)
                return false;

            _rewardsSetField ??= typeof(NRewardsScreen)
                .GetField("_rewardsSet", BindingFlags.NonPublic | BindingFlags.Instance);
            if (_rewardsSetField?.GetValue(screen) is not RewardsSet set)
                return false;
            return !RunManager.Instance.RewardsSetSynchronizer.IsRewardsSetCompleted(set);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Names what is blocking a map that cannot be travelled.
    /// </summary>
    /// <remarks>
    /// The map fallback is the only branch reachable while the run is provably
    /// stuck, and it had no guard of its own: every "is this screen actionable"
    /// test above it is per-screen, so a screen nobody thought to guard falls
    /// through to a map with `travel_enabled: false` and no `next_options` -
    /// which is honest about the map and says nothing about the room that is
    /// still awaiting an answer. Three separate stalls reached the client that
    /// way (Tiny Mailbox's potions, Brain Leech's card reward, and the Crystal
    /// Sphere), each costing an investigation to attribute.
    ///
    /// This does not fix the masking - only the missing per-screen guard can -
    /// but it turns the next occurrence from a silent hang into a state that
    /// names the room and the overlay responsible. An empty `next_options` with
    /// nothing in flight means `GetTravelableMapPoints` found nothing because
    /// the current room is unfinished, so anything here is a real blocker.
    /// </remarks>
    private static void AddBlockedMapDiagnostics(
        Dictionary<string, object?> result,
        AbstractRoom? currentRoom,
        object? topOverlay)
    {
        try
        {
            if (result["map"] is not Dictionary<string, object?> map)
                return;
            if (map["travel_enabled"] is not false)
                return;
            if (map["travel_in_flight"] is true || map["transition_in_flight"] is true)
                return;

            map["blocked"] = true;
            map["blocked_room"] = currentRoom?.GetType().Name;
            map["blocked_overlay"] = topOverlay?.GetType().Name;
            map["blocked_reason"] =
                "The map is not travelable and nothing is in flight, so the current room has not "
                + "finished. Some screen it is awaiting is not being reported; `blocked_overlay` "
                + "names the overlay on top, if any.";
        }
        catch
        {
            // Diagnostics must never be able to break a state read.
        }
    }

    /// <summary>
    /// Whether a Crystal Sphere minigame is still being played.
    /// </summary>
    /// <remarks>
    /// The third of the "answered yet?" checks, and the same rule as the other
    /// two: `CrystalSphere.UncoverFuture` and `PaymentPlan` both await
    /// `PlayMinigame()` before `SetEventFinished`, and that await IS the
    /// minigame's own `_completionSource`. The screen holds the minigame in
    /// `_entity`, so the signal is two private fields down; any reflection
    /// failure answers false and leaves the mask as it behaved before.
    /// </remarks>
    private static bool CrystalSphereIsOutstanding(NCrystalSphereScreen screen)
    {
        try
        {
            _crystalSphereEntityField ??= typeof(NCrystalSphereScreen)
                .GetField("_entity", BindingFlags.NonPublic | BindingFlags.Instance);
            var minigame = _crystalSphereEntityField?.GetValue(screen);
            if (minigame == null)
                return false;
            _crystalSphereCompletionField ??= minigame.GetType()
                .GetField("_completionSource", BindingFlags.NonPublic | BindingFlags.Instance);
            if (_crystalSphereCompletionField?.GetValue(minigame) is not TaskCompletionSource completion)
                return false;
            return !completion.Task.IsCompleted;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Whether a card reward screen is still waiting for the run to pick.
    /// </summary>
    /// <remarks>
    /// The twin of <see cref="RewardsSetIsOutstanding" />, and it exists for the
    /// same reason: the screen lingers on the overlay stack after it is answered,
    /// so the map is allowed to win THEN - but a pick the run is blocked on must
    /// win over the map, or the state reports a map that cannot be travelled.
    ///
    /// `_completionSource` is the await the screen resolves: non-null and
    /// incomplete means nobody has chosen yet. Any reflection failure answers
    /// false, which leaves the mask exactly as it behaved before.
    /// </remarks>
    private static bool CardRewardIsOutstanding(NCardRewardSelectionScreen screen)
    {
        try
        {
            _cardRewardCompletionField ??= typeof(NCardRewardSelectionScreen)
                .GetField("_completionSource", BindingFlags.NonPublic | BindingFlags.Instance);
            if (_cardRewardCompletionField?.GetValue(screen) is not TaskCompletionSource<int?> completion)
                return false;
            return !completion.Task.IsCompleted;
        }
        catch
        {
            return false;
        }
    }

    private static readonly FieldInfo? SpecialRewardCardField = typeof(SpecialCardReward).GetField("_card", BindingFlags.NonPublic | BindingFlags.Instance);

    private static Dictionary<string, object?> BuildSpecialCardReward(SpecialCardReward reward)
    {
        var card = SpecialRewardCardField?.GetValue(reward) as CardModel
            ?? throw new InvalidOperationException("A populated SpecialCardReward must expose its exact card");
        var saved = reward.ToSerializable();
        return new Dictionary<string, object?>
        {
            ["type"] = "special_card",
            ["card_reference"] = GetCardObjectIdentity(card),
            ["card"] = BuildCardInfo(card),
            ["encounter_source"] = saved.CustomDescriptionEncounterSourceId.Entry
        };
    }

    private static Dictionary<string, object?> BuildRewardsState(NRewardsScreen rewardsScreen, RunState runState)
    {
        var state = new Dictionary<string, object?>();

        // Reward items
        var rewardButtons = FindAll<NRewardButton>(rewardsScreen);
        var items = new List<Dictionary<string, object?>>();
        int index = 0;
        foreach (var button in rewardButtons)
        {
            if (button.Reward == null || !button.IsEnabled) continue;
            var reward = button.Reward;

            var item = new Dictionary<string, object?>
            {
                ["index"] = index,
                ["type"] = GetRewardTypeName(reward),
                ["description"] = SafeGetText(() => reward.Description)
            };

            // Type-specific details
            if (reward is SpecialCardReward specialCardReward)
            {
                foreach (var pair in BuildSpecialCardReward(specialCardReward))
                    item[pair.Key] = pair.Value;
            }
            else if (reward is GoldReward goldReward)
                item["gold_amount"] = goldReward.Amount;
            else if (reward is PotionReward potionReward && potionReward.Potion != null)
            {
                item["potion_id"] = potionReward.Potion.Id.Entry;
                item["potion_name"] = SafeGetText(() => potionReward.Potion.Title);
                item["potion_description"] = SafeGetText(() => potionReward.Potion.DynamicDescription);
            }

            items.Add(item);
            index++;
        }
        state["items"] = items;

        // Proceed button
        var proceedButton = FindFirst<NProceedButton>(rewardsScreen);
        state["can_proceed"] = proceedButton?.IsEnabled ?? false;

        return state;
    }

    private static Dictionary<string, object?> BuildCardRewardState(NCardRewardSelectionScreen cardScreen)
    {
        var state = new Dictionary<string, object?>();

        var cardHolders = FindAllSortedByPosition<NCardHolder>(cardScreen);
        var cards = new List<Dictionary<string, object?>>();
        int index = 0;
        foreach (var holder in cardHolders)
        {
            var card = holder.CardModel;
            if (card == null) continue;

            var cardInfo = BuildCardInfo(card);
            cardInfo["index"] = index;
            cards.Add(cardInfo);
            index++;
        }
        state["cards"] = cards;

        var altButtons = FindAll<NCardRewardAlternativeButton>(cardScreen);
        state["can_skip"] = altButtons.Count > 0;

        return state;
    }

    private static Dictionary<string, object?> BuildCardSelectState(NCardGridSelectionScreen screen, RunState runState)
    {
        var state = new Dictionary<string, object?>();

        // Screen type
        state["screen_type"] = screen switch
        {
            NDeckTransformSelectScreen => "transform",
            NDeckUpgradeSelectScreen => "upgrade",
            NDeckCardSelectScreen => "select",
            NSimpleCardSelectScreen => "simple_select",
            _ => screen.GetType().Name
        };

        // Player summary
        // Prompt text from UI label
        var bottomLabel = screen.GetNodeOrNull("%BottomLabel");
        if (bottomLabel != null)
        {
            var textVariant = bottomLabel.Get("text");
            string? prompt = textVariant.VariantType != Godot.Variant.Type.Nil ? StripRichTextTags(textVariant.AsString()) : null;
            state["prompt"] = prompt;
        }

        // Cards in the grid (sorted by visual position - MoveToFront can reorder children)
        var cardHolders = FindAllSortedByPosition<NGridCardHolder>(screen);
        // Which cards the screen already holds selected. `select_card` TOGGLES a
        // holder, so a client that cannot see this cannot converge on a
        // multi-pick screen: re-sending a pick turns it back off. Every grid
        // selection screen keeps its own private set; nothing public exposes it,
        // which is why the game's own AutoSlay handler tracks a local list
        // instead. Read it so a client can see its own progress.
        var selectedCards = SelectedCardModels(screen);
        var cards = new List<Dictionary<string, object?>>();
        int index = 0;
        foreach (var holder in cardHolders)
        {
            var card = holder.CardModel;
            if (card == null) continue;

            var cardInfo = BuildCardInfo(card);
            cardInfo["index"] = index;
            cardInfo["is_selected"] = selectedCards?.Contains(card) ?? false;
            cards.Add(cardInfo);
            index++;
        }
        state["cards"] = cards;
        if (selectedCards != null)
            state["selected_count"] = selectedCards.Count;
        AddCardSelectionContext(state);

        // Preview container showing? (selection complete, awaiting confirm)
        // Upgrade screens use UpgradeSinglePreviewContainer / UpgradeMultiPreviewContainer
        // NDeckEnchantSelectScreen names its own pair `%Enchant*PreviewContainer`
        // (`_enchantSinglePreviewContainer` / `_enchantMultiPreviewContainer`),
        // so a build that looked only for the Upgrade and generic names reported
        // `preview_showing: false` on every enchant screen - and with it the
        // preview's Confirm and Cancel buttons, which live inside that container.
        var previewSingle = screen.GetNodeOrNull<Godot.Control>("%UpgradeSinglePreviewContainer")
                            ?? screen.GetNodeOrNull<Godot.Control>("%EnchantSinglePreviewContainer");
        var previewMulti = screen.GetNodeOrNull<Godot.Control>("%UpgradeMultiPreviewContainer")
                           ?? screen.GetNodeOrNull<Godot.Control>("%EnchantMultiPreviewContainer");
        var previewGeneric = screen.GetNodeOrNull<Godot.Control>("%PreviewContainer");
        bool previewShowing = (previewSingle?.Visible ?? false)
                            || (previewMulti?.Visible ?? false)
                            || (previewGeneric?.Visible ?? false);
        state["preview_showing"] = previewShowing;
        if (previewShowing)
        {
            var previewCards = new List<Dictionary<string, object?>>();
            AddPreviewCardsFromContainer(previewSingle, previewCards);
            AddPreviewCardsFromContainer(previewMulti, previewCards);
            AddPreviewCardsFromContainer(previewGeneric, previewCards);
            state["preview_cards"] = previewCards;
        }

        // Button states - when a preview is open, cancel goes through the
        // preview container's Cancel / PreviewCancel button (same path as
        // the action handler), not the top-level %Close button.
        bool canCancel = false;
        if (previewShowing)
        {
            foreach (var container in new[] { previewSingle, previewMulti, previewGeneric })
            {
                if (container?.Visible == true)
                {
                    var cancelBtn = container.GetNodeOrNull<NBackButton>("Cancel")
                                    ?? container.GetNodeOrNull<NBackButton>("%PreviewCancel");
                    if (cancelBtn?.IsEnabled == true) { canCancel = true; break; }
                }
            }
        }
        if (!canCancel)
        {
            var closeButton = screen.GetNodeOrNull<NBackButton>("%Close");
            canCancel = closeButton?.IsEnabled ?? false;
        }
        state["can_cancel"] = canCancel;

        // Confirm button - search all preview containers and main screen
        bool canConfirm = false;
        foreach (var container in new[] { previewSingle, previewMulti, previewGeneric })
        {
            if (container?.Visible == true)
            {
                var confirm = container.GetNodeOrNull<NConfirmButton>("Confirm")
                              ?? container.GetNodeOrNull<NConfirmButton>("%PreviewConfirm");
                if (confirm?.IsEnabled == true) { canConfirm = true; break; }
            }
        }
        if (!canConfirm)
        {
            var mainConfirm = screen.GetNodeOrNull<NConfirmButton>("Confirm")
                              ?? screen.GetNodeOrNull<NConfirmButton>("%Confirm");
            if (mainConfirm?.IsEnabled == true) canConfirm = true;
        }
        // Fallback: search entire screen tree for any enabled confirm button
        // (covers subclasses like NDeckEnchantSelectScreen)
        if (!canConfirm)
        {
            canConfirm = FindAll<NConfirmButton>(screen).Any(b => b.IsEnabled && b.IsVisibleInTree());
        }
        state["can_confirm"] = canConfirm;

        return state;
    }

    /// <summary>
    /// The cards a grid selection screen currently holds selected, or null when
    /// the screen keeps no such set.
    /// </summary>
    /// <remarks>
    /// Every `NCardGridSelectionScreen` subclass that allows more than one pick
    /// keeps its own `private readonly HashSet&lt;CardModel&gt; _selectedCards`
    /// (see `NDeckEnchantSelectScreen`), and nothing public exposes it — the
    /// game's own AutoSlay handlers track a local list rather than read it. A
    /// client needs it because `select_card` TOGGLES a holder: without knowing
    /// what is already selected it cannot converge on a screen that wants three
    /// picks, since re-sending one turns it back off.
    ///
    /// The field name is matched rather than the declaring type, so a new screen
    /// with the same shape is covered without another entry here. A screen that
    /// has no such field answers null, which is reported as no selection rather
    /// than as an empty one.
    /// </remarks>
    private static HashSet<CardModel>? SelectedCardModels(object screen)
    {
        try
        {
            var field = screen.GetType().GetField(
                "_selectedCards",
                BindingFlags.NonPublic | BindingFlags.Instance);
            return field?.GetValue(screen) as HashSet<CardModel>;
        }
        catch (Exception)
        {
            // Reflection into game internals is best-effort: a renamed or
            // retyped field must degrade to "unknown", never break the state.
            return null;
        }
    }

    private static Dictionary<string, object?> BuildChooseCardState(NChooseACardSelectionScreen screen, RunState runState)
    {
        var state = new Dictionary<string, object?>();
        state["screen_type"] = "choose";

        state["prompt"] = "Choose a card.";

        var cardHolders = FindAllSortedByPosition<NGridCardHolder>(screen);
        var cards = new List<Dictionary<string, object?>>();
        int index = 0;
        foreach (var holder in cardHolders)
        {
            var card = holder.CardModel;
            if (card == null) continue;

            var cardInfo = BuildCardInfo(card);
            cardInfo["index"] = index;
            cards.Add(cardInfo);
            index++;
        }
        state["cards"] = cards;
        AddCardSelectionContext(state);

        var skipButton = screen.GetNodeOrNull<NClickableControl>("SkipButton");
        state["can_skip"] = skipButton?.IsEnabled == true && skipButton.Visible;
        state["preview_showing"] = false;
        state["can_confirm"] = false;
        state["can_cancel"] = state["can_skip"];
        state["can_select"] = ChooseCardScreenAcceptsInput(screen);

        return state;
    }

    /// <summary>
    /// Whether `NChooseACardSelectionScreen.SelectHolder` would act on a press
    /// right now, rather than swallow it.
    /// </summary>
    /// <remarks>
    /// The screen opens with a 350 ms deadzone — `SelectHolder` returns without
    /// touching its `TaskCompletionSource` unless
    /// `Time.GetTicksMsec() - _openedTicks > 350` — so that a click still in
    /// flight when the overlay animates in cannot pick a card the player never
    /// saw. Nothing about the press fails: the signal fires, the handler runs,
    /// and it simply does nothing.
    ///
    /// That is invisible to a client, and silently fatal to one: `select_card`
    /// reports `ok` either way, so an engine that keys the observation it acted
    /// on then waits forever for a state that will never change. A bot polling
    /// ten times a second answers the FIRST observation of the screen by
    /// construction, which is always inside the deadzone — so every
    /// choose-a-card screen (Knowledge Demon's Curse of Knowledge, Attack
    /// Potion, Discovery, Toolbox) wedged the run rather than occasionally
    /// missing.
    ///
    /// Reporting readiness rather than refusing the action is what makes this
    /// race-free: the flag only ever goes from false to true, so a state read
    /// just before the deadline and acted on just after it still lands.
    /// </remarks>
    private static bool ChooseCardScreenAcceptsInput(NChooseACardSelectionScreen screen)
    {
        try
        {
            if (GetInstanceFieldValue(screen, "_openedTicks") is not ulong openedTicks)
                return true;
            return Godot.Time.GetTicksMsec() - openedTicks > ChooseCardScreenInputDeadzoneMsec;
        }
        catch (Exception)
        {
            return true;
        }
    }

    /// <summary>`NChooseACardSelectionScreen._noSelectionTimeMsec`.</summary>
    private const ulong ChooseCardScreenInputDeadzoneMsec = 350uL;

    private static Dictionary<string, object?> BuildBundleSelectState(NChooseABundleSelectionScreen screen, RunState runState)
    {
        var state = new Dictionary<string, object?>();
        state["screen_type"] = "bundle";

        state["prompt"] = "Choose a bundle.";

        var bundles = new List<Dictionary<string, object?>>();
        int index = 0;
        foreach (var bundle in FindAll<NCardBundle>(screen))
        {
            var cards = new List<Dictionary<string, object?>>();
            int cardIndex = 0;
            foreach (var card in bundle.Bundle)
            {
                var cardInfo = BuildCardInfo(card);
                cardInfo["index"] = cardIndex;
                cards.Add(cardInfo);
                cardIndex++;
            }

            bundles.Add(new Dictionary<string, object?>
            {
                ["index"] = index,
                ["card_count"] = cards.Count,
                ["cards"] = cards
            });
            index++;
        }
        state["bundles"] = bundles;
        AddCardSelectionContext(state);

        var previewContainer = screen.GetNodeOrNull<Godot.Control>("%BundlePreviewContainer");
        bool previewShowing = previewContainer?.Visible == true;
        state["preview_showing"] = previewShowing;

        var previewCards = new List<Dictionary<string, object?>>();
        var previewCardsContainer = screen.GetNodeOrNull<Godot.Control>("%Cards");
        if (previewCardsContainer != null)
        {
            int previewIndex = 0;
            foreach (var holder in FindAll<NPreviewCardHolder>(previewCardsContainer))
            {
                var card = holder.CardModel;
                if (card == null) continue;

                var cardInfo = BuildCardInfo(card);
                cardInfo["index"] = previewIndex;
                previewCards.Add(cardInfo);
                previewIndex++;
            }
        }
        state["preview_cards"] = previewCards;

        var cancelButton = screen.GetNodeOrNull<NBackButton>("%Cancel");
        var confirmButton = screen.GetNodeOrNull<NConfirmButton>("%Confirm");
        state["can_cancel"] = cancelButton?.IsEnabled == true;
        state["can_confirm"] = confirmButton?.IsEnabled == true;

        return state;
    }

    private static Dictionary<string, object?> BuildHandSelectState(NPlayerHand hand, RunState runState)
    {
        var state = new Dictionary<string, object?>();

        // Mode
        state["mode"] = hand.CurrentMode switch
        {
            NPlayerHand.Mode.SimpleSelect => "simple_select",
            NPlayerHand.Mode.UpgradeSelect => "upgrade_select",
            _ => hand.CurrentMode.ToString()
        };

        // Prompt text from %SelectionHeader
        var headerLabel = hand.GetNodeOrNull<Godot.Control>("%SelectionHeader");
        if (headerLabel != null)
        {
            var textVariant = headerLabel.Get("text");
            string? prompt = textVariant.VariantType != Godot.Variant.Type.Nil
                ? StripRichTextTags(textVariant.AsString())
                : null;
            state["prompt"] = prompt;
        }

        // Selectable cards (visible holders in the hand)
        var selectableCards = new List<Dictionary<string, object?>>();
        int index = 0;
        foreach (var holder in hand.ActiveHolders)
        {
            var card = holder.CardModel;
            if (card == null) continue;

            var cardInfo = BuildCardInfo(card);
            cardInfo["index"] = index;
            cardInfo["description"] = SafeGetCardDescription(card); // hand cards use default pile
            selectableCards.Add(cardInfo);
            index++;
        }
        state["cards"] = selectableCards;
        AddCardSelectionContext(state);

        // Already-selected cards (in the SelectedHandCardContainer)
        var selectedContainer = hand.GetNodeOrNull<Godot.Control>("%SelectedHandCardContainer");
        if (selectedContainer != null)
        {
            var selectedCards = new List<Dictionary<string, object?>>();
            var selectedHolders = FindAll<NSelectedHandCardHolder>(selectedContainer);
            int selIdx = 0;
            foreach (var holder in selectedHolders)
            {
                var card = holder.CardModel;
                if (card == null) continue;
                int handIndex = -1;
                var handCards = card.Owner.PlayerCombatState?.Hand.Cards;
                if (handCards != null)
                {
                    for (int position = 0; position < handCards.Count; position++)
                    {
                        if (ReferenceEquals(handCards[position], card))
                        {
                            handIndex = position;
                            break;
                        }
                    }
                }
                if (handIndex < 0)
                    throw new InvalidOperationException("Selected Hand card is absent from its combat Hand pile.");
                var selectedInfo = BuildCardState(card, handIndex);
                // index addresses the selected UI container; hand_index names
                // the physical card in player.hand, including identical copies.
                selectedInfo["index"] = selIdx;
                selectedInfo["hand_index"] = handIndex;
                selectedCards.Add(selectedInfo);
                selIdx++;
            }
            if (selectedCards.Count > 0)
                state["selected_cards"] = selectedCards;
        }

        // Confirm button state
        var confirmBtn = hand.GetNodeOrNull<NConfirmButton>("%SelectModeConfirmButton");
        state["can_confirm"] = confirmBtn?.IsEnabled ?? false;

        return state;
    }

    private static Dictionary<string, object?> BuildRelicSelectState(NChooseARelicSelection screen, RunState runState)
    {
        var state = new Dictionary<string, object?>();

        state["prompt"] = "Choose a relic.";

        var relicHolders = FindAll<NRelicBasicHolder>(screen);
        var relics = new List<Dictionary<string, object?>>();
        int index = 0;
        foreach (var holder in relicHolders)
        {
            var relic = holder.Relic?.Model;
            if (relic == null) continue;

            relics.Add(new Dictionary<string, object?>
            {
                ["index"] = index,
                ["id"] = relic.Id.Entry,
                ["name"] = SafeGetText(() => relic.Title),
                ["description"] = SafeGetText(() => relic.DynamicDescription),
                ["rarity"] = relic.Rarity.ToString(),
                ["keywords"] = BuildHoverTips(relic.HoverTipsExcludingRelic)
            });
            index++;
        }
        state["relics"] = relics;

        var skipButton = screen.GetNodeOrNull<NClickableControl>("SkipButton");
        state["can_skip"] = skipButton?.IsEnabled == true && skipButton.Visible;

        return state;
    }

    private static Dictionary<string, object?> BuildCrystalSphereState(NCrystalSphereScreen screen, RunState runState)
    {
        var state = new Dictionary<string, object?>();

        var instructionsTitle = screen.GetNodeOrNull<Godot.Control>("%InstructionsTitle");
        if (instructionsTitle != null)
        {
            var textVariant = instructionsTitle.Get("text");
            if (textVariant.VariantType != Godot.Variant.Type.Nil)
                state["instructions_title"] = StripRichTextTags(textVariant.AsString());
        }

        var instructionsDescription = screen.GetNodeOrNull<Godot.Control>("%InstructionsDescription");
        if (instructionsDescription != null)
        {
            var textVariant = instructionsDescription.Get("text");
            if (textVariant.VariantType != Godot.Variant.Type.Nil)
                state["instructions_description"] = StripRichTextTags(textVariant.AsString());
        }

        var cells = FindAll<NCrystalSphereCell>(screen);
        state["grid_width"] = cells.Count > 0 ? cells.Max(c => c.Entity.X) + 1 : 0;
        state["grid_height"] = cells.Count > 0 ? cells.Max(c => c.Entity.Y) + 1 : 0;

        var cellStates = new List<Dictionary<string, object?>>();
        var clickableCells = new List<Dictionary<string, object?>>();
        foreach (var cell in cells.OrderBy(c => c.Entity.Y).ThenBy(c => c.Entity.X))
        {
            var cellState = new Dictionary<string, object?>
            {
                ["x"] = cell.Entity.X,
                ["y"] = cell.Entity.Y,
                ["is_hidden"] = cell.Entity.IsHidden,
                ["is_clickable"] = cell.Entity.IsHidden && cell.Visible,
                ["is_highlighted"] = cell.Entity.IsHighlighted,
                ["is_hovered"] = cell.Entity.IsHovered
            };

            if (!cell.Entity.IsHidden && cell.Entity.Item != null)
            {
                cellState["item_type"] = cell.Entity.Item.GetType().Name;
                cellState["is_good"] = cell.Entity.Item.IsGood;
            }

            cellStates.Add(cellState);
            if (cell.Entity.IsHidden && cell.Visible)
            {
                clickableCells.Add(new Dictionary<string, object?>
                {
                    ["x"] = cell.Entity.X,
                    ["y"] = cell.Entity.Y
                });
            }
        }
        state["cells"] = cellStates;
        state["clickable_cells"] = clickableCells;

        var revealedItems = new List<Dictionary<string, object?>>();
        foreach (var item in cells
                     .Where(c => !c.Entity.IsHidden && c.Entity.Item != null)
                     .Select(c => c.Entity.Item!)
                     .Distinct())
        {
            revealedItems.Add(new Dictionary<string, object?>
            {
                ["item_type"] = item.GetType().Name,
                ["x"] = item.Position.X,
                ["y"] = item.Position.Y,
                ["width"] = item.Size.X,
                ["height"] = item.Size.Y,
                ["is_good"] = item.IsGood
            });
        }
        state["revealed_items"] = revealedItems;

        var bigButton = screen.GetNodeOrNull<Godot.Control>("%BigDivinationButton");
        var smallButton = screen.GetNodeOrNull<Godot.Control>("%SmallDivinationButton");
        bool bigVisible = bigButton?.Visible == true;
        bool smallVisible = smallButton?.Visible == true;
        bool bigActive = bigButton?.GetNodeOrNull<Godot.Control>("%Outline")?.Visible == true;
        bool smallActive = smallButton?.GetNodeOrNull<Godot.Control>("%Outline")?.Visible == true;

        state["tool"] = bigActive ? "big" : smallActive ? "small" : "none";
        state["can_use_big_tool"] = bigVisible;
        state["can_use_small_tool"] = smallVisible;

        var divinationsLeft = screen.GetNodeOrNull<Godot.Control>("%DivinationsLeft");
        if (divinationsLeft != null)
        {
            var textVariant = divinationsLeft.Get("text");
            if (textVariant.VariantType != Godot.Variant.Type.Nil)
                state["divinations_left_text"] = StripRichTextTags(textVariant.AsString());
        }

        state["can_proceed"] = FindCrystalSphereProceedButton(screen) != null;

        var minigame = BuildCrystalSphereTrace(screen);
        if (minigame != null)
            state["minigame"] = minigame;

        return state;
    }

    // True while a treasure room is loaded and still has something to do: an
    // unopened chest, or a relic left to pick. Side-effect-free (unlike
    // BuildTreasureState, which auto-opens the chest) so it can safely gate the
    // state-type decision. Used to report "treasure" over a lingering-visible map
    // without deadlocking once the chest is opened and relics are taken.
    private static bool TreasureHasPendingAction()
    {
        var treasureUI = FindFirst<NTreasureRoom>(
            ((Godot.SceneTree)Godot.Engine.GetMainLoop()).Root);
        if (treasureUI == null)
            return false;

        // Chest not yet opened.
        var chestButton = treasureUI.GetNodeOrNull<NClickableControl>("Chest");
        if (chestButton is { IsEnabled: true })
            return true;

        // A relic is still available to pick.
        var relicCollection = treasureUI.GetNodeOrNull<NTreasureRoomRelicCollection>("%RelicCollection");
        if (relicCollection?.Visible == true)
        {
            return FindAll<NTreasureRoomRelicHolder>(relicCollection)
                .Any(h => h.IsEnabled && h.Visible);
        }

        return false;
    }

    private static Dictionary<string, object?> BuildTreasureState(TreasureRoom treasureRoom, RunState runState)
    {
        var state = new Dictionary<string, object?>();

        var treasureUI = FindFirst<NTreasureRoom>(
            ((Godot.SceneTree)Godot.Engine.GetMainLoop()).Root);

        if (treasureUI == null)
        {
            state["message"] = "Treasure room loading...";
            return state;
        }

        // Auto-open chest if not yet opened
        var chestButton = treasureUI.GetNodeOrNull<NClickableControl>("Chest");
        if (chestButton is { IsEnabled: true })
        {
            chestButton.ForceClick();
            state["message"] = "Opening chest...";
            return state;
        }

        // Show relics available for picking
        var relicCollection = treasureUI.GetNodeOrNull<NTreasureRoomRelicCollection>("%RelicCollection");
        if (relicCollection?.Visible == true)
        {
            var holders = FindAll<NTreasureRoomRelicHolder>(relicCollection)
                .Where(h => h.IsEnabled && h.Visible)
                .ToList();

            var relics = new List<Dictionary<string, object?>>();
            int index = 0;
            foreach (var holder in holders)
            {
                var relic = holder.Relic?.Model;
                if (relic == null) continue;
                relics.Add(new Dictionary<string, object?>
                {
                    ["index"] = index,
                    ["id"] = relic.Id.Entry,
                    ["name"] = SafeGetText(() => relic.Title),
                    ["description"] = SafeGetText(() => relic.DynamicDescription),
                    ["rarity"] = relic.Rarity.ToString(),
                    ["keywords"] = BuildHoverTips(relic.HoverTipsExcludingRelic)
                });
                index++;
            }
            state["relics"] = relics;
        }

        state["can_proceed"] = treasureUI.ProceedButton?.IsEnabled ?? false;

        return state;
    }

    private static string GetRewardTypeName(Reward reward) => reward switch
    {
        GoldReward => "gold",
        PotionReward => "potion",
        RelicReward => "relic",
        CardReward => "card",
        SpecialCardReward => "special_card",
        CardRemovalReward => "card_removal",
        _ => reward.GetType().Name.ToLower()
    };

    private static List<Dictionary<string, object?>> BuildPowersState(Creature creature)
    {
        var powers = new List<Dictionary<string, object?>>();
        foreach (var power in creature.Powers)
        {
            // The planner needs every power instance, including hidden tracker
            // powers. Identity, lifecycle state, and instance links are read
            // without touching localization so a broken hover tip cannot erase
            // mechanically relevant state.
            var entry = new Dictionary<string, object?>
            {
                ["id"] = power.Id.Entry,
                ["amount"] = power.Amount,
                ["display_amount"] = power.DisplayAmount,
                ["amount_on_turn_start"] = power.AmountOnTurnStart,
                ["skip_next_duration_tick"] = power.SkipNextDurationTick,
                ["type"] = power.TypeForCurrentAmount.ToString(),
                ["instance_type"] = power.InstanceType.ToString(),
                ["applier_combat_id"] = power.Applier?.CombatId,
                ["target_combat_id"] = power.Target?.CombatId,
                ["is_visible"] = power.IsVisible,
                ["vars"] = power.DynamicVars.ToDictionary(
                    pair => pair.Key,
                    pair => (object?)new Dictionary<string, object?>
                    {
                        ["base"] = pair.Value.BaseValue,
                        ["enchanted"] = pair.Value.EnchantedValue,
                        ["preview"] = pair.Value.PreviewValue,
                        ["rendered"] = pair.Value.ToString()
                    }),
                ["runtime"] = BuildPowerRuntimeState(power)
            };
            powers.Add(entry);

            // Localization and hover tips are advisory. Keep the exact power
            // instance above even when game UI code throws mid-transition.
            try
            {
                var allTips = power.HoverTips.ToList();
                string? resolvedDesc = null;
                var extraTips = new List<IHoverTip>();
                foreach (var tip in allTips)
                {
                    if (tip.Id == power.Id.ToString())
                    {
                        if (tip is HoverTip ht && ht.Description != null)
                            resolvedDesc = StripRichTextTags(ht.Description);
                    }
                    else
                    {
                        extraTips.Add(tip);
                    }
                }
                resolvedDesc ??= SafeGetText(() => power.SmartDescription);

                entry["name"] = SafeGetText(() => power.Title);
                entry["description"] = resolvedDesc;
                entry["keywords"] = BuildHoverTips(extraTips);
            }
            catch { /* retain the exact mechanical fields already added */ }
        }
        return powers;
    }

    private static Dictionary<string, object?> BuildPowerRuntimeState(PowerModel power)
    {
        var runtime = new Dictionary<string, object?>();
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);

        // Concrete and intermediate power classes contain state such as
        // counters, selected cards, and facing. Base PowerModel lifecycle state
        // is exported explicitly by BuildPowersState and is not duplicated.
        for (Type? type = power.GetType(); type != null && type != typeof(PowerModel); type = type.BaseType)
        {
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (field.IsStatic || field.IsLiteral)
                    continue;
                runtime[field.Name] = SerializePowerRuntimeValue(field.GetValue(power), seen, 0);
            }
        }

        // PowerModel owns each subclass's InitInternalData result in a private
        // field, so it must be read from the base class explicitly.
        var internalDataField = typeof(PowerModel).GetField("_internalData", BindingFlags.Instance | BindingFlags.NonPublic);
        runtime["_internalData"] = SerializePowerRuntimeValue(internalDataField?.GetValue(power), seen, 0);
        return runtime;
    }

    private static object? SerializePowerRuntimeValue(object? value, HashSet<object> seen, int depth)
    {
        if (value == null)
            return null;
        if (value is string or bool or byte or sbyte or short or ushort or int or uint or long or ulong
            or float or double or decimal)
            return value;
        if (value is Enum enumValue)
            return enumValue.ToString();
        if (value is Creature creature)
            return new Dictionary<string, object?> { ["kind"] = "creature", ["combat_id"] = creature.CombatId };
        if (value is CardPlay cardPlay)
            return new Dictionary<string, object?>
            {
                ["kind"] = "card_play",
                ["play_id"] = GetCardPlayIdentity(cardPlay),
                ["card"] = BuildCardInfo(cardPlay.Card),
                ["play_index"] = cardPlay.PlayIndex,
                ["play_count"] = cardPlay.PlayCount
            };
        if (value is CardModel card)
        {
            var cardState = BuildCardInfo(card);
            cardState["kind"] = "card";
            cardState["pile"] = card.Pile?.Type.ToString();
            cardState["play_index"] = card.CurrentPlayIndex;
            // A stolen combat face can have temporary upgrades/costs. Only the
            // independently saved DeckVersion is the eventual fixed reward.
            cardState["deck_version"] = card.DeckVersion == null ? null : BuildCardInfo(card.DeckVersion);
            return cardState;
        }
        if (value is AbstractModel model)
            return new Dictionary<string, object?> { ["kind"] = "model", ["id"] = model.Id.Entry };
        if (depth >= 5 || !seen.Add(value))
            return new Dictionary<string, object?> { ["kind"] = "reference", ["type"] = value.GetType().FullName };

        if (value is IDictionary dictionary)
        {
            var entries = new List<Dictionary<string, object?>>();
            foreach (DictionaryEntry pair in dictionary)
            {
                entries.Add(new Dictionary<string, object?>
                {
                    ["key"] = SerializePowerRuntimeValue(pair.Key, seen, depth + 1),
                    ["value"] = SerializePowerRuntimeValue(pair.Value, seen, depth + 1)
                });
            }
            return entries;
        }
        if (value is IEnumerable enumerable)
        {
            var items = new List<object?>();
            foreach (var item in enumerable)
                items.Add(SerializePowerRuntimeValue(item, seen, depth + 1));
            return items;
        }

        var result = new Dictionary<string, object?> { ["kind"] = "object", ["type"] = value.GetType().FullName };
        foreach (var field in value.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
        {
            if (!field.IsStatic && !field.IsLiteral)
                result[field.Name] = SerializePowerRuntimeValue(field.GetValue(value), seen, depth + 1);
        }
        return result;
    }

    private static List<Dictionary<string, object?>> BuildPetsState(Player player)
    {
        var pets = new List<Dictionary<string, object?>>();
        var combatState = player.PlayerCombatState;
        if (combatState == null) return pets;

        // Check Osty specifically (Byrdpip/PaelsLegion are cosmetic with no real combat state)
        var osty = combatState.GetPet<Osty>();
        if (osty != null)
        {
            pets.Add(new Dictionary<string, object?>
            {
                ["id"] = osty.Monster?.Id.Entry ?? "OSTY",
                ["combat_id"] = osty.CombatId,
                ["name"] = SafeGetText(() => osty.Monster?.Title) ?? "Otsy",
                ["alive"] = osty.IsAlive,
                ["hp"] = osty.CurrentHp,
                ["max_hp"] = osty.MaxHp,
                ["block"] = osty.Block,
                ["status"] = BuildPowersState(osty)
            });
        }

        return pets;
    }
}
