using Mutagen.Bethesda.Plugins;

namespace RacialDialoguePatcher.Core;

// ═══════════════════════════════════════════════════════════════════════════════
// Constants.cs
//
// The "baseline" plugin whitelist.
//
// Only DIAL records whose winning non-racial override comes from one of these
// plugins are processed.  Records from quest mods not covered here (and not
// patched by a registered racial mod) are left completely untouched — Khajiit
// players see the quest mod's own text, non-Khajiit see the same.  No data loss.
//
// To support a new quest mod that has a KSR patch, you do NOT need to add it
// here: the patcher auto-discovers KSR patches (dependent plugins) and treats
// the patch's origin mod as the baseline for those records.  See LoadOrderAnalyzer
// for the exact logic.
//
// Only add entries here if you want the mod's text to serve as the vanilla
// fallback even when it has NO racial dialogue patch.
// ═══════════════════════════════════════════════════════════════════════════════
public static class Constants
{
    // ── Official base game masters ─────────────────────────────────────────────
    public static readonly IReadOnlyList<ModKey> OfficialMasters = new[]
    {
        ModKey.FromFileName("Skyrim.esm"),
        ModKey.FromFileName("Update.esm"),
        ModKey.FromFileName("Dawnguard.esm"),
        ModKey.FromFileName("HearthFires.esm"),
        ModKey.FromFileName("Dragonborn.esm"),
    };

    // ── Free Creation Club content (shipped with SE / Anniversary Edition) ─────
    // These are available to all SE users and are treated as vanilla baseline.
    public static readonly IReadOnlyList<ModKey> FreeCreationClubContent = new[]
    {
        ModKey.FromFileName("ccBGSSSE001-Fish.esm"),         // Fishing
        ModKey.FromFileName("ccBGSSSE025-AdvDSGS.esm"),      // Saints & Seducers
        ModKey.FromFileName("ccBGSSSE037-Curios.esl"),       // Rare Curios
        ModKey.FromFileName("ccQDRSSE001-SurvivalMode.esl"), // Survival Mode
        // Add further free CC plugins here as Bethesda releases them.
    };

    // ── Widely-used unofficial patches ────────────────────────────────────────
    // Their bug-fixed text is considered the authoritative baseline, taking
    // priority over the raw game masters above.
    public static readonly IReadOnlyList<ModKey> UnnofficialPatches = new[]
    {
        ModKey.FromFileName("Unofficial Skyrim Special Edition Patch.esp"),
    };

    // ─── Extension point: Immersive Player Dialogue ───────────────────────────
    // TODO: When you want IPD's rewritten lines to become the new baseline for
    // ALL races (not just Khajiit), add its plugin key here:
    //
    //   ModKey.FromFileName("ImmersivePlayerDialogue.esp"),
    //
    // Load-order note: IPD must load AFTER USSEP and BEFORE any racial mod or its
    // patches for this to work correctly.  The patcher iterates in load order, so
    // "last baseline plugin wins" naturally picks up IPD's text.
    // ──────────────────────────────────────────────────────────────────────────

    /// <summary>All built-in baseline plugins in approximate load-order position.</summary>
    public static IEnumerable<ModKey> AllBuiltinBaseline =>
        OfficialMasters
        .Concat(FreeCreationClubContent)
        .Concat(UnnofficialPatches);
}
