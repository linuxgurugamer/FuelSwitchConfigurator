# FuelSwitchConfigurator

FuelSwitchConfigurator is a KSP 1 editor tool for creating, importing, editing and exporting fuel configurations for stock resources, B9 Part Switch, Firespitter and Interstellar Fuel Switch. Generate configurations even when the target switcher is not installed, and reuse fuel mixtures across different parts with the preset library.

Documentation for version **0.1.2.40**.

## Table of Contents

- [Requirements](#requirements)
- [Quick Start](#quick-start)
- [Editor Overview](#editor-overview)
- [Setup Management](#setup-management)
- [Resource Management](#resource-management)
- [Tank Capacity Calculation](#tank-capacity-calculation)
- [Mass and Cost](#mass-and-cost)
- [Apply Tank Ratio](#apply-tank-ratio)
- [Presets](#presets)
- [Importing Existing Switchers](#importing-existing-switchers)
- [Importing External Configurations](#importing-external-configurations)
- [Preview and Comparison](#preview-and-comparison)
- [Generating Configurations](#generating-configurations)
- [Loading Saved Configurations](#loading-saved-configurations)
- [Undo, Redo and Clear](#undo-redo-and-clear)
- [Engine Ratio Scanner](#engine-ratio-scanner)
- [File Locations](#file-locations)
- [Compatibility and Limitations](#compatibility-and-limitations)
- [Source Organization](#source-organization)
- [License](#license)

## Requirements

- Kerbal Space Program 1.12.x (target version 1.12.5)
- ModuleManager
- ToolbarController
- ClickThroughBlocker
- SpaceTuxLibrary
- EngineRatioScanner (separate DLL used by the configurator)

Copy `GameData/FuelSwitchConfigurator` into your KSP `GameData` directory. Ensure both `FuelSwitchConfigurator.dll` and `EngineRatioScanner.dll` are installed in `GameData/FuelSwitchConfigurator/Plugins`. The source archive is not a compiled installation.

B9 Part Switch, Firespitter and Interstellar Fuel Switch are optional for generating configurations; install the appropriate switcher to use its generated configuration in game.

## Quick Start

1. Open the VAB or SPH and click the FuelSwitchConfigurator toolbar button.
2. On the **Part** tab, select a part from the craft. Existing readable fuel switchers are imported automatically; otherwise the new setup starts without resources.
3. Choose **Patch** or **Drop-in config**, select the desired output switchers and enter a configuration name.
4. Open **Switchers**, name your setup and click **Add Resources**, or use **Apply tank ratio...** to populate a mixture automatically.
5. Adjust resource capacities and initial fill percentages. Add more setups if desired.
6. Review **Preview** and **Comparison**.
7. Open **Generate** and save the configuration or copy it to the clipboard.
8. Restart KSP to apply a saved ModuleManager patch. Drop-in configurations must be integrated manually.

## Editor Overview

The editor supports the stock toolbar and Blizzy's Toolbar through ToolbarController. Stock KSP skin is the default; the alternate Unity skin can be selected and the preference persists. ClickThroughBlocker protects the editor from unintended clicks. Windows can be dragged from unused areas. Part selection temporarily locks editor controls until mouse release; **Cancel part selection** exits selection mode.

| Tab or button | Purpose |
| --- | --- |
| Part | Select a craft part, import external CFG text, choose skin, output type and switchers, and review import warnings. |
| Load... | Open the saved configuration browser, even without a selected part. |
| Switchers | Edit setups, resources, capacity limits, mass and cost. |
| Presets | Manage reusable individual setups and groups, including engine-ratio presets. Available without a selected part. |
| Preview | Inspect generated configuration text. |
| Comparison | Compare original fuel configuration against generated text. |
| Generate | Save or copy the complete configuration. |

Most editing tabs require a selected part, external configuration or compatible saved patch. Modal resource and ratio selection temporarily disables navigation. Warnings are bold amber; B9-specific import warnings are filtered when B9 output is not selected, but validation still applies.

## Setup Management

- **Add setup**, **Duplicate setup** and **Remove setup** manage named configurations. At least one setup must remain.
- Names must be unique (case-insensitive) and may contain letters, numbers, spaces, underscores, hyphens and periods.
- Duplicate creates an independent copy of resources, capacities, fills and setup metadata, with a distinct subtype identity where needed.
- **Up** and **Down** reorder setups. **Set as default** moves the selected setup to the first position.
- The first setup supplies stock output and is the default for list switchers. Imported B9 default priorities are retained until ordering or the default changes. New B9 subtypes receive an explicit priority below retained subtypes where representable, and conflicting internal names receive unique numbered suffixes. Existing subtype identities are preserved. Older saved configurations whose generated text changes under these rules may require text editing or re-import.

Reordering list-switcher setups may affect saved craft indices. Restricted imports can disable structural editing.

## Resource Management

**Add Resources** or **Change Resources** opens a searchable, multi-select picker of registered KSP resources. Existing selections and values are preserved; unchecked resources are removed. New resources receive up to 100 units each, sharing available space, and initially have 100% fill. Cancel discards picker changes.

Each resource has a maximum capacity and an initial fill percentage (0–100%).

```text
Initial amount = Maximum capacity × Fill percentage / 100
Physical volume (L) = Maximum capacity (units) × Liters per unit
```

### Fill and capacity display

- **Fill all** and **Empty all** set all resources in the current setup to 100% or 0% fill without changing their maximum capacities.
- **Fill sliders** switches individual fill fields to sliders with one-decimal display.
- The **Capacity** display can use resource units or liters. Internal values and generated configurations remain in resource units.
- Display preferences persist; changing the display does not round or modify stored capacities or fills.

### Scaling and ratio locking

- **Lock resource ratios** scales the other resources proportionally when one capacity is edited. Locked positive capacities are clamped to the available volume; unlock to edit a zero capacity.
- **Fill available volume** scales existing positive capacities to occupy the entire usable volume, retaining their proportions.
- Enter a positive **Multiplier** and click **Multiply** to scale capacities (for example, `0.5` halves them). Multipliers that exceed the tank limit are rejected.

Capacity scaling does not change fill percentages.

### Copying resources between setups

Select the destination setup, choose another setup under **Copy from**, then click **Copy resources**. The resource names, capacities and fills are copied, but the destination name, mass/cost adjustments and switcher metadata are retained. Unlike presets, this copies absolute capacities. Invalid or oversized copies are rejected without changing the destination. Restricted imports require matching resource names and order.

## Tank Capacity Calculation

The configurator estimates the usable tank volume from the part prefab's mesh bounding box, not the dimensions of a resized craft instance. One cubic meter equals 1,000 liters. The default mesh utilization is 80%. Original tank capacities can cap the automatic estimate; imported configurations retain their original capacity limits where applicable. Original/imported capacities also provide a fallback when geometry is unavailable.

### Volume controls

- **Volume utilization (%)**: enter a value greater than 0 and at most 100, then click its **Apply** button. This affects mesh-based estimates, not retained imported capacities.
- **Manual limit (L)**: enter a positive physical volume and click its **Apply** button to override the limit for all setups. Click **Auto** to remove the manual override.
- The editor displays model bounds, tank limit, used and free volume. Reducing a limit may require manually correcting oversized setups before export.

### Resource volume assumptions

A positive volume from the registered resource definition takes precedence. Otherwise:

| Resource | Assumed liters per unit |
| --- | ---: |
| LiquidFuel | 5 |
| Oxidizer | 5 |
| MonoPropellant | 5 |
| SolidFuel | 5 |
| Ore | 5 |
| Other resources | 1 |

Maximum capacities consume space even at 0% fill. All setups must pass capacity validation. Output is blocked when no usable limit is available for a configuration that requires one. Mesh bounds are an estimate, not a measurement of internal free space; use a manual limit when appropriate.

For newly generated B9 tank definitions, `baseVolume` represents the calculated tank capacity and `unitsPerVolume` is the resource capacity divided by its reference volume. Imported B9 volume settings and linked adjustments are retained where supported.

## Mass and Cost

Each setup supports signed **Dry mass adjustment (t)** and **Cost adjustment** fields. The editor displays nominal dry mass, wet mass at the current fills, and contained resource cost based on registered densities and unit costs. External imports without a known base mass display N/A. When dry mass cannot be calculated, an amber warning below the summary explains why; wet mass is also unavailable. Incomplete resource capacity or fill fields display N/A for the affected totals until corrected.

Imported B9 subtype offsets and tank-type coefficients are preserved where supported. Conversion between list switchers and B9 uses the original mass/cost baseline:

```text
B9 addedMass = List tankMass − basePartMass (or original PART mass)
B9 addedCost = List tankCost − original PART cost
```

Reverse conversion adds the corresponding baseline. B9 tank-type contributions are included at nominal volume when converting to list switchers. Dynamic switcher formulas and linked capacity effects are not simulated or translated. Stock fallback contains resources only, not these adjustments.

## Apply Tank Ratio

1. Select a part and setup on the **Switchers** tab.
2. Click **Apply tank ratio...**.
3. Search for and select a scanned engine mixture.
4. Review the proposed capacities and click **Apply**.

This replaces the entire resource list, preserves the setup name and uses its full usable tank volume with 100% initial fill. The engine's resource-unit proportions are retained. IntakeAir and ElectricCharge are excluded from scanned mixtures, but remain available through manual resource selection. Cancel leaves the setup unchanged. Restricted imports can disable this operation.

## Presets

The **Presets** tab provides a reusable library of fuel mixtures, independent of individual part configurations. It is available even before selecting a part.

### Creating presets

1. Enter a **Name** and **Category** (the default category is `General`).
2. Select one of the following actions:
   - **Save setup as preset** saves the current setup.
   - **Save all setups as group** saves all setups in their current order.
   - **Engine ratios...** opens a searchable scanner mixture list. Select a mixture and click **Save engine ratio as preset**. A tank is not required for this action.

Presets store normalized resource-unit ratios and fill percentages, not absolute capacities. Part-specific mass, cost and switcher metadata are not stored. The library can be filtered by name or category; select an entry to preview its resource volume proportions and fill percentages. Groups are identified by `[Group]`.

### Applying presets

1. Select a destination part or configuration and open **Presets**.
2. Select a library entry. Use the target setup arrows to choose the destination if necessary.
3. Click **Apply preset** to replace the target setup's resources with a single preset, preserving its other metadata. Alternatively, click **Add preset/group as setups** to append uniquely named setups in the saved order.

Each nonempty setup is scaled to its destination's usable volume using current resource definitions and applicable capacity limits, including manual limits. For example, a LiquidFuel/Oxidizer preset with a 45:55 unit ratio and 5 L/unit for both resources produces 90 and 110 units in a 1,000 L tank, or 180 and 220 units in a 2,000 L tank. Stored fill percentages are retained.

Missing resource definitions, invalid ratios and incompatible restricted edits are rejected before modifying setups. Applying or adding presets supports Undo/Redo.

### Sharing and persistence

The library is stored automatically in:

```text
GameData/FuelSwitchConfigurator/PluginData/FuelPresets.json
```

Use **Reload library** to reread the saved library. To share presets, enter a JSON filename in **Share file**, then use:

| Action | Result |
| --- | --- |
| Export selected | Save the selected preset or group as JSON. |
| Export all | Save the entire library as JSON. |
| Copy preset | Copy the selected entry as JSON to the clipboard. |
| Import file | Merge presets from the specified JSON file. |
| Import clipboard | Merge presets from JSON on the clipboard. |

Share files are stored in `FuelSwitchConfiguratorPresets/` under the KSP installation root, outside GameData. Imports merge into the library; duplicate names in the same category receive suffixes. Existing share files require overwrite confirmation. Library writes use atomic replacement and external-change checks. Preset library changes and file writes are not reversed by setup Undo/Redo.

## Importing Existing Switchers

Selecting a part imports readable resource-switching configurations from `ModuleManager.ConfigCache`, with GameDatabase as a fallback. Independent cosmetic B9 modules are not treated as fuel switchers. Imported setups retain partial fills, subtype identities and supported metadata.

### Restricted editing

Configurations with ancillary settings such as linked geometry, texture changes, upgrades or other unsupported options can sometimes be imported for restricted editing. The original setup/resource structure is locked; names, capacities, fills and mass/cost adjustments can be edited where supported. In-place output preserves the original switcher and ancillary configuration rather than freely converting it.

**Ignore unsupported settings** is off by default and resets on selecting a part. Enabling it can unlock setup/resource editing and additional output formats for readable imports, but conversion may lose ancillary settings. Hard errors such as ambiguous module identity, multiple independent fuel modules, unresolved or malformed definitions and unsupported B9 resource overrides can still block generation. Review warnings before proceeding.

B9-specific metadata and nominal linked volume behavior are retained where supported. Firespitter and Interstellar initial resource amounts are converted to fill percentages when generating B9 output, including mixed fill percentages.

For replacement output, enable the applicable **Replace imported fuel switcher** or **Edit imported fuel switcher in place** confirmation before saving. Previewing and copying do not require this confirmation. Generated patches depend on the original effective module layout; review them if the installed mods change.

To re-import an original switcher after an already applied generated patch, move the generated patch outside GameData and restart KSP, then select the original part again. Alternatively, use **Load...** to restore a compatible saved editor snapshot.

## Importing External Configurations

No craft part is required. On the **Part** tab, enter a CFG file path and click **Import file**, or copy CFG text and click **Import clipboard**.

Supported inputs include a plain `PART`, stock `RESOURCE` blocks or a single resource-switching `MODULE`, optionally with referenced B9 tank definitions. ModuleManager patch operations, ambiguous inputs and incomplete configurations are not supported. Resource definitions must be installed for generation.

Imported capacities provide the volume basis without a model. External imports produce **Drop-in config** only; select an installed part to create a ModuleManager patch.

## Preview and Comparison

Opening **Preview** or **Comparison** automatically regenerates the configuration. **Refresh preview** regenerates it manually. Filters include All, Stock, B9, Firespitter and IFS.

Comparison displays original and generated text side by side, with unmatched lines highlighted. The original pane contains only fuel-switching modules and referenced B9 tank definitions, or stock resources when no fuel switcher is present. Unrelated part fields and cosmetic modules are excluded. The original snapshot remains independent of edits and preview filters.

Comparison is textual; it does not execute or simulate ModuleManager. Saving or copying always regenerates the full selected output, regardless of the preview filter.

## Generating Configurations

### Patch and drop-in modes

- **Patch** (default) creates a ModuleManager CFG targeting the selected installed part. The default patch name is `<internal tank name>-<modName>-fuelSwitchPatch`, with `.cfg` appended when needed. Use **Save ModuleManager patch** on Generate.
- **Drop-in config** produces insertion blocks for manual integration, saved outside GameData with **Save drop-in config**. Replace the corresponding original resource/switcher blocks rather than appending duplicates. B9 tank definitions belong outside the `PART` node.
- **Copy config to clipboard** copies the complete generated text without writing a file.

### Switcher priority

Choose any combination of Stock Resources, B9 Part Switch, Firespitter and Interstellar Fuel Switch. Conditional output is generated even when a selected switcher is not installed.

```text
B9 > Firespitter > Interstellar
```

Stock resources provide a fallback when none of the selected switchers is installed, or stock-only output when no switcher is selected. They use the first setup. Switcher branches remove managed stock resources to avoid duplicates. Empty setups are supported for stock/B9 output but not FS/IFS.

Existing filenames require overwrite confirmation; Cancel leaves the file unchanged. Conflicting patches for other parts are rejected. Restart KSP after saving or deleting an active patch. Generated patches alter part definitions rather than the current craft directly.

## Loading Saved Configurations

Click **Load...** next to **Part** to browse saved files in either **Generated patches** or **Drop-in exports**. Selecting a file previews its text immediately.

- **Load for editing** enables raw CFG text editing.
- **Save CFG** saves edits, subject to overwrite confirmation and external-change checks.
- **Discard edits** restores the previously loaded text; **Copy CFG** copies the displayed text.
- **Delete config** requires **Confirm delete**.
- **Open in setup editor** restores a compatible generated patch into the visual editor, replacing the current editing session.

New generated patches include a versioned, checksum-bound editor snapshot in comments. Legacy patches, drop-in exports and manually edited files without a valid compatible snapshot remain available for raw text editing. Save or discard dirty text before changing files or folders, or closing the browser. Keep backups of manually edited configurations.

## Undo, Redo and Clear

**Undo** and **Redo** on the editing tabs retain up to 100 editable states, including setup/resource changes, imports, ratio and preset application, output settings, capacity limits and mass/cost edits. Selecting a new craft part starts a new history. Filesystem writes and clipboard operations cannot be undone.

**Clear** resets the current editing session to the Part tab and discards selection, imported configuration, setups, warnings, previews and edit history. Closing the main window or using the toolbar to close it performs the same reset. Saved configurations, presets, clipboard contents, skin preference and window positions remain intact.

## Engine Ratio Scanner

EngineRatioScanner is a separate .NET Framework 4.8 project and DLL. It runs at the main menu after the part loader and ModuleManager, scanning loaded engine modules, derived and multimode engines, nested propellant variants and Interstellar FuelConfiguration declarations. Duplicate normalized mixtures are combined into one summary entry. IntakeAir and ElectricCharge are excluded before normalization; no craft or part is modified.

The scanner logs resource ratios, densities, liters per unit, unit/volume/mass percentages and capacity per 1,000 L to `KSP.log` with the prefix `[FuelSwitchConfigurator:EngineRatios]`. Runtime-only engine changes and unresolved variant overrides may not be represented.

Public API for other mods:

```csharp
if (EngineRatioScanner.EngineRatioScanner.IsReady)
{
    var mixtures = EngineRatioScanner.EngineRatioScanner.Ratios;
    // Read-only collection of normalized tank mixtures.
}
```

## File Locations

All paths are relative to the KSP installation root.

| Path | Contents |
| --- | --- |
| `GameData/FuelSwitchConfigurator/Plugins/` | Configurator and scanner DLLs |
| `GameData/FuelSwitchConfigurator/Generated/` | Saved ModuleManager patches |
| `GameData/FuelSwitchConfigurator/PluginData/FuelPresets.json` | Persistent preset library |
| `FuelSwitchConfiguratorExports/` | Drop-in CFG exports, outside GameData |
| `FuelSwitchConfiguratorPresets/` | Preset sharing JSON, outside GameData |
| `GameData/ModuleManager.ConfigCache` | Effective part configuration used for import when available |
| `KSP.log` | Scanner output and diagnostics |

## Compatibility and Limitations

- CryoTanks overrides generated B9 configurations; review the effective configuration when using it.
- Independent B9 visual modules can coexist with fuel modules. Switchers combining resource and geometry changes have import/conversion restrictions; this tool does not translate mesh, attachment-node or texture-switching behavior between switchers.
- A generated patch affects all instances of its targeted part definition after restart. Back up craft and save files before changing resource layouts or setup order.
- Capacity estimates and nominal mass/cost calculations are not substitutes for in-game validation. Review generated CFGs, especially restricted imports and manually overridden volumes.

## Source Organization

The main configurator project is in `Source/`. `EditorWindow` in `FuelSwitchConfigurator.cs` coordinates the Unity editor lifecycle, selection, configuration imports, saves, edit history and shared session state. The following dedicated classes are defined in separate source files and use the same editor state rather than maintaining independent copies:

| Source file | Responsibility |
|---|---|
| `EditorUi.cs` | IMGUI windows, panes, controls, display and input handling |
| `ConfigEmitter.cs` | ModuleManager patches, drop-in CFG blocks and original-config text |
| `SnapshotSerializer.cs` | Versioned binary editor snapshots and the hashed CFG comment envelope |
| `PresetManager.cs` | Preset library, JSON validation, import/export, queued actions and application |
| `VolumeMath.cs` | Model bounds, resource volumes, tank limits, proportional scaling and resource allocation |

The classes are private implementation components of `EditorWindow`; the snapshot serializer is static and works on explicit snapshot data. The separate `EngineRatioScanner` project remains unchanged. This organization does not introduce a new patch, preset or saved-snapshot format.

When upgrading a source checkout from before 0.1.2.40, copy the complete `Source/` directory, including `FuelSwitchConfigurator.csproj` and all five new C# files. Reload the project or reopen the solution in Visual Studio, then clean and rebuild. The five files must have Build Action set to Compile. They are part of the same assembly, not separate DLLs.

## License

See [License.md](License.md) for license terms.
