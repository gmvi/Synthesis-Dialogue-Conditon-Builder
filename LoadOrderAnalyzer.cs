using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Skyrim;
using Mutagen.Bethesda.Synthesis;

namespace RacialDialoguePatcher.Core;

// ═══════════════════════════════════════════════════════════════════════════════
// LoadOrderAnalyzer.cs
//
// Pre-processes the load order into two disjoint plugin sets:
//
//   RacialPlugins   — registered racial mods + every plugin that lists one as
//                     a master (transitively).  These are the "source of racial
//                     dialogue text".
//
//   BaselinePlugins — whitelisted plugins (Constants + user extras) that are
//                     present in the load order and NOT in RacialPlugins.
//                     These define the fallback text shown to non-matching races.
//
// "Winning override" semantics
// ────────────────────────────
// For any given FormKey, "winning baseline override" = the last plugin in load
// order (among BaselinePlugins) that contains a record for that FormKey.
// Likewise for racial winners within each mod's plugin set.
//
// This mirrors xEdit's "winning override" view with racial mods masked out,
// which is exactly what the patcher needs.
// ═══════════════════════════════════════════════════════════════════════════════
public class LoadOrderAnalyzer
{
    private readonly IPatcherState<ISkyrimMod, ISkyrimModGetter> _state;
    private readonly Settings _settings;

    /// <summary>All plugins belonging to any registered racial mod (primary + patches).</summary>
    public HashSet<ModKey> RacialPlugins { get; } = new();

    /// <summary>
    /// Per-entry mapping: RacialModEntry → the plugins that belong to it.
    /// Used by GetRacialWinner to scope the search to one mod's override chain.
    /// </summary>
    public Dictionary<RacialModEntry, HashSet<ModKey>> RacialPluginsPerMod { get; } = new();

    /// <summary>
    /// Whitelisted plugins present in the load order, excluding racial plugins.
    /// These define baseline (fallback) text.
    /// </summary>
    public HashSet<ModKey> BaselinePlugins { get; } = new();

    public LoadOrderAnalyzer(
        IPatcherState<ISkyrimMod, ISkyrimModGetter> state,
        Settings settings)
    {
        _state    = state;
        _settings = settings;
        Build();
    }

    // ─────────────────────────────────────────────────────────────────────────

    private void Build()
    {
        // ── Step 1: Seed RacialPlugins with registered primary mods ──────────
        foreach (var entry in _settings.RacialMods)
        {
            var key = ModKey.FromFileName(entry.PluginName);
            RacialPlugins.Add(key);
            RacialPluginsPerMod[entry] = new HashSet<ModKey> { key };
        }

        // ── Step 2: Discover dependent patches (transitive) ──────────────────
        // Any plugin whose master list contains a racial mod is also racial.
        // Repeat until the set stabilises (handles chains: KSR → KSR_BR → KSR_BR_X).
        bool changed;
        do
        {
            changed = false;
            foreach (var listing in _state.LoadOrder.PriorityOrder)
            {
                if (listing.Mod == null)                         continue;
                if (RacialPlugins.Contains(listing.ModKey))      continue;

                bool dependsOnRacial = listing.Mod.MasterReferences
                    .Any(m => RacialPlugins.Contains(m.Master));

                if (!dependsOnRacial) continue;

                RacialPlugins.Add(listing.ModKey);
                changed = true;

                // Assign the dependent patch to the racial entry whose primary
                // mod is its master.  If (unusually) the patch has masters from
                // multiple racial entries, assign it to the one with the lowest
                // Priority number (highest importance), on the assumption that the
                // primary author of the patch intended to extend that entry.
                var owningEntry = _settings.RacialMods
                    .Where(e => listing.Mod.MasterReferences
                        .Any(m => m.Master == ModKey.FromFileName(e.PluginName)))
                    .MinBy(e => e.Priority);

                if (owningEntry != null)
                    RacialPluginsPerMod[owningEntry].Add(listing.ModKey);
            }
        } while (changed);

        // ── Step 3: Build BaselinePlugins ────────────────────────────────────
        // Start with the built-in whitelist, add user-configured extras.
        var allowedBaseline = new HashSet<ModKey>(Constants.AllBuiltinBaseline);
        foreach (var extra in _settings.AdditionalBaselinePlugins)
            allowedBaseline.Add(extra);

        foreach (var listing in _state.LoadOrder.PriorityOrder)
        {
            if (!allowedBaseline.Contains(listing.ModKey)) continue;
            if (RacialPlugins.Contains(listing.ModKey))    continue;
            if (listing.Mod == null)                        continue;
            BaselinePlugins.Add(listing.ModKey);
        }

        // ── Diagnostics ───────────────────────────────────────────────────────
        Console.WriteLine("[Analyzer] Racial plugins found:");
        foreach (var (entry, plugins) in RacialPluginsPerMod)
        {
            Console.WriteLine($"  [{entry.Label}]");
            foreach (var p in plugins)
                Console.WriteLine($"    {p.FileName}");
        }

        Console.WriteLine("[Analyzer] Baseline plugins active:");
        foreach (var p in BaselinePlugins)
            Console.WriteLine($"  {p.FileName}");
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Query helpers
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Returns the set of all DialogTopic FormKeys that are introduced or
    /// overridden by any racial plugin.  These are the candidates for patching.
    /// </summary>
    public HashSet<FormKey> GetRacialDialFormKeys()
    {
        var result = new HashSet<FormKey>();
        foreach (var listing in _state.LoadOrder.PriorityOrder)
        {
            if (!RacialPlugins.Contains(listing.ModKey)) continue;
            if (listing.Mod == null)                      continue;
            foreach (var topic in listing.Mod.DialogTopics)
                result.Add(topic.FormKey);
        }
        return result;
    }

    /// <summary>
    /// Returns the winning DialogTopic for <paramref name="formKey"/> among
    /// baseline plugins (last-in-load-order wins).
    /// Returns null if no baseline plugin contains a record for this FormKey.
    /// </summary>
    public IDialogTopicGetter? GetBaselineWinner(FormKey formKey)
    {
        IDialogTopicGetter? result = null;
        foreach (var listing in _state.LoadOrder.PriorityOrder)
        {
            if (!BaselinePlugins.Contains(listing.ModKey)) continue;
            if (listing.Mod?.DialogTopics.TryGetValue(formKey, out var topic) == true)
                result = topic;
        }
        return result;
    }

    /// <summary>
    /// Returns the winning DialogTopic for <paramref name="formKey"/> among the
    /// plugins that belong to <paramref name="entry"/> (last-in-load-order wins).
    /// Returns null if none of the entry's plugins touch this FormKey.
    /// </summary>
    public IDialogTopicGetter? GetRacialWinner(FormKey formKey, RacialModEntry entry)
    {
        IDialogTopicGetter? result = null;
        var plugins = RacialPluginsPerMod[entry];
        foreach (var listing in _state.LoadOrder.PriorityOrder)
        {
            if (!plugins.Contains(listing.ModKey)) continue;
            if (listing.Mod?.DialogTopics.TryGetValue(formKey, out var topic) == true)
                result = topic;
        }
        return result;
    }
}
