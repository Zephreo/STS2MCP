using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Unlocks;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs.History;
using System.Linq;
using MegaCrit.Sts2.Core.Runs;
using STS2_MCP;

const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
const BindingFlags methods = BindingFlags.Static | BindingFlags.NonPublic;
Console.WriteLine($"Game assembly SHA256: {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.IO.File.ReadAllBytes(typeof(RelicGrabBag).Assembly.Location)))}");
var bag = new RelicGrabBag();
var deques = (Dictionary<RelicRarity,List<RelicModel>>)typeof(RelicGrabBag).GetField("_deques",fields)!.GetValue(bag)!;
foreach (var rarity in new[] {RelicRarity.Common,RelicRarity.Uncommon,RelicRarity.Rare,RelicRarity.Shop})
    deques[rarity] = [];
var player = (Player)RuntimeHelpers.GetUninitializedObject(typeof(Player));
typeof(Player).GetField("<RelicGrabBag>k__BackingField",fields)!.SetValue(player,bag);
var export = typeof(McpMod).GetMethod("BuildRelicGrabBag",methods)!;
var result = (Dictionary<string,object?>?)export.Invoke(null,[player]);
if (result == null || !result.TryGetValue("mp_fallback",out var empty) || empty is not List<string> {Count:0})
    throw new Exception("An exhausted real game bag must export an explicit empty fallback queue");
var read = typeof(McpMod).GetMethod("ReadMpFallback",methods)!;
if (read.Invoke(null,[new object()]) != null)
    throw new Exception("Missing reflection data must stay unknown");
if (read.Invoke(null,[new UnreadableFallback()]) != null)
    throw new Exception("An unreadable relic identity must not masquerade as an exhausted queue");
// The same actual bag becomes unreadable if its private fallback queue is absent.
typeof(RelicGrabBag).GetField("_mpFallbackDequeue",fields)!.SetValue(bag,null);
if (export.Invoke(null,[player]) != null)
    throw new Exception("An unreadable fallback queue must refuse the whole bag export");
Console.WriteLine("3 real game relic bag export checks passed.");

if (ModManager.State == ModManagerState.None)
    typeof(ModManager).GetField("<State>k__BackingField",BindingFlags.NonPublic|BindingFlags.Static)!.SetValue(null,ModManagerState.Skipped);
ModelDb.Init();
// The exporter is read-only. Populate the exact source fields it observes,
// without constructing a player lifecycle that opens save files or Steam.
var run=(RunState)RuntimeHelpers.GetUninitializedObject(typeof(RunState));
typeof(RunState).GetField("_players",fields)!.SetValue(run,new List<Player>{player});
var history=new List<List<MapPointHistoryEntry>>();
typeof(RunState).GetField("_mapPointHistory",fields)!.SetValue(run,history);
typeof(RunState).GetProperty("Rng")!.SetValue(run,new RunRngSet("7"));
typeof(RunState).GetProperty("UnlockState")!.SetValue(run,UnlockState.all);
typeof(RunState).GetProperty("SharedRelicGrabBag")!.SetValue(run,new RelicGrabBag(refreshAllowed:true));
var originals=ModelDb.RelicPool<SharedRelicPool>().GetUnlockedRelics(UnlockState.all).ToList();
run.SharedRelicGrabBag.Populate(originals,run.Rng.UpFront);
var sharedExport=typeof(McpMod).GetMethod("BuildSharedRelicGrabBag",methods)!;
var rng=run.Rng.TreasureRoomRelics;
var counter=ReadSourceCounter(rng);
var snapshot=(Dictionary<string,object?>?)sharedExport.Invoke(null,[run]) ?? throw new Exception("A readable source shared bag requires a snapshot");
if (!Equals(snapshot["refresh_allowed"],true) || !Equals(snapshot["player_count"],1) || !Equals(snapshot["tutorial_first_chest"],false))
    throw new Exception("Shared snapshot metadata must match the actual run");
var original=(Dictionary<string,object?>)snapshot["original"]!;
foreach (var rarity in new[]{RelicRarity.Common,RelicRarity.Uncommon,RelicRarity.Rare,RelicRarity.Shop}) {
    var name=rarity.ToString().ToLowerInvariant();
    var expected=originals.Where(relic=>relic.Rarity==rarity).Select(relic=>relic.Id.Entry);
    var observed=original.TryGetValue(name,out var ids)?(List<string>)ids!:new List<string>();
    if (!observed.SequenceEqual(expected)) throw new Exception("Shared export must retain original source order");
}
var stream=(Dictionary<string,object?>)snapshot["rng"]!;
if (ReadSourceCounter(rng)!=counter || !Equals(stream["counter"],counter))
    throw new Exception("Observing the shared bag must not consume TreasureRoomRelics");
var loaded=RelicGrabBag.FromSerializable(run.SharedRelicGrabBag.ToSerializable());
typeof(RunState).GetProperty("SharedRelicGrabBag")!.SetValue(run,loaded);
snapshot=(Dictionary<string,object?>)sharedExport.Invoke(null,[run])!;
if (!Equals(snapshot["refresh_allowed"],false) || snapshot["original"]!=null)
    throw new Exception("A restored shared source bag cannot refresh");
typeof(RunState).GetProperty("UnlockState")!.SetValue(run,UnlockState.none);
snapshot=(Dictionary<string,object?>)sharedExport.Invoke(null,[run])!;
if (!Equals(snapshot["tutorial_first_chest"],true)) throw new Exception("First-profile treasure override must be exported");
history.Add(new List<MapPointHistoryEntry>{new() {MapPointType=MapPointType.Treasure,Rooms=new(){new() {RoomType=RoomType.Treasure}}}});
snapshot=(Dictionary<string,object?>)sharedExport.Invoke(null,[run])!;
if (!Equals(snapshot["tutorial_first_chest"],false)) throw new Exception("An entered treasure consumes the tutorial condition");
Console.WriteLine("9 real game shared treasure snapshot checks passed.");

static int ReadSourceCounter(Rng rng)
{
    var type = typeof(Rng);
    if (type.GetProperty("Counter")?.GetValue(rng) is int mainlineCounter)
        return mainlineCounter;
    if (type.GetField("_counter", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(rng)
        is int betaCounter)
        return betaCounter;
    throw new InvalidOperationException("The game RNG does not expose a readable counter");
}

sealed class UnreadableFallback
{
    internal readonly List<object> _mpFallbackDequeue = new() {new object()};
}
