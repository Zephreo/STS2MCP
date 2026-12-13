using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Events.Custom;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;

namespace STS2_MCP;

/// <summary>
/// Keeps a map that opens over a room the run has not finished from wedging the run.
///
/// <para>Since v0.111, <c>NOverlayStack.Push</c> hides a screen the moment it is pushed when the
/// stack is "covered" (the map is open, or a capstone screen is in use), and only
/// <c>ShowOverlays</c>, which the map's <c>Closed</c> signal drives, shows it again. A selection
/// opened while the map is up therefore stays invisible until something closes the map. The mod's
/// grid builder then reports nothing actionable (its grid, preview and buttons are all hidden),
/// and a client that waits for the screen waits forever.</para>
///
/// <para>The map reaches that position through a proceed that belongs to a room the run has
/// already left. Observed live with the SpeedX workshop mod's AutoProceed: it schedules a click on
/// a finished room's Proceed button and fires it seconds later, after the bot has travelled on.
/// <c>NRestSiteRoom.OnProceedButtonReleased</c> on the rest site the run left, and the static
/// <c>NEventRoom.Proceed</c> for an event it left, each opened the map over the NEXT room; the
/// bot's Smith then pushed an upgrade grid nobody could see, at Act 1 floor 13.</para>
///
/// <para>Two guards, so the run survives with or without such a mod. A proceed from a room or
/// overlay that is no longer current, or one that arrives while the run is between rooms, is
/// ignored: nothing the game itself does sends either, so this only ever removes a stray click. The static event proceed cannot say which event it is for, so
/// it is ignored only when no event room is current at all; a stray one landing in the NEXT event
/// is caught by the second guard, which closes a map covering a selection the run is waiting on
/// (singleplayer only, and never during travel, when the overlay stack is being cleared anyway).
/// Closing the map is what re-shows the selection: <c>Close</c> emits <c>Closed</c>, and
/// <c>ShowOverlays</c> calls the top screen's <c>AfterOverlayShown</c>, which sets it visible in the
/// same frame.</para>
/// </summary>
public static partial class McpMod
{
    /// <summary>
    /// Whether the run is between rooms: a map travel or a loading transition is resolving.
    /// </summary>
    /// <remarks>
    /// No proceed is legitimate then; the player cannot click one while the game loads. This is
    /// also the window the room test below cannot see: <c>EnterMapPointInternal</c> clears the
    /// screens (closing the map) and only later swaps the room scene, so a stale Proceed fired in
    /// between still finds its own room "current" and reopens the map over the room about to
    /// load. Observed live: SpeedX's rest-site Proceed fired between the travel's
    /// <c>loading+</c> and <c>loading-</c>. <c>IsTraveling</c> is reset when the room has been
    /// entered (<c>RunManager.EnterMapPointInternal</c>), and the loading flag when the transition's
    /// <c>NetLoadingHandle</c> is disposed.
    /// </remarks>
    private static bool ProceedArrivesMidTransition()
        => IsRunTransitionInFlight() || NMapScreen.Instance is { IsTraveling: true };

    /// <summary>Whether <paramref name="node" /> belongs to the room or overlay the run is in now.</summary>
    /// <remarks>
    /// With no run node to compare against there is nothing to call stale, so the proceed is let
    /// through: these guards only ever remove a click that provably belongs elsewhere.
    /// </remarks>
    private static bool BelongsToCurrentRoom(Node? node)
    {
        var run = NRun.Instance;
        if (run == null || node == null)
            return true;
        if (!GodotObject.IsInstanceValid(node) || !node.IsInsideTree())
            return false;
        if (ReferenceEquals(node.GetParent(), NOverlayStack.Instance))
            return true;
        Node? room = (Node?)run.RestSiteRoom ?? (Node?)run.TreasureRoom ?? (Node?)run.MerchantRoom
            ?? (Node?)run.EventRoom ?? (Node?)run.MapRoom;
        return room != null && (ReferenceEquals(room, node) || room.IsAncestorOf(node));
    }

    [HarmonyPatch]
    private static class StaleRoomProceedGuard
    {
        // Resolved by name so a rename upstream leaves that one guard unapplied rather than
        // throwing out of PatchAll, which would take every other patch in the mod with it.
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var targets = new (System.Type Type, string Name)[]
            {
                (typeof(NRestSiteRoom), "OnProceedButtonReleased"),
                (typeof(NTreasureRoom), "OnProceedButtonReleased"),
                (typeof(NMerchantRoom), "HideScreen"),
                (typeof(NFakeMerchant), "HideScreen"),
                (typeof(NRewardsScreen), "OnProceedButtonPressed"),
            };
            foreach (var (type, name) in targets)
            {
                var method = AccessTools.DeclaredMethod(type, name);
                if (method == null)
                {
                    GD.Print($"[STS2 MCP] {type.Name}.{name} not found - its stale-proceed guard is inactive");
                    continue;
                }
                yield return method;
            }
        }

        private static bool Prefix(object __instance, MethodBase __originalMethod)
        {
            bool midTransition = ProceedArrivesMidTransition();
            if (!midTransition && BelongsToCurrentRoom(__instance as Node))
                return true;
            GD.Print($"[STS2 MCP] Ignored {__originalMethod.DeclaringType?.Name}.{__originalMethod.Name} "
                + (midTransition ? "while the run is between rooms" : "from a room the run has already left"));
            return false;
        }
    }

    [HarmonyPatch]
    private static class StaleEventProceedGuard
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var method = AccessTools.DeclaredMethod(typeof(NEventRoom), "Proceed");
            if (method == null)
            {
                GD.Print("[STS2 MCP] NEventRoom.Proceed not found - its stale-proceed guard is inactive");
                yield break;
            }
            yield return method;
        }

        // Every caller the game has is an event option (an Ancient's PROCEED among them), which
        // only exists while an event room is the current room.
        private static bool Prefix(ref Task __result)
        {
            var run = NRun.Instance;
            bool midTransition = ProceedArrivesMidTransition();
            if (run == null || (!midTransition && run.EventRoom != null))
                return true;
            GD.Print("[STS2 MCP] Ignored NEventRoom.Proceed "
                + (midTransition ? "while the run is between rooms" : "with no event room current"));
            __result = Task.CompletedTask;
            return false;
        }
    }

    /// <summary>
    /// Closes a map that covers a selection the run is waiting on, so the selection is shown again.
    /// Called on the main thread before a run's state is built; does nothing in multiplayer.
    /// </summary>
    /// <remarks>
    /// Only the three pending-selection screens qualify: each is removed from the overlay stack once
    /// answered, so being on top means the run cannot advance until it is answered, and the map
    /// cannot travel from an unfinished room in the meantime. The answered screens that legitimately
    /// linger under the map (rewards, card reward, Crystal Sphere) are deliberately not touched.
    /// </remarks>
    private static void CloseStrayMapOverPendingSelection()
    {
        if (IsMultiplayerRun())
            return;
        var map = NMapScreen.Instance;
        if (map == null || !map.IsOpen || map.IsTraveling)
            return;
        var top = NOverlayStack.Instance?.Peek();
        if (top is not (NCardGridSelectionScreen or NChooseACardSelectionScreen or NChooseABundleSelectionScreen))
            return;
        if (top is CanvasItem screen && IsNodeVisible(screen))
            return;
        GD.Print($"[STS2 MCP] Closed a map covering a pending {top.GetType().Name}");
        map.Close();
    }
}
