using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Skyrim;

namespace RacialDialoguePatcher.Core;

// ═══════════════════════════════════════════════════════════════════════════════
// ConditionBuilder.cs
//
// Constructs Skyrim CTDA (condition) records for the patcher.
//
// Skyrim condition OR logic
// ─────────────────────────
// Conditions are ANDed by default.  To OR a group, set the OR flag on every
// condition in the group EXCEPT the last one.  The engine evaluates:
//
//   (cond0 OR cond1 OR cond2) AND cond3 AND ...
//
// We use this to cover a race + its vampire variant:
//   GetPCIsRace(KhajiitRace) == 1  [OR]
//   GetPCIsRace(KhajiitRaceVampire) == 1        ← positive gate: pass if either
//
// The negative (exclusion) gate does NOT use OR — all variants must be absent:
//   GetPCIsRace(KhajiitRace) == 0  [AND]
//   GetPCIsRace(KhajiitRaceVampire) == 0        ← vanilla gate: pass only if neither
// ═══════════════════════════════════════════════════════════════════════════════
public static class ConditionBuilder
{
    // ─────────────────────────────────────────────────────────────────────────
    // Public API
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Builds the positive condition group for a racial mod entry.
    /// Reads as: "player IS (KhajiitRace OR KhajiitRaceVampire OR …)".
    /// The last condition in the list has no OR flag; all prior ones do.
    /// </summary>
    public static IReadOnlyList<Condition> BuildPositiveConditions(RacialModEntry entry)
    {
        var races   = entry.Condition.AllRaceFormKeys().ToList();
        var result  = new List<Condition>(races.Count);

        for (int i = 0; i < races.Count; i++)
        {
            var cond = MakeIsRaceCondition(races[i], positive: true);
            if (i < races.Count - 1)
                ((ConditionFloat)cond).Flags |= Condition.Flag.OR;
            result.Add(cond);
        }

        return result;
    }

    /// <summary>
    /// Builds the negative condition group for a racial mod entry.
    /// Reads as: "player is NOT KhajiitRace AND NOT KhajiitRaceVampire AND …".
    /// All conditions are ANDed (default; no OR flag).
    /// </summary>
    public static IReadOnlyList<Condition> BuildNegativeConditions(RacialModEntry entry)
    {
        return entry.Condition.AllRaceFormKeys()
            .Select(fk => MakeIsRaceCondition(fk, positive: false))
            .ToList();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Private helpers
    // ─────────────────────────────────────────────────────────────────────────

    private static Condition MakeIsRaceCondition(FormKey raceFormKey, bool positive)
    {
        // GetPCIsRace returns 1.0 if the player's race matches, 0.0 otherwise.
        // positive=true  → == 1.0  (player IS this race)
        // positive=false → == 0.0  (player is NOT this race)
        return new ConditionFloat
        {
            CompareOperator = CompareOperator.EqualTo,
            ComparisonValue = positive ? 1.0f : 0.0f,

            // GetPCIsRaceConditionData is Mutagen's typed wrapper for the
            // GetPCIsRace function (function index 0x01AD / 429 in the CK).
            //
            // If your Mutagen version does not have GetPCIsRaceConditionData,
            // replace the Data assignment with:
            //
            //   Data = new FunctionConditionData
            //   {
            //       Function           = Condition.Function.GetPCIsRace,
            //       ParameterOneRecord = new FormLink<ISkyrimMajorRecordGetter>(raceFormKey),
            //   }
            Data = new GetPCIsRaceConditionData
            {
                Race = new FormLink<IRaceGetter>(raceFormKey),
            },
        };
    }

    // ─── Extension point: keyword / global-variable conditions ────────────────
    //
    // TODO: When supporting Dragonborn alt-start (PlayerIsActualDragonborn keyword)
    // or an MCM GlobalVariable toggle, add methods here:
    //
    //   public static IReadOnlyList<Condition> BuildPositiveKeywordConditions(FormKey kw)
    //   {
    //       return new[]
    //       {
    //           new ConditionFloat
    //           {
    //               CompareOperator = CompareOperator.EqualTo,
    //               ComparisonValue = 1.0f,
    //               Data = new HasKeywordConditionData
    //               {
    //                   Keyword = new FormLink<IKeywordGetter>(kw),
    //               },
    //           }
    //       };
    //   }
    //
    //   public static IReadOnlyList<Condition> BuildGlobalVariableConditions(
    //       FormKey globalFormKey, float threshold, bool positive) { … }
    //
    // Remember to update RacialModConfig.cs to add the config class for each
    // new condition type, and update this builder to dispatch on config type.
    // ──────────────────────────────────────────────────────────────────────────
}
