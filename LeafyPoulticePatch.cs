using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;

namespace LeafyStart;

[HarmonyPatch(typeof(LeafyPoultice), nameof(LeafyPoultice.AfterObtained))]
internal static class LeafyPoulticePatch
{
    private static bool Prefix(LeafyPoultice __instance, ref Task __result)
    {
        var owner = __instance.Owner;
        if (!NeowPatch.IsEnabled(owner) || owner.RunState.CurrentRoom is not EventRoom { CanonicalEvent: Neow })
            return true;

        var basics = PileType.Deck.GetPile(owner).Cards
            .Where(card => card.Rarity == CardRarity.Basic && card.IsTransformable)
            .ToArray();
        var originals = new[]
            {
                basics.FirstOrDefault(card => card.Tags.Contains(CardTag.Strike)),
                basics.FirstOrDefault(card => card.Tags.Contains(CardTag.Defend))
            }
            .OfType<CardModel>()
            .Distinct()
            .ToArray();

        __result = ChooseAndTransform(__instance, originals);
        return false;
    }

    private static async Task ChooseAndTransform(LeafyPoultice relic, CardModel[] originals)
    {
        var owner = relic.Owner;
        IReadOnlyList<CardModel> accepted = Array.Empty<CardModel>();
        if (originals.Length > 0)
        {
            var pools = originals.Select(card => CardFactory.GetDefaultTransformationOptions(card, false).ToArray()).ToArray();
            var gameRng = owner.PlayerRng.Transformations;
            var previewRng = new Rng(gameRng.ToSerializable());

            CardModel Preview(CardModel canonical)
            {
                var card = canonical.ToMutable();
                card.Owner = owner;
                return card;
            }

            IReadOnlyList<CardModel> Roll()
            {
                return pools.Select(pool => Preview(previewRng.NextItem(pool)!)).ToArray();
            }

            var initial = Roll();
            // Only the ordinary opening draw advances the run's transformations stream.
            var afterOpeningRoll = previewRng.ToSerializable();
            var chosen = await LeafPicker.ChooseAsync(originals, initial, Roll,
                slot => pools[slot].Select(Preview).ToArray());
            if (chosen is null)
                throw new OperationCanceledException("The run closed before a card pair was accepted.");

            gameRng.LoadFromSerializable(afterOpeningRoll);
            accepted = chosen;
        }

        await CreatureCmd.LoseMaxHp(new ThrowingPlayerChoiceContext(), owner.Creature, relic.DynamicVars.MaxHp.BaseValue, null);
        var replacements = new List<CardTransformation>(originals.Length);
        for (int i = 0; i < originals.Length; i++)
        {
            var card = owner.RunState.CreateCard(accepted[i].CanonicalInstance, owner);
            replacements.Add(new CardTransformation(originals[i], card));
        }
        await CardCmd.Transform(replacements, null);
    }
}
