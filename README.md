# FuelSwitchConfigurator

FuelSwitchConfigurator is a KSP editor tool for creating, importing, editing, and exporting fuel-switching configurations for:

- Stock resources
- B9 Part Switch
- Firespitter
- Interstellar Fuel Switch

It can generate patches even when no fuel-switching mod is currently installed.  It can also be used to convert from one fuel switcher config to another, as long as all options are supported

---

## Requirements

Install the following dependencies:

- ModuleManager
- ToolbarController
- ClickThroughBlocker
- SpaceTuxLibrary

Then copy:

```text
GameData/FuelSwitchConfigurator
```

into your KSP `GameData` directory.

---

## Features

### Editor

- Supports both the stock toolbar and Blizzy's Toolbar through ToolbarController.
- Drag configuration windows from any unused area, not just the title bar.
- Uses ClickThroughBlocker to prevent accidental editor interactions.
- Part selection temporarily locks editor controls until mouse release.
- Cancel part selection at any time.
- Toggle between Stock KSP and Unity skins.
- Skin preference is saved between sessions.

### Supported Outputs

Generate patches for any combination of:

- Stock Resources
- B9 Part Switch
- Firespitter
- Interstellar Fuel Switch

### Setup Management

- Create and remove named fuel setups.
- At least one setup must always exist.
- Setup names:
  - Must be unique (case-insensitive)
  - May contain letters, numbers, spaces, `_`, `-`, and `.`
- Setup names are reused in generated switcher labels.

### Resource Management

Resource selection includes:

- Searchable resource picker
- Multi-select support
- Persistent selection editing
- Automatic capacity distribution for newly added resources
- Configurable fill percentages

Formula:

```text
Initial Amount = Capacity × (Fill / 100)
```

---

## Generating Patches

Preview generated patches before saving.

Restart KSP after saving for patches to take effect.

### Switcher Priority

When multiple switchers are installed:

```text
B9 > Firespitter > Interstellar
```

Stock Resources act as:

- A fallback when no selected switcher is installed
- A stock-only output when no switchers are selected

---

## Tank Capacity Calculation

FuelSwitchConfigurator estimates available tank volume using the part prefab's mesh bounds.

### Capacity Rules

- 1 m³ = 1000 L
- Estimated usable volume = 80% of mesh volume
- Volume is capped by the largest imported or original setup when available

### Resource Volume Assumptions

When no explicit volume is defined:

| Resource | Volume |
|----------|---------|
| LiquidFuel | 5 L/unit |
| Oxidizer | 5 L/unit |
| MonoPropellant | 5 L/unit |
| SolidFuel | 5 L/unit |
| Ore | 5 L/unit |
| Everything else | 1 L/unit |

### Notes

- Calculations use the part prefab, not resized craft instances.
- Maximum capacity consumes space even when empty.
- All setups are validated before export.
- Existing oversized setups must be corrected manually.
- Patch generation is blocked when no reliable capacity estimate can be obtained.

### B9 Output

```text
baseVolume = calculated tank capacity
unitsPerVolume = capacity / baseVolume
```

---

## Importing Existing Switchers

Simple fuel-only switchers can be imported from:

```text
ModuleManager.ConfigCache
```

including partial fills.

### Supported

- Existing fuel setups
- Partial fills
- B9 fuel modules
- Independent B9 visual-switching modules

### Blocked Conversions

Conversion is prevented when:

- Unsupported geometry is detected
- Linked modules are present
- Mass or cost modifiers are non-zero
- Unsupported switcher options are present

### Replacing a Generated Patch

1. Remove or move the generated patch outside `GameData`.
2. Restart KSP.
3. Re-import the original fuel switcher.

> Generated patches modify part definitions, not existing craft. Back up saves and craft files first.

---

# Engine Ratio Scanner

*Version 0.1.2.7*

Runs automatically at the main menu and logs results to:

```text
KSP.log
```

using the prefix:

```text
[FuelSwitchConfigurator:EngineRatios]
```

## Scans

- ModuleEngines
- Derived engine modules
- Multi-mode engines
- Nested PROPELLANT variants
- Interstellar FuelConfiguration definitions

## Logged Data

- Resource ratios
- Resource density
- Liters per unit
- Unit percentage
- Volume percentage
- Mass percentage
- Capacity per 1000 liters

### Notes

- IntakeAir is excluded.
- ElectricCharge is included.
- Parts and craft are never modified.

To reduce spam, duplicate mixtures are combined into a single normalized entry.

---

# Separate Engine Ratio Scanner

*Version 0.1.2.8*

A standalone .NET Framework 4.8 DLL is included.

Install both DLLs into:

```text
GameData/FuelSwitchConfigurator/Plugins
```

Public API:

```csharp
EngineRatioScanner.EngineRatioScanner.Ratios
```

Available once:

```csharp
IsReady == true
```

## Apply Tank Ratio

1. Select a setup.
2. Click **Apply Tank Ratio...**
3. Search for a mixture.
4. Select a result.
5. Click **Apply**.

This:

- Preserves the setup name
- Replaces all resources in the setup
- Uses the full estimated tank volume
- Sets fill to 100%


# Misc Notes

- Cryotanks overrides any B9PartSwitch configs generated by this mod
- 
- Importing switch configs which change meshes, attachment nodes or anything other than resources is not supported.
- B9PartSwitch allows multiple modules, with each module controling one or more settings.  This is allowed as long as any B9 module which controls resources doesn't control anything else
