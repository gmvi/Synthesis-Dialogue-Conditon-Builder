using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Skyrim;
using Mutagen.Bethesda.Synthesis;

namespace RacialDialoguePatcher.Core;

// ═══════════════════════════════════════════════════════════════════════════════
// DialoguePatcher.cs
//
// Core algorithm.
//
// For each DIAL (DialogTopic) FormKey touched by any racial plugin:
//
//   1. Find the winning baseline record (non-racial plugins only).
//      → skip if none (quest mod dialogue without a racial patch in scope)
//
//   2. Skip NPC-only topics (DIAL has no FULL player-facing text).
//
//   3. For each registered racial mod, find its winning override.
//      → skip that mod if its text matches the baseline (nothing to gate).
//
//   4. For each racial branch that differs: override the racial DIAL in the
//      patch to prepend positive GetPCIsRace conditions to all its INFO records.
//      This means: "only show this Khajiit-text topic if player IS Khajiit."
//
//   5. Create a new baseline DIAL (vanilla text) in the patch, with negative
//      conditions on all its INFOs: "only show this if player is NOT any of
//      the registered racial mods' races."
//
// Conversation tree positioning
// ──────────────────────────────
// Both the racial DIAL (now conditioned) and the new baseline DIAL share the
// same BNAM (quest), Branch (BNAM/TIFC branch), and PreviousTopic (PNAM).
// Skyrim evaluates all topics at a given conversation node and shows only the
// ones whose INFOs pass conditions → exactly one of our two DIALs will be
// visible at runtime.
//
// INFO PNAM chain
// ───────────────
// Within a DIAL, multiple INFOs are chained via PNAM (previous INFO pointer).
// The engine walks from the last INFO back to PNAM=null, picking the first one
// whose conditions pass.  For the new baseline DIAL we create fresh FormKeys,
// so we rebuild the PNAM chain in insertion order.  For the racial DIAL we only
// add conditions to existing INFOs — their PNAM chain is untouched.
// ═══════════════════════════════════════════════════════════════════════════════
public class DialoguePatcher
{
    private readonly IPatcherState<ISkyrimMod, ISkyrimModGetter> _state;
    private readonly Settings            _settings;
    private readonly LoadOrderAnalyzer   _analyzer;

    // Racial mod entries sorted by priority (ascending = tested first in chain)
    private readonly IReadOnlyList<RacialModEntry> _sortedMods;

    // Counters for the end-of-run summary
    private int _examined;
    private int _skippedNoBaseline;
    private int _skippedNoPlayerText;
    private int _skippedNoChange;
    private int _topicsPatched;
    private int _branchesEmitted;

    public DialoguePatcher(
        IPatcherState<ISkyrimMod, ISkyrimModGetter> state,
        Settings settings,
        LoadOrderAnalyzer analyzer)
    {
        _state      = state;
        _settings   = settings;
        _analyzer   = analyzer;
        _sortedMods = settings.RacialMods.OrderBy(m => m.Priority).ToList();
    }

    // ─────────────────────────────────────────────────────────────────────────

    public void Run()
    {
        Console.WriteLine("[Patcher] Collecting candidate DIAL FormKeys…");
        var candidates = _analyzer.GetRacialDialFormKeys();
        Console.WriteLine($"[Patcher] {candidates.Count:N0} candidate records.");

        foreach (var formKey in candidates)
            ProcessDial(formKey);

        PrintSummary(candidates.Count);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Per-topic logic
    // ─────────────────────────────────────────────────────────────────────────

    private void ProcessDial(FormKey formKey)
    {
        _examined++;

        // ── 1. Resolve baseline winner ────────────────────────────────────────
        var baseline = _analyzer.GetBaselineWinner(formKey);
        if (baseline == null)
        {
            // This FormKey originates in a quest mod outside our baseline
            // whitelist (and has no racial patch that would bring it in scope).
            // Leave it alone: racial-mod players get the racial text, others
            // get the quest mod's own text — both are fine.
            _skippedNoBaseline++;
            Log($"[SKIP-NO-BASELINE] {formKey}");
            return;
        }

        // ── 2. Skip NPC-only (unnamed) topics ─────────────────────────────────
        // Player-choice topics always have a FULL subrecord (the menu text).
        // NPC greeting / scene topics do not.
        if (string.IsNullOrWhiteSpace(baseline.Name?.String))
        {
            _skippedNoPlayerText++;
            return;
        }

        // ── 3. Collect racial branches that differ from baseline ──────────────
        var branches = BuildBranches(formKey, baseline);

        if (branches.Count == 0)
        {
            _skippedNoChange++;
            Log($"[SKIP-NO-CHANGE] {formKey} "{baseline.Name}"");
            return;
        }

        Log($"[PATCH] {formKey} "{baseline.Name}" — {branches.Count} branch(es)");

        // ── 4. Add positive race conditions to each racial DIAL override ──────
        foreach (var (entry, racialTopic) in branches)
            PatchRacialTopic(racialTopic, entry);

        // ── 5. Emit new baseline DIAL + conditioned INFOs ─────────────────────
        EmitBaselineDial(baseline, branches);

        _topicsPatched++;
        _branchesEmitted += branches.Count;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Branch collection
    // ─────────────────────────────────────────────────────────────────────────

    private List<(RacialModEntry Entry, IDialogTopicGetter RacialTopic)> BuildBranches(
        FormKey formKey,
        IDialogTopicGetter baseline)
    {
        var result = new List<(RacialModEntry, IDialogTopicGetter)>();

        foreach (var mod in _sortedMods)
        {
            var racial = _analyzer.GetRacialWinner(formKey, mod);
            if (racial == null) continue;

            if (racial.Name?.String == baseline.Name?.String)
            {
                Log($"  [SAME-TEXT] {mod.Label} — skipping branch");
                continue;
            }

            result.Add((mod, racial));
        }

        return result;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Step 4 — patch the racial DIAL
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Overrides the winning racial topic in the patch and prepends positive
    /// GetPCIsRace conditions to every INFO under it.
    ///
    /// Prepending (rather than appending) ensures the race check short-circuits
    /// before any potentially expensive quest-stage / distance / script conditions
    /// that were already on the INFO.
    /// </summary>
    private void PatchRacialTopic(IDialogTopicGetter racialTopic, RacialModEntry entry)
    {
        var overrideTopic = _state.PatchMod.DialogTopics.GetOrAddAsOverride(racialTopic);
        var positiveConditions = ConditionBuilder.BuildPositiveConditions(entry);

        foreach (var info in overrideTopic.Responses)
        {
            // Insert in reverse order so that after all insertions the conditions
            // appear in the same order as BuildPositiveConditions returned them.
            for (int i = positiveConditions.Count - 1; i >= 0; i--)
                info.Conditions.Insert(0, positiveConditions[i].DeepCopy());
        }

        Log($"  [RACIAL-OVERRIDE] {racialTopic.FormKey} ({entry.Label}): " +
            $"added conditions to {overrideTopic.Responses.Count} INFO(s)");
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Step 5 — emit baseline DIAL
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Creates a new DialogTopic in the patch mod that carries the baseline
    /// (vanilla / non-racial) text.  Its INFOs each receive NOT-race conditions
    /// for every active racial branch, ensuring they fire only when no racial
    /// dialogue is appropriate.
    /// </summary>
    private void EmitBaselineDial(
        IDialogTopicGetter baseline,
        IReadOnlyList<(RacialModEntry Entry, IDialogTopicGetter RacialTopic)> branches)
    {
        // ── New DIAL record ───────────────────────────────────────────────────
        var newTopic = new DialogTopic(
            _state.PatchMod.GetNextFormKey(),
            SkyrimRelease.SkyrimSE);

        _state.PatchMod.DialogTopics.Add(newTopic);

        // Copy the fields that determine where in a conversation this topic sits.
        // The new topic and the (now-conditioned) racial topic share the same
        // BNAM/PNAM/Branch, so the engine evaluates both at the same node.
        newTopic.Name = baseline.Name?.DeepCopy();

        // QNAM — owning quest
        // TODO: Verify Mutagen property name. May be .Quest or .OwnerQuest.
        newTopic.Quest.SetTo(baseline.Quest);

        // BNAM — dialogue branch this topic belongs to
        // TODO: Verify Mutagen property name. May be .Branch or .DialogBranch.
        newTopic.Branch.SetTo(baseline.Branch);

        // PNAM — parent (previous) topic in the conversation tree
        // TODO: Verify Mutagen property name. May be .PreviousTopic or .Parent.
        newTopic.PreviousTopic.SetTo(baseline.PreviousTopic);

        // DATA fields
        newTopic.TopicType  = baseline.TopicType;
        newTopic.SubType    = baseline.SubType;

        // SNAM — 4-char subtype name identifier (e.g. "HELL" for Hello topics)
        // TODO: Verify Mutagen property name. May be .SubTypeName or .SubtypeIdentifier.
        newTopic.SubTypeName = baseline.SubTypeName;

        // ── Build negative conditions (prepended to each INFO) ────────────────
        // Each registered branch contributes its NOT-race conditions.
        // Because all branches together form AND logic, we flatten them into
        // a single list.  e.g. for Khajiit + Argonian:
        //   GetPCIsRace(KhajiitRace) == 0
        //   GetPCIsRace(KhajiitRaceVampire) == 0
        //   GetPCIsRace(ArgonianRace) == 0
        //   GetPCIsRace(ArgonianRaceVampire) == 0
        var negativeConditions = branches
            .SelectMany(b => ConditionBuilder.BuildNegativeConditions(b.Entry))
            .ToList();

        // ── Copy baseline INFOs, prepending our exclusion conditions ──────────
        FormKey? prevInfoFormKey = null;  // for PNAM chain reconstruction

        foreach (var baselineInfo in baseline.Responses)
        {
            var newInfo = BuildBaselineInfo(baselineInfo, negativeConditions, prevInfoFormKey);
            newTopic.Responses.Add(newInfo);
            prevInfoFormKey = newInfo.FormKey;
        }

        // Edge case: baseline topic has no INFO records at all (rare but possible
        // for stub topics).  Create a minimal INFO so the topic can appear.
        if (!baseline.Responses.Any())
        {
            var stub = new DialogResponses(
                _state.PatchMod.GetNextFormKey(),
                SkyrimRelease.SkyrimSE);

            stub.Conditions.AddRange(negativeConditions.Select(c => c.DeepCopy()));
            newTopic.Responses.Add(stub);
        }

        Log($"  [BASELINE-EMIT] New DIAL {newTopic.FormKey} " +
            $"with {newTopic.Responses.Count} INFO(s)");
    }

    /// <summary>
    /// Creates a fresh DialogResponses record that is a conditional copy of a
    /// baseline INFO.  Negative race conditions are prepended; existing
    /// quest-state / speaker conditions are preserved after them.
    /// </summary>
    private DialogResponses BuildBaselineInfo(
        IDialogResponsesGetter   baselineInfo,
        IReadOnlyList<Condition> negativeConditions,
        FormKey?                 previousInfoFormKey)
    {
        var newInfo = new DialogResponses(
            _state.PatchMod.GetNextFormKey(),
            SkyrimRelease.SkyrimSE);

        // ── Rebuild PNAM chain ────────────────────────────────────────────────
        // Chain our new INFO records together in insertion order so the engine
        // can walk them.  The first INFO has PNAM=null; each subsequent one
        // points to the one before it.
        if (previousInfoFormKey.HasValue)
            newInfo.PreviousDialog.SetTo(previousInfoFormKey.Value);

        // ── Conditions: negative race checks first, then originals ────────────
        newInfo.Conditions.AddRange(negativeConditions.Select(c => c.DeepCopy()));
        newInfo.Conditions.AddRange(baselineInfo.Conditions.Select(c => c.DeepCopy()));

        // ── Response lines (TRDT + NAM1 + NAM2 + NAM3) ───────────────────────
        // These are the actual NPC reply lines.  Deep-copy them verbatim.
        foreach (var responseLine in baselineInfo.Responses)
            newInfo.Responses.Add(responseLine.DeepCopy());

        // ── Flags (ENAM / DNAM) ───────────────────────────────────────────────
        // TODO: Verify Mutagen property name; may be .Flags or .ResponseFlags.
        newInfo.Flags = baselineInfo.Flags;

        // ── Speaker reference (ANAM / CNAM) ───────────────────────────────────
        // For player-choice topics this is typically null (player speaks).
        // Copy it anyway in case the baseline INFO specifies a forced speaker.
        // TODO: Verify Mutagen property name; may be .Speaker or .ActorRef.
        newInfo.Speaker.SetTo(baselineInfo.Speaker);

        // ── Script attachment (VMAD) ──────────────────────────────────────────
        // Some vanilla INFOs run Papyrus scripts on selection.  Copy them so the
        // baseline branch still triggers the same script logic.
        if (baselineInfo.VirtualMachineAdapter != null)
            newInfo.VirtualMachineAdapter = baselineInfo.VirtualMachineAdapter.DeepCopy();

        // ── Note on multi-INFO topics with complex PNAM chains ────────────────
        // Most player-choice DIALs have a single INFO per topic.  DIALs with
        // multiple INFOs (different NPC responses per quest stage, for example)
        // will have their chain rebuilt in insertion order here, which preserves
        // relative ordering.  If you encounter a case where the engine skips to
        // the wrong NPC response for non-Khajiit players, inspect the PNAM chain
        // in xEdit and adjust the ordering of baseline.Responses if necessary.

        return newInfo;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────────────────────────────────────

    private void Log(string message)
    {
        if (_settings.VerboseLogging)
            Console.WriteLine(message);
    }

    private void PrintSummary(int totalCandidates)
    {
        Console.WriteLine();
        Console.WriteLine("[Patcher] ── Run complete ────────────────────────────────");
        Console.WriteLine($"  Candidates examined      : {totalCandidates:N0}");
        Console.WriteLine($"  Skipped (no baseline)    : {_skippedNoBaseline:N0}");
        Console.WriteLine($"  Skipped (no player text) : {_skippedNoPlayerText:N0}");
        Console.WriteLine($"  Skipped (text unchanged) : {_skippedNoChange:N0}");
        Console.WriteLine($"  Topics patched           : {_topicsPatched:N0}");
        Console.WriteLine($"  Race branches emitted    : {_branchesEmitted:N0}");
        Console.WriteLine($"  New records in patch     : {_topicsPatched + _branchesEmitted:N0} (approx)");
    }
}
