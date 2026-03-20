using Mutagen.Bethesda.Plugins;
using RacialDialoguePatcher.Core;

namespace RacialDialoguePatcher;

// ═══════════════════════════════════════════════════════════════════════════════
// Settings.cs
//
// Synthesis GUI-exposed settings for the patcher.
// These are serialised to settings.json and displayed as editable fields in the
// Synthesis pipeline runner.
// ═══════════════════════════════════════════════════════════════════════════════
public class Settings
{
    /// <summary>
    /// Ordered list of racial (or condition-gated) dialogue mods to integrate.
    ///
    /// Each entry describes one mod that replaces player dialogue for a specific
    /// condition.  Lower Priority values are inserted first in the INFO chain
    /// (and are therefore tested first by the engine).
    ///
    /// Any plugin that lists a registered mod as a master is automatically
    /// considered a dependent patch and brought into scope — you do not need to
    /// list quest-mod patches here manually.
    /// </summary>
    public List<RacialModEntry> RacialMods { get; set; } = new()
    {
        // ────────────────────────────────────────────────────────────────────
        // Khajiit Speak Redux
        // Nexus: https://www.nexusmods.com/skyrimspecialedition/mods/37197
        // Rewrites player dialogue lines into Khajiit dialect (third person,
        // "this one", "Khajiit will…", etc.).
        // ────────────────────────────────────────────────────────────────────
        new RacialModEntry
        {
            PluginName = "BA_KhajiitSpeakRedux_MAIN.esp",
            Label      = "Khajiit Speak Redux",
            Priority   = 10,
            Condition  = new RaceConditionConfig
            {
                // KhajiitRace         — Skyrim.esm 0x00013745
                // KhajiitRaceVampire  — Skyrim.esm 0x000A82B9
                // Werewolf form uses the base race record, no extra entry needed.
                PrimaryRaceFormKey  = FormKey.Factory("013745:Skyrim.esm"),
                VampireRaceFormKeys = new List<FormKey>
                {
                    FormKey.Factory("0A82B9:Skyrim.esm"),
                },
            }
        },

        // ────────────────────────────────────────────────────────────────────
        // [RESERVED] Argonian Speak
        // TODO: When an Argonian dialect mod exists, uncomment and fill in:
        //
        // new RacialModEntry
        // {
        //     PluginName = "ArgonianSpeak_MAIN.esp",
        //     Label      = "Argonian Speak",
        //     Priority   = 20,
        //     Condition  = new RaceConditionConfig
        //     {
        //         // ArgonianRace        — Skyrim.esm 0x00013740
        //         // ArgonianRaceVampire — Skyrim.esm 0x000A82B8
        //         PrimaryRaceFormKey  = FormKey.Factory("013740:Skyrim.esm"),
        //         VampireRaceFormKeys = new List<FormKey>
        //         {
        //             FormKey.Factory("0A82B8:Skyrim.esm"),
        //         },
        //     }
        // },
        // ────────────────────────────────────────────────────────────────────

        // ────────────────────────────────────────────────────────────────────
        // [RESERVED] Immersive Player Dialogue
        // IPD replaces player lines for ALL races with more period-appropriate
        // phrasing.  It should NOT be registered as a RacialModEntry (no race
        // condition needed).  Instead, add its plugin to Constants.AllBuiltinBaseline
        // and load it after USSEP — the patcher will automatically use IPD's text
        // as the new vanilla fallback for all non-racial branches.
        //
        // See Constants.cs for the TODO comment with instructions.
        // ────────────────────────────────────────────────────────────────────
    };

    /// <summary>
    /// Extra plugins (beyond the built-in whitelist in Constants.cs) to treat as
    /// "baseline" dialogue.  Useful for large overhauls like Cutting Room Floor
    /// whose text you want as the non-racial fallback even if they have no KSR patch.
    ///
    /// Add entries here sparingly — the patcher is designed to be driven by KSR's
    /// own patch coverage, not an open-ended quest-mod whitelist.
    /// </summary>
    public List<ModKey> AdditionalBaselinePlugins { get; set; } = new();

    /// <summary>
    /// Print a line to the console for every DIAL record the patcher examines.
    /// Useful for debugging unexpected skips or missing branches.  Slow on large
    /// load orders.
    /// </summary>
    public bool VerboseLogging { get; set; } = false;
}
