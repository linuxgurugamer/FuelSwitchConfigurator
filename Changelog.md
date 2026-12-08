# FuelSwitchConfigurator 0.1.2.19


Install ModuleManager, ToolbarController and ClickThroughBlocker, and copy GameData/FuelSwitchConfigurator into GameData. No fuel switcher is required to generate patches. Select the stock and/or Blizzy toolbar using ToolbarController settings. The toolbar uses the rotary switch icon in 38x38 and 24x24 sizes. Both configurator windows use ClickThroughBlocker and can be dragged from any unused area, not just the title bar. The switcher checkboxes use separate labels and flexible spacing. Open the toolbar window in VAB/SPH and select a part. Part selection temporarily locks stock editor controls until the click is released, so the part is not picked up. Click Cancel part selection to exit without selecting.

- Use stock KSP skin toggles both windows between the KSP skin (default) and the alternate Unity skin. The preference is saved across game sessions.
- Select any combination of normal resources, B9, Firespitter and Interstellar.
- Add setup and Remove setup manage named configurations; at least one remains. Edit the Setup name field for each setup. Names must be unique (case-insensitive), and may contain letters, digits, spaces, underscores, hyphens and periods. The names appear in the setup list and generated switcher labels. B9 uses an escaped internal identifier and the original name as its subtype title. Stock output includes the first setup name as a comment. B9 import prefers subtype titles.
- Add resources / Change resources opens a searchable multi-select list of the registered resources. Existing selections are checked. OK preserves retained values, removes unchecked resources, and adds new resources with up to 100 units each, sharing available space, and 100% fill. Cancel discards changes.
- Volume is capacity in KSP resource units, not physical liters. Fill must be 0–100%; initial amount is capacity multiplied by fill / 100.
- Preview and save a patch. Restart KSP to apply it.

Every selected switcher gets a conditional configuration, even if the switcher is not currently installed. The active switcher priority is B9 > Firespitter > Interstellar. Normal resources is a fallback if none of the selected switchers is installed, or a stock-only output if no switchers are selected. Its RESOURCE nodes use the first setup. Switcher branches remove managed stock nodes before adding the module, avoiding duplicate resources. 

Capacity enforcement: calculate the part prefab's active mesh bounding box in liters (1 cubic meter = 1000 L). The estimated tank limit is 80% of that box, capped by the largest original/imported resource setup if one exists. This is an estimate, not a measurement of internal free space; irregular, hollow, animated, variant or equipment-filled parts may differ. Patches target the prefab, not a resized craft instance. Resource volumes use RESOURCE_DEFINITION volume when positive; otherwise LiquidFuel, Oxidizer, MonoPropellant, SolidFuel and Ore use 5 L/unit and other resources use an assumed 1 L/unit. The capacity column remains in resource units. All maximum amounts consume space even when empty. New resource selection divides available liters among added resources. Edits are capped and every setup is validated before output. Existing oversized setups must be reduced manually. No geometry estimate means output is blocked. B9 baseVolume is the calculated tank limit, and unitsPerVolume is capacity divided by that limit.

Existing simple fuel-only switchers may be imported from ModuleManager.ConfigCache, including partial fills. Confirm replacement before saving. Unsupported geometry, linked modules, nonzero mass/cost settings and unsupported options block conversion. Independent B9 visual modules are preserved when replacing an imported fuel module. Imported replacement patches require the original module to be present and identify it by its ordinal among modules of the same name. Review patches if moving to another mod installation. Empty setups are supported for stock/B9 output only, not FS/IFS. To revise a previously applied generated patch, move it outside GameData and restart, then import the original again. Generated patches affect the part definition and not the current craft. Back up craft and saves first.

Source archive verified; compilation and in-game testing not performed.

## Engine ratio scanner (0.1.2.7)

Runs once at main menu startup and writes to KSP.log with the prefix `[FuelSwitchConfigurator:EngineRatios]`. Scans loaded ModuleEngines (including derived classes and multimode engines), explicit nested PROPELLANT variant lists and Interstellar FuelConfiguration declarations. Reads ModuleManager cache when available, otherwise GameDatabase. Logs raw unit ratios, density, liters per unit, unit/volume/mass percentages and capacities per 1000 L. Uses the existing configurator volume defaults when no explicit resource volume exists. Includes positive-ratio resources except IntakeAir; electricity remains included. Variant lists are declarations, not dynamically activated engine states; partial overrides, external variant definitions and runtime-only switching cannot be resolved. No craft or part is modified.

The scanner logs one summary entry per unique mixture, not per engine. Resource names are sorted and ratios normalized to unit fractions rounded to six decimal places for deduplication. The first observed raw ratio is retained for display and calculation. Counts include default and variant declarations, not necessarily distinct engines. Diagnostic warnings may still identify individual parts.

## Separate engine ratio scanner (0.1.2.8)

EngineRatioScanner is a separate .NET Framework 4.8 project and DLL in the solution. Install both DLLs in GameData/FuelSwitchConfigurator/Plugins. Its public static `EngineRatioScanner.EngineRatioScanner.Ratios` is a read-only collection of unique mixtures, available after `IsReady` becomes true. The scanner still logs the deduplicated summary at the main menu.

Select a part and setup, then click **Apply tank ratio...**, search for a mixture, select it and click Apply. This replaces only the selected setup's resources, preserves its name, and uses the full estimated usable tank volume with 100% initial fill. Capacities are calculated using the configurator's resource volume definitions and preserve the original engine unit ratios. IntakeAir is excluded from the scanner and applied mixtures; electrical resources remain included. Cancel leaves the setup unchanged. Generate or save a patch normally afterward.

## IntakeAir exclusion (0.1.2.9)

IntakeAir is removed before mixture normalization, deduplication, and tank calculations. The summary and public static collection contain only the remaining resources; mixtures containing only IntakeAir are omitted. Ratios of remaining resources are unchanged. ElectricCharge and other resources are unaffected. Manual resource selection is unchanged.

## Editor updates (0.1.2.10)

Stock skin is the default when no saved preference exists. The selected part label displays its title and internal name together. Apply tank ratio is available for every selected part and setup, even if its resources occupy all available space. Opening the picker cancels part-selection mode; applying a valid mixture replaces the entire resource list with capacities calculated from total usable tank volume, not remaining free volume. Cancel leaves resources unchanged. Applying requires a valid mixture and positive usable volume.

## Changes (0.1.2.11)

IntakeAir and ElectricCharge are excluded before tank ratio deduplication and calculations. Ratios and tank percentages are displayed to two decimal places; internal calculation precision is retained. The geometry scan explicitly locates mesh owners even on inactive prefabs and accepts disabled renderers on otherwise active mesh objects. When geometry is unavailable, original/imported tank capacity is used as a fallback. Applying a ratio replaces every resource in the selected setup using the full captured tank capacity, not remaining free space. If neither geometry nor original capacity is available, application remains blocked rather than inventing capacity. Manual resource selection is unchanged.

## Changes (0.1.2.12)

The scrollable setup list occupies approximately the left third of the editor panel; the selected setup name and resources are edited on the right. Volume displays and ratio capacity previews use one decimal place. Capacity fields display one decimal place when not being edited; unmodified capacities and generated configurations retain full precision.

## Changes (0.1.2.13)

After selecting a part, Patch name defaults to `<internal tank name>-<modName>-fuelSwitchPatch`, using the first GameData folder of the part URL (Squad for stock parts). The editable name is used when saving to Generated, with .cfg appended if needed. Invalid filenames and conflicting generated patches are rejected.

## Changes (0.1.2.14)
Existing switcher setups are imported on part selection from the effective ModuleManager cache, or GameDatabase as a fallback. Import is independent of safe replacement: linked modules, mass/cost or tech restrictions, multiple switchers and existing generated patches can be inspected without allowing destructive replacement. B9 subtype RESOURCE overrides and unresolved definitions remain unsupported. Failed modules are reported explicitly.

## Changes (0.1.2.15)

- Resolve B9 subtype tank definitions to identify resource-bearing switches; ignore cosmetic and resource-free structural switches. Unknown tank types remain conservative candidates.
- Allow new fuel patches on parts with verified cosmetic-only B9 modules. Existing resource switch replacement retains its original same-name module index. Multiple resource switchers and linked modules remain protected.
- Generated patches assume the effective module layout has not changed since export.

## Changes (0.1.2.16)

- Edit existing B9 fuel modules in place, preserving moduleID, baseVolume, child links, original subtype identifiers, volume modifiers, mass/cost, and supported metadata. Private tank definitions preserve original tank metadata without modifying shared definitions.
- Linked volume adjustments are retained; the editor displays nominal capacities before child adjustments. Imported setups use their original physical capacity limits.
- Linked or mass/cost-bearing B9 modules allow B9-only output; conversion is blocked. Duplicate warnings are consolidated.
- Existing subtype names such as LF/O are retained. New setups have default zero mass/cost modifiers; no original subtype metadata is invented for them.
- Subtype-level resource overrides, combined geometry/fuel subtypes, ambiguous module identities and multiple independent fuel modules remain restricted. Previously applied generated patches still require removal and restart before replacement.
- Existing subtype edits use original indices; module selection uses moduleID when available. Generate against the same effective configuration used for import.

## Changes (0.1.2.17)

Warnings and error messages are displayed in amber in both skins, including import restrictions, volume warnings and picker errors. Successful status messages retain the normal label color.

## Changes (0.1.2.18)

All amber warnings and errors now use bold text in both skins. Informational and successful status messages are unchanged.

## Changes (0.1.2.19)

New configurations for parts without an imported fuel switcher start with no resources; the original capacities are still used to determine the tank limit. Add Resources opens the full selectable resource list, and Change Resources retains the existing selections. Successfully imported switcher setups are preserved. B9-specific import/replacement and conversion warnings are displayed only when B9 is selected; validation and unsafe-conversion restrictions remain in effect. A blocked operation can still show a generic safety message.

## Changes (0.1.2.20)

- Display import issues separately, in a scrollable list, with individual bold amber warnings and existing B9 warning filtering.
- Import resource configurations with unsupported ancillary settings where their capacities and fills can be interpreted. Restricted editing allows changes to existing setup names, resource capacities and initial fills; adding/removing setups or resources and applying replacement engine ratios are disabled.
- Generate in-place edits for the original switcher only in restricted mode. Preserve B9 subtype identities, geometry/texture nodes and linked settings, using private tank definitions; preserve Firespitter/Interstellar module fields and resource list order while patching capacities, initial amounts and edited labels.
- Continue to block export for ambiguous module identities, multiple independent fuel modules, unresolved or malformed data, B9 subtype RESOURCE overrides and other cases that cannot be safely mapped. Import remaining parseable setups for inspection where possible.
- Retain original capacity limits for restricted edits. Compilation and in-game testing remain outstanding.


## Changes (0.1.2.21)

- Previewing imported configurations no longer requires replacement confirmation; saving still requires it.
- Existing imported tank capacities establish a lower bound for the tank volume limit, preventing geometric estimates from rejecting unchanged Firespitter and Interstellar setups.
- Show generation status immediately above the preview, clear stale output when generating, and log validation failures to KSP.log. Existing unsafe-export restrictions remain active.

## Changes (0.1.2.22)

- Add Copy config to clipboard at the bottom of the configurator. Regenerate the current preview before copying, without saving a file or requiring replacement confirmation.
- Explicitly include imported ancillary values and nested nodes in in-place B9, Firespitter and Interstellar patches, restoring repeated settings without appending duplicates. Preserve B9 private tank and resource metadata. Flag unsupported B9 tank/resource metadata for restricted editing.
- Retain existing unsafe-export restrictions; compilation and in-game testing remain outstanding.


## Changes (0.1.2.23)

- Add mutually exclusive Patch (default) and Drop-in config output toggles. Drop-in output provides plain RESOURCE and MODULE insertion blocks, with conditional switcher selection and separate top-level B9 tank definitions. It can be copied or saved to FuelSwitchConfiguratorExports outside GameData for manual integration, rather than installed as an automatic patch.
- Add Ignore unsupported settings, off by default and reset on selecting a part. This unlocks setup/resource editing and all output formats for readable imported configurations. Warn that ancillary settings may be lost when converting; retain hard errors for incomplete, ambiguous or otherwise unsafe imports. Retain in-place B9 editing for the B9 output branch and known mass/cost metadata for the original list switcher. Turning the override off re-enforces the original restricted structure.
- Convert imported Firespitter and Interstellar tankMass to B9 subtype addedMass using tankMass minus basePartMass when specified (including zero), otherwise minus the original PART mass. Convert tankCost to addedCost by subtracting the original PART cost. Use original setup indices for the semicolon-delimited lists; accept a single value as shared across setups, reject malformed lists, and omit absent fields. Newly added setups have no imported B9 mass/cost offsets. B9 tank definitions retain zero mass/cost coefficients for these fresh conversions. These formulas are the requested conversion convention; switcher-specific dynamic mass/cost behavior is not translated.
- Keep imported mass/cost fields when writing the original list switcher. Permit B9-only conversion without the override if these are the only restrictions.
- Preserve existing preview, clipboard and patch confirmation behavior. Compilation and in-game testing remain outstanding.

## Changes (0.1.2.24)

- Replace the main Draw method with the supplied implementation, including the revised Patch and Drop-in config toggle layout. No other application logic changed.


## Changes (0.1.2.25)

- Convert Firespitter and Interstellar initialResourceAmounts to B9 percentFilled using initial amount divided by resource capacity times 100. Preserve per-resource fill percentages, including mixed fills, and emit a subtype percentFilled when all resources share the same percentage. Both patch and drop-in output use the edited percentages. Correct B9 import precedence to resource, subtype, tank type, then 100%.

## Changes (0.1.2.26)

- Add per-setup signed mass and cost adjustment fields. Preserve B9 subtype offsets and tank-type coefficients, and translate between B9 and list switchers using the previously requested baseline convention (list tankMass minus basePartMass or original PART mass; tankCost minus original PART cost; reverse conversion adds the baseline). B9 tank-type contributions are included at nominal volume when converting to a list switcher. Dynamic mass/cost formulas and linked capacity adjustments are not translated; existing restrictions apply. Stock fallback remains resource-only.
- Duplicate setups with independent resource lists, capacity/fill values, mass/cost and imported metadata; retain original subtype identifiers for existing entries and allocate distinct identifiers for copies. Add Up, Down and Set as default; the selected default moves to the first position for stock and list output, and B9 emits explicit default priority after a reorder or default change. Original B9 priority is retained otherwise. Restricted imports still lock structural changes unless Ignore unsupported settings is enabled. Reordering list switchers may affect saved craft indices.
- Add Fill all and Empty all for the selected setup. Add Undo/Redo for editable state including resource pickers, ratio application, mass/cost edits, setup operations, output toggles and external imports. Retain up to 100 undo states; selecting a craft part starts a new history. Undo does not reverse filesystem writes or clipboard operations.
- Import a plain PART, stock RESOURCE blocks or one resource-switching MODULE from a specified CFG path or the clipboard, optionally including B9 tank definitions. A craft part is not required. Use imported capacities rather than geometry when no model is supplied. External imports are drop-in only; ModuleManager patch operations and ambiguous or incomplete imports are not supported. Resource definitions must be available for generation.
- Add All/Stock/B9/Firespitter/IFS preview filtering and side-by-side original/generated text comparison with colored unmatched lines. This is a textual comparison, not an evaluation of ModuleManager patches. Saving and copying always regenerate and use the full selected output, not the filtered pane.
- README remains unchanged. Offline static checks and arithmetic checks only; compile and in-game validation remain outstanding.

## Changes (0.1.2.27)

- Split the main editor into Part, Switchers, Preview, Comparison and Generate tabs. Part contains the part selector, skin, external import, output modes, switcher toggles and import warnings. Switchers contains the existing setup and resource editing tools. Undo/Redo are available on both editing tabs.
- Generate the configuration automatically on entering Preview or Comparison; retain format filters and a manual Refresh preview button. Comparison is now a dedicated side-by-side pane.
- Move save and clipboard actions to Generate, retaining replacement confirmation and complete unfiltered output. Close is accessible on every tab. Other tabs require a selected part or external configuration; navigation is disabled during modal resource/ratio selection. Tab transitions occur on the next IMGUI Layout event.
- README unchanged. Compile and in-game layout validation remain outstanding.

## Changes (0.1.2.28)

- Limit the original side of the Comparison pane to resource-switching modules and their referenced B9 tank definitions, or stock RESOURCE nodes when no fuel switcher exists. Exclude unrelated part fields, models, and independent cosmetic or other modules. Apply the same selection to craft-part, file and clipboard imports. Keep the original snapshot independent of setup edits and output filtering. Generated preview, saving and clipboard output are unchanged.


## Changes (0.1.2.29)

- Add a Clear button beside Close on all main window tabs. Reset the current editing session to the Part tab, discarding selection, imported configuration, setups, warnings, previews and undo/redo history. Restore default output options. Closing via the window or toolbar performs the same reset. Preserve skin preference, window positions, saved files and system clipboard. Clear is deferred to the next IMGUI Layout event; the editor selection-click release guard remains intact.


## Changes (0.1.2.30)

- Added Generated configs window for listing, loading, editing, copying and deleting CFG files in GameData/FuelSwitchConfigurator/Generated.
- Delete requires confirmation; raw text edits must be saved or discarded before closing the browser. File changes on disk are checked before overwriting.
- New saved patches include a versioned, checksum-bound editor snapshot in comments, allowing visual setup editing without reapplying ModuleManager. Legacy or manually edited patches remain editable as raw CFG text.
- The existing independent EngineRatioScanner project/version is unchanged. Restart KSP after saving or deleting patches.

## Changes (0.1.2.31)

- Move Generated configs to the main window top tab bar; it opens the existing separate configuration browser even without a selected part.
- Add Generated patches and Drop-in exports folder tabs, supporting CFG preview, text editing, copying, saving and confirmed deletion in both directories.
- Preview the selected file immediately in the right pane; Load for editing enables changes. Switching files or folders is blocked while edits are unsaved. Visual setup restoration remains limited to compatible saved patch snapshots.

## Changes (0.1.2.32)

- Rename the Generated configs top-bar button to Load...; browser behavior is unchanged.

## Changes (0.1.2.33)

- Move the Load... browser button immediately after Part in the top tab bar. Browser functionality is unchanged.

## Changes (0.1.2.34)

- Ask for confirmation in a modal overwrite popup before saving over an existing generated patch, drop-in export or browser-edited CFG. Cancel leaves the file unchanged. Retain external-change checks and reject conflicting patches for other parts. New files are saved without confirmation.

## Changes (0.1.2.35)

- Add resource ratio locking, Fill available volume and a positive capacity multiplier to the Switchers pane. Scaling changes maximum capacities proportionally without changing fills; locked edits clamp proportionally, and oversized multipliers are rejected.
- Add configurable mesh utilization (80% default) and a manual tank limit in liters with Auto reset. Original/imported capacities remain the automatic cap; imported nominal B9 volumes and linked adjustments are preserved. Manual limits apply to all setups; reducing a limit requires correcting oversized setups before export.
- Display nominal dry mass, wet mass at current fills and contained resource cost using registered resource density and unit cost. External imports without known base mass display N/A; dynamic switcher adjustments are not simulated.
- Include new applied volume settings and ratio lock in undo/redo and saved editor snapshots; retain support for version 1 snapshots.

## Changes (0.1.2.36)

- Add optional individual 0–100% fill sliders with one-decimal display; retain original values unless edited. Persist fill and capacity display preferences.
- Switch capacity fields between resource units and liters using each resource’s volume per unit; maintain internal units and existing capacity/ratio validation.
- Copy the resource list, capacities and fills from another setup into the selected setup, preserving destination metadata. Reject oversized or invalid copies atomically. Restricted imports allow copies only when resource names and order match. Resource copies and slider edits participate in undo/redo.

## Changes (0.1.2.37)

- Add a Presets tab available with or without a selected part. Save individual setups or ordered groups, assign categories, filter and preview the library, and generate presets from scanner mixtures without needing a tank.
- Store normalized resource-unit ratios and fill percentages, not absolute capacities or part-specific mass/cost/switcher metadata. Applying a single preset replaces only the target resources; adding a preset or group creates uniquely named setups in order. Scale each nonempty setup to the destination's usable volume using current resource definitions, including manual limits and applicable imported limits. Reject missing resources, invalid ratios and restricted structural changes before mutating setups. Applications and additions support undo/redo.
- Persist the library in GameData/FuelSwitchConfigurator/PluginData/FuelPresets.json. Import/export individual entries or the full library as versioned JSON in the KSP-root FuelSwitchConfiguratorPresets folder, with clipboard sharing. Imports merge and suffix duplicate names in the same category. Use atomic writes, external-change detection and the existing overwrite confirmation for share files.

## Changes (0.1.2.38)

- Explain unavailable dry/wet mass directly below the mass summary using the existing amber warning style, including missing base mass and invalid adjustments. Avoid throwing from the summary while a resource capacity is incomplete or invalid. Export validation remains unchanged.
- Deep-copy incoming presets, including their setups and resources, before resolving duplicate names. Successful and failed imports leave caller-owned presets unchanged; retain existing atomic library writes and selection-after-commit behavior.

## Changes (0.1.2.39)

- Rename the edit snapshot field to OriginalConfigText to distinguish it from the live editor field. Preserve the binary snapshot layout.
- Allocate new B9 subtype identities with bounded, case-insensitive numbered suffixes; reserve all original identities. Emit an explicit priority for new subtypes, below retained imported priorities where representable, unless the default is deliberately changed. Preserve existing subtype priorities otherwise. Older saved patches whose generated text changes may require text editing or re-import.

## Changes (0.1.2.40)

- Refactor EditorWindow into five dedicated components in separate source files: EditorUi (IMGUI rendering), ConfigEmitter (ModuleManager and drop-in CFG emission), SnapshotSerializer (versioned binary snapshots and hashed CFG envelope), PresetManager (preset library and sharing), and VolumeMath (resource volumes, geometry, limits and allocation). Keep the Unity lifecycle, edit history, file operations and shared session state in EditorWindow.
- Move mixture, preset and resource-picker capacity allocation into VolumeMath. Preserve the existing arithmetic, validation, rollback behavior, patch text and snapshot/preset formats. Keep queued preset actions and volume-cache rollback within their respective components.
- Update the project file and offline source regression tests for the new class boundaries. No intended user-facing behavior changes.

## Changes (0.1.2.41)

- Add a pre-compilation check for all five extracted editor source files, with a diagnostic for incomplete source updates. Document the requirement to replace/reload the project file when upgrading from a pre-refactor checkout. No runtime code changes.

## Changes (0.1.2.42)

- Fix three invalid FuelPreset object initializers introduced during the class extraction: initialize the preset setups member instead of qualifying it with editor. Resolves CS0747, CS0120 and CS0191 in PresetManager.
