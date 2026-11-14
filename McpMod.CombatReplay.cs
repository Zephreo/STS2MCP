using System;
using System.IO;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer.Replay;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Runs;

namespace STS2_MCP;

public static partial class McpMod
{
    private const string CombatReplayArchiveVariable = "STS2_MCP_RECORD_COMBAT_REPLAYS";
    private static string? _combatReplayArchiveDirectory;

    private readonly record struct CombatReplayLocation(int Act, int Floor, bool CleaningUp);

    private static void TryInstallCombatReplayRecorder()
    {
        if (System.Environment.GetEnvironmentVariable(CombatReplayArchiveVariable) != "1")
            return;

        try
        {
            var writerType = typeof(CombatReplayWriter);
            var writeReplay = AccessTools.DeclaredMethod(writerType, nameof(CombatReplayWriter.WriteReplay),
                new[] { typeof(string), typeof(bool) });
            if (writeReplay?.ReturnType != typeof(void)
                || AccessTools.DeclaredField(writerType, "_replay")?.FieldType != typeof(CombatReplay)
                || AccessTools.DeclaredField(writerType, "_writer")?.FieldType != typeof(PacketWriter))
            {
                GD.PrintErr("[STS2 MCP] Combat replay archiving unavailable: native replay writer bindings changed");
                return;
            }

            string directory = ProjectSettings.GlobalizePath("user://sts2_mcp/combat-replays");
            Directory.CreateDirectory(directory);
            new Harmony("com.sts2mcp.combat-replay").Patch(writeReplay,
                prefix: new HarmonyMethod(typeof(McpMod), nameof(BeforeNativeReplayWrite)),
                postfix: new HarmonyMethod(typeof(McpMod), nameof(AfterNativeReplayWrite)));
            _combatReplayArchiveDirectory = directory;
            GD.Print($"[STS2 MCP] Archiving native combat replays in {directory}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[STS2 MCP] Combat replay archiving unavailable: {ex.Message}");
        }
    }

    // The fourth underscore belongs to the native field name. Capture metadata
    // before WriteReplay can clear _replay when the game closes the recording.
    private static void BeforeNativeReplayWrite(CombatReplayWriter __instance,
        CombatReplay? ____replay, out CombatReplayLocation? __state)
    {
        __state = null;
        try
        {
            if (_combatReplayArchiveDirectory == null || !__instance.IsEnabled || ____replay == null
                || (____replay.events.Count == 0 && ____replay.checksumData.Count == 0))
                return;

            var run = ____replay.serializableRun;
            __state = new CombatReplayLocation(run.CurrentActIndex + 1, run.FloorReached,
                RunManager.Instance.IsCleaningUp);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[STS2 MCP] Could not read native combat replay metadata: {ex.Message}");
        }
    }

    private static void AfterNativeReplayWrite(bool __runOriginal, bool stopRecording,
        PacketWriter ____writer, CombatReplayLocation? __state)
    {
        if (!__runOriginal || __state is not { } location || _combatReplayArchiveDirectory is not { } directory)
            return;

        try
        {
            // Copy the exact bytes the game already wrote. Re-serializing with
            // CombatReplay.Anonymized would consume extra draws from Rng.Chaotic.
            byte[] packet = ____writer.Buffer.AsSpan(0, ____writer.BytePosition).ToArray();
            string kind = location.CleaningUp ? "cleanup" : stopRecording ? "closed" : "snapshot";
            string name = FormattableString.Invariant(
                $"{DateTime.UtcNow:yyyyMMddTHHmmssfffffff'Z'}-a{location.Act}-f{location.Floor}-{kind}-{Guid.NewGuid():N}.mcr");
            string path = Path.Combine(directory, name);

            // The process can exit immediately after cleanup. Flush that packet
            // here, and keep archive I/O off the game thread during play.
            if (location.CleaningUp)
                WriteCombatReplayArchive(path, packet);
            else
                _ = Task.Run(() => WriteCombatReplayArchive(path, packet));
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[STS2 MCP] Could not capture native combat replay: {ex.Message}");
        }
    }

    private static void WriteCombatReplayArchive(string path, byte[] packet)
    {
        try
        {
            // Publish only completed files so a partial write cannot masquerade
            // as a replay. The final path is unique across processes and runs.
            string pending = path + ".tmp";
            File.WriteAllBytes(pending, packet);
            File.Move(pending, path);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[STS2 MCP] Could not archive native combat replay: {ex.Message}");
        }
    }
}
