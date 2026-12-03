using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;

namespace LeafyStart;

[HarmonyPatch(typeof(Neow), "GenerateInitialOptions")]
internal static class NeowPatch
{
    internal static bool IsEnabled(Player? owner) =>
        owner?.RunState is { GameMode: GameMode.Standard, IsCustomGame: false } run &&
        run.Modifiers.Count == 0 && run.Players.Count == 1 &&
        RunManager.Instance.NetService?.Type == NetGameType.Singleplayer;

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        // Neow draws one eligible downside, then builds both blessings around that choice.
        var draw = AccessTools.Method(typeof(Rng), nameof(Rng.NextItem), generics: [typeof(EventOption)]);
        var chooseDownside = AccessTools.Method(typeof(NeowPatch), nameof(ChooseDownside));
        var code = instructions.ToList();
        var drawInstruction = code.Single(instruction => instruction.Calls(draw));
        var drawIndex = code.IndexOf(drawInstruction);
        // Keep the branch labels on the first instruction of the replacement.
        drawInstruction.opcode = OpCodes.Ldarg_0;
        drawInstruction.operand = null;
        code.Insert(drawIndex + 1, new CodeInstruction(OpCodes.Call, chooseDownside));
        return code;
    }

    private static EventOption? ChooseDownside(Rng rng, IEnumerable<EventOption> eligible, Neow neow)
    {
        var rolled = rng.NextItem(eligible);
        if (!IsEnabled(neow.Owner))
            return rolled;

        return eligible.FirstOrDefault(option => option.Relic is LeafyPoultice) ?? rolled;
    }
}
