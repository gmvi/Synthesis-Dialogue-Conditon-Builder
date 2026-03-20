using Mutagen.Bethesda.Plugins;

namespace RacialDialoguePatcher.Core;

// ═══════════════════════════════════════════════════════════════════════════════
// RacialModConfig.cs
//
// Data model for one "racial dialogue mod" entry in Settings.
//
// Architecture note
// ─────────────────
// A RacialModEntry describes a mod that replaces player-facing dialogue text for
// a specific in-game condition (typically a race).  The patcher treats each
// entry independently: it finds every DIAL record the entry's plugin (and any
// of its dependent patches) overrides, then builds a conditional INFO chain so
// the racial text only fires when the condition passes.
//
// To add a new racial/condition mod later, add a new RacialModEntry to Settings
// with an appropriate RaceConditionConfig.  No changes to patcher logic required.
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Describes one condition-gated dialogue replacement mod and the plugins
/// that belong to it.
/// </summary>
public class RacialModEntry
{
    /// <summary>
    /// Primary plugin filename, e.g. "BA_KhajiitSpeakRedux_MAIN.esp".
    /// Any plugin in the load order that lists this as a master is
    /// automatically treated as a dependent patch and brought into scope.
    /// </summary>
    public string PluginName { get; set; } = string.Empty;

    /// <summary>Human-readable label used in console/log output only.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// Lower values are inserted earlier (higher priority) in the INFO condition
    /// chain.  For mutually exclusive races this rarely matters; it becomes
    /// important if you ever add overlapping conditions.
    /// </summary>
    public int Priority { get; set; } = 10;

    /// <summary>
    /// The Skyrim condition that gates this mod's dialogue.
    /// Positive form: "player must match". Negative form: "player must NOT match".
    /// Both are emitted by ConditionBuilder.
    /// </summary>
    public RaceConditionConfig Condition { get; set; } = new();
}

/// <summary>
/// A GetPCIsRace-based gate covering a base race and its vampire variants.
///
/// Vampire and werewolf characters keep their underlying race record, so
/// KhajiitRaceVampire still satisfies GetPCIsRace(KhajiitRace) == 0 — we must
/// explicitly list the vampire FormKey to catch them.
///
/// Werewolf form is NOT a separate race record in vanilla; a werewolf Khajiit
/// retains KhajiitRace, so no extra entry is needed for werewolves.
/// </summary>
public class RaceConditionConfig
{
    /// <summary>
    /// Base race FormKey.
    ///   Khajiit  = "013745:Skyrim.esm"
    ///   Argonian = "013740:Skyrim.esm"  (reserved, see Settings.cs)
    /// </summary>
    public FormKey PrimaryRaceFormKey { get; set; }

    /// <summary>
    /// Vampire (and any other) variants that should be treated identically.
    ///   KhajiitRaceVampire  = "0A82B9:Skyrim.esm"
    ///   ArgonianRaceVampire = "0A82B8:Skyrim.esm"  (reserved)
    ///
    /// The patcher ORs these with PrimaryRaceFormKey so any one matching race
    /// is sufficient to trigger the racial dialogue.
    /// </summary>
    public List<FormKey> VampireRaceFormKeys { get; set; } = new();

    /// <summary>Returns PrimaryRaceFormKey followed by all VampireRaceFormKeys.</summary>
    public IEnumerable<FormKey> AllRaceFormKeys()
    {
        yield return PrimaryRaceFormKey;
        foreach (var fk in VampireRaceFormKeys)
            yield return fk;
    }
}

// ─── Extension point: non-race conditions ─────────────────────────────────────
//
// TODO: When you want to support keyword-based conditions (e.g. an Alternate Start
// mod that sets a "PlayerIsActualDragonborn" keyword, or Immersive Player Dialogue
// which applies unconditionally to all races), add a new config class here:
//
//   public class KeywordConditionConfig
//   {
//       public FormKey KeywordFormKey { get; set; }
//   }
//
// Then update ConditionBuilder.BuildPositiveConditions / BuildNegativeConditions
// to dispatch on the config type.
//
// For Immersive Player Dialogue specifically — which replaces some lines for *all*
// players regardless of race — the correct model is different: IPD should lower the
// "baseline" text rather than add a new branch.  The intended approach is:
//   1. Add IPD to Constants.AllBuiltinBaseline (so its text becomes the fallback).
//   2. Do NOT register IPD as a RacialModEntry.
// This way, IPD's rewrites propagate into the vanilla fallback branch automatically.
// ──────────────────────────────────────────────────────────────────────────────
