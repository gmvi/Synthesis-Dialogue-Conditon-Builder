# RacialDialoguePatcher — Synthesis Patcher

A Synthesis patcher that makes race-specific player dialogue mods
(Khajiit Speak Redux, future Argonian Speak, etc.) conditional on the player's
actual race, instead of applying to all characters.

## How it works

For every `DialogTopic` (DIAL) record that a registered racial dialogue mod touches:

1. The **baseline text** is determined — the winning override among whitelisted
   non-racial plugins (Skyrim.esm, DLCs, USSEP, and any mods you add).
2. The **racial text** is the winning override among the racial mod's plugins
   (primary + any dependent patches, discovered automatically).
3. If the two differ, the patcher:
   - **Overrides** the racial DIAL to prepend `GetPCIsRace == 1` conditions to
     all its `DialogResponses` (INFO) records.
   - **Creates a new** DIAL with baseline text, whose INFOs carry
     `GetPCIsRace == 0` conditions for all active racial mods.

Both topics exist simultaneously in the conversation tree; the engine shows only
the one whose INFO conditions pass at runtime.

## Setup in Synthesis

1. Add this patcher to your Synthesis pipeline (point it at this repository or
   the compiled EXE).
2. In the Settings panel, verify that `BA_KhajiitSpeakRedux_MAIN.esp` is listed.
3. If you use KSR's quest-mod patches (Beyond Reach, Interesting NPCs, etc.)
   they are auto-discovered — you do not need to list them.
4. Run the pipeline. The output plugin `RacialDialoguePatch.esp` must load
   **after** KSR and all its patches.

## Adding a new racial mod (e.g. Argonian Speak)

1. Open `Settings.cs` and uncomment the Argonian entry, filling in the correct
   plugin name.
2. No other code changes needed. The new mod's patches are auto-discovered.

## Adding Immersive Player Dialogue as the vanilla baseline

IPD is not race-gated — it should rewrite the *fallback* text for everyone:

1. Open `Core/Constants.cs` and add `ModKey.FromFileName("ImmersivePlayerDialogue.esp")`
   to `UnnofficialPatches` (or a new group).
2. Do **not** add IPD to `Settings.RacialMods`.
3. In your load order, IPD must load after USSEP and before any racial mod.

## Known issues and TODOs

### Mutagen property names marked `// TODO: verify`

A handful of `DialogTopic` and `DialogResponses` property names are marked
`// TODO: verify` in `DialoguePatcher.cs`.  If the project does not compile,
check these first in your IDE's IntelliSense against `IDialogTopicGetter` and
`IDialogResponsesGetter`.  Likely candidates:

| Comment says       | Check also            |
|--------------------|-----------------------|
| `.Quest`           | `.OwnerQuest`         |
| `.Branch`          | `.DialogBranch`       |
| `.PreviousTopic`   | `.Parent`             |
| `.SubTypeName`     | `.SubtypeIdentifier`  |
| `.Flags`           | `.ResponseFlags`      |
| `.Speaker`         | `.ActorRef`           |

### `GetPCIsRaceConditionData`

If Mutagen does not expose `GetPCIsRaceConditionData`, replace with:

```csharp
Data = new FunctionConditionData
{
    Function           = Condition.Function.GetPCIsRace,
    ParameterOneRecord = new FormLink<ISkyrimMajorRecordGetter>(raceFormKey),
}
```

### Multi-INFO topics with complex PNAM chains

Most player-choice DIALs have one INFO per topic.  Topics with multiple INFOs
(different NPC responses per quest stage) will have their chain rebuilt in the
order `baseline.Responses` enumerates them.  If you encounter wrong NPC
responses for the vanilla fallback branch, inspect the PNAM chain in SSEEdit and
reorder if necessary.

### `DeepCopy()` on `DialogResponses`

`DialogResponses` is constructed with a fresh `FormKey` in `BuildBaselineInfo`,
then fields are copied individually.  If Mutagen adds a `DeepCopyIn(mask)` that
excludes `FormKey`, that would be a cleaner alternative.

## Architecture for future extension

```
Settings.RacialMods          ← one entry per dialect mod
  └─ RacialModEntry
       └─ RaceConditionConfig    ← currently: GetPCIsRace
                                 ← TODO: KeywordConditionConfig (Dragonborn alt-start)
                                 ← TODO: GlobalVariableConditionConfig (MCM toggle)

Core/ConditionBuilder.cs     ← add Build*Conditions methods for new condition types
Core/Constants.cs            ← add baseline plugins here (IPD, etc.)
Core/LoadOrderAnalyzer.cs    ← no changes needed for new mods
Core/DialoguePatcher.cs      ← no changes needed for new mods
```
