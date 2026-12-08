using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using RatioScanner = EngineRatioScanner.EngineRatioScanner;

namespace FuelSwitchConfigurator
{
    public partial class EditorWindow
    {
        // Tank geometry, resource-volume lookup, capacity limits and proportional scaling.
        sealed class VolumeMath
        {
            readonly EditorWindow editor;
            public VolumeMath(EditorWindow editor) { this.editor = editor; }

            readonly Dictionary<string, double> litersPerUnit = new Dictionary<string, double>(StringComparer.Ordinal);
            public Dictionary<string, double> CaptureResourceVolumes()
            {
                return new Dictionary<string, double>(litersPerUnit);
            }

            public void RestoreResourceVolumes(Dictionary<string, double> entries)
            {
                litersPerUnit.Clear();
                foreach (var entry in entries) litersPerUnit[entry.Key] = entry.Value;
            }

            public double EffectiveTankVolume
            {
                get
                {
                    if (editor.manualVolume > 0) return editor.manualVolume;
                    // Imported nominal limits and geometry-unavailable fallbacks are authoritative.
                    if (editor.imported != null || editor.partVolumeLiters <= 0 || editor.utilization == DefaultUtilization) return editor.tankVolumeLiters;
                    double estimate = editor.partVolumeLiters * editor.utilization;
                    return editor.originalVolumeCap > 0 ? Math.Min(estimate, editor.originalVolumeCap) : estimate;
                }
            }

            public void CalculatePartVolume()
            {
                editor.partVolumeLiters = editor.tankVolumeLiters = 0;
                editor.volumeProblem = "";
                // Capture original capacity before editing any setup. Never use remaining space.
                double existing = 0;
                foreach (Setup setup in editor.setups)
                    existing = Math.Max(existing, UsedVolume(setup));
                if (editor.part.partInfo.partPrefab != null)
                {
                    double prefabCapacity = 0;
                    foreach (PartResource resource in editor.part.partInfo.partPrefab.Resources)
                        prefabCapacity += resource.maxAmount * ResourceVolume(resource.resourceName);
                    existing = Math.Max(existing, prefabCapacity);
                }
                editor.originalVolumeCap = existing;
                try
                {
                    // A definition-wide patch must not use a resized craft instance.
                    Part model = editor.part.partInfo.partPrefab;
                    if (model == null) throw new Exception("Part prefab unavailable.");
                    Bounds bounds = new Bounds();
                    bool found = false;
                    foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (filter.sharedMesh == null) continue;
                        // Walk the hierarchy explicitly: inactive prefabs are valid owners.
                        Transform owner = filter.transform;
                        while (owner != null && owner.GetComponent<Part>() == null)
                            owner = owner.parent;
                        if (owner != model.transform) continue;
                        if (!filter.GetComponent<MeshRenderer>()) continue;
                        // Prefabs may themselves be inactive: inspect local activation instead.
                        bool active = true;
                        for (Transform t = filter.transform; t != model.transform && t != null; t = t.parent)
                            if (!t.gameObject.activeSelf) { active = false; break; }
                        if (!active) continue; // Renderers may be disabled on loaded prefabs.
                        Bounds b = filter.sharedMesh.bounds;
                        for (int i = 0; i < 8; i++)
                        {
                            Vector3 v = new Vector3((i & 1) == 0 ? b.min.x : b.max.x,
                                (i & 2) == 0 ? b.min.y : b.max.y,
                                (i & 4) == 0 ? b.min.z : b.max.z);
                            v = model.transform.InverseTransformPoint(filter.transform.TransformPoint(v));
                            if (!found) { bounds = new Bounds(v, Vector3.zero); found = true; }
                            else bounds.Encapsulate(v);
                        }
                    }
                    Vector3 scale = model.transform.lossyScale;
                    Vector3 size = bounds.size;
                    editor.partVolumeLiters = 1000.0 * Math.Abs((double)size.x * size.y * size.z * scale.x * scale.y * scale.z);
                    if (!found || !(editor.partVolumeLiters > 0) || double.IsInfinity(editor.partVolumeLiters))
                        throw new Exception("No usable model bounds.");
                    editor.tankVolumeLiters = editor.partVolumeLiters * DefaultUtilization;
                    // Existing tank capacities are a more conservative limit where available.
                    if (existing > 0) editor.tankVolumeLiters = Math.Min(editor.tankVolumeLiters, existing);
                }
                catch (Exception e)
                {
                    editor.partVolumeLiters = 0;
                    editor.tankVolumeLiters = existing > 0 && !double.IsInfinity(existing) ? existing : 0;
                    editor.volumeProblem = editor.tankVolumeLiters > 0
                        ? "Using original tank capacity (geometry unavailable: " + e.Message + ")"
                        : e.Message;
                }
            }

            public void LoadResourceVolumes()
            {
                litersPerUnit.Clear();
                foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("RESOURCE_DEFINITION"))
                {
                    string name = node.GetValue("name");
                    double volume;
                    if (!string.IsNullOrEmpty(name) && double.TryParse(node.GetValue("volume"), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out volume) && volume > 0 && !double.IsInfinity(volume))
                        litersPerUnit[name] = volume;
                }
            }

            public double ResourceVolume(string name)
            {
                double volume;
                if (litersPerUnit.TryGetValue(name, out volume)) return volume;
                switch (name)
                {
                    case "LiquidFuel": case "Oxidizer": case "MonoPropellant": case "SolidFuel": case "Ore": return 5;
                    default: return 1;
                }
            }

            public double UsedVolume(Setup setup, Fuel exclude = null)
            {
                double used = 0;
                foreach (Fuel fuel in setup.Fuels)
                {
                    if (fuel == exclude) continue;
                    double units = Parse(fuel.Capacity);
                    if (units < 0) throw new Exception("Negative resource capacity.");
                    used += units * ResourceVolume(fuel.Name);
                }
                return used;
            }

            public double SetupLimit(Setup setup)
            {
                if (editor.manualVolume > 0) return editor.manualVolume;
                return (editor.EditB9 || editor.RestrictedOutput) && setup != null && setup.OriginalCapacityLiters > 0
                    ? setup.OriginalCapacityLiters : EffectiveTankVolume;
            }

            public double MaxUnits(Setup setup, Fuel fuel)
            {
                return Math.Max(0, SetupLimit(setup) - UsedVolume(setup, fuel)) / ResourceVolume(fuel.Name);
            }

            // Calculate all new amounts before committing, so errors cannot partially change a setup.
            public bool ScaleCapacities(Setup setup, double factor, bool clamp)
            {
                try
                {
                    double used = UsedVolume(setup), limit = SetupLimit(setup);
                    if (!(used > 0) || !(limit > 0) || !(factor > 0) || double.IsInfinity(factor))
                        throw new Exception("Positive capacities, tank volume and multiplier are required.");
                    double maximum = limit / used;
                    bool limited = factor > maximum;
                    if (limited && !clamp) throw new Exception("Multiplier exceeds available tank volume.");
                    factor = Math.Min(factor, maximum);
                    var values = setup.Fuels.Select(f => Parse(f.Capacity) * factor).ToArray();
                    if (values.Any(v => !(v > 0) || double.IsInfinity(v))) throw new Exception("Invalid scaled capacity.");
                    double total = values.Select((v, i) => v * ResourceVolume(setup.Fuels[i].Name)).Sum();
                    if (total > limit + Math.Max(1e-9, limit * 1e-10)) throw new Exception("Scaled capacities exceed tank volume.");
                    for (int i = 0; i < values.Length; i++)
                    {
                        setup.Fuels[i].Capacity = Fmt(values[i]);
                        setup.Fuels[i].CapacityEditText = null;
                    }
                    editor.SetStatus(limited ? "Capacities limited proportionally to available tank volume." : "Capacities scaled.", limited);
                    return true;
                }
                catch (Exception e) { editor.SetStatus(e.Message, true); return false; }
            }

            // Retain existing resource objects and their exact capacities; allocate only new entries.
            public bool TryAllocateResources(Setup target, HashSet<string> selected, string[] available, out List<Fuel> resources)
            {
                var proposed = new Setup();
                proposed.Fuels.AddRange(target.Fuels.Where(x => selected.Contains(x.Name)));
                string[] added = available.Where(name => selected.Contains(name) &&
                    !proposed.Fuels.Any(x => x.Name == name)).ToArray();
                double free = SetupLimit(target) - UsedVolume(proposed);
                resources = null;
                if (added.Length > 0 && !(free > 0)) return false;
                foreach (string name in added)
                {
                    double units = Math.Min(100, free / added.Length / ResourceVolume(name));
                    proposed.Fuels.Add(new Fuel(name, Fmt(units)));
                }
                resources = proposed.Fuels;
                return true;
            }

            public double MixtureVolume(RatioScanner.TankMixture mixture)
            {
                return mixture.Resources.Sum(r => r.FuelRatio * ResourceVolume(r.Name));
            }

            public List<Fuel> BuildRatioResources(RatioScanner.TankMixture mixture, Setup target)
            {
                // Use the same volume definitions as the editor's capacity validator.
                double total = MixtureVolume(mixture);
                if (!(total > 0) || double.IsInfinity(total)) throw new Exception("Invalid mixture volume.");
                var proposed = new Setup();
                foreach (var resource in mixture.Resources)
                {
                    if (PartResourceLibrary.Instance.GetDefinition(resource.Name) == null)
                        throw new Exception("Unknown resource: " + resource.Name);
                    double units = SetupLimit(target) * (resource.FuelRatio / total);
                    if (!(units > 0) || double.IsInfinity(units)) throw new Exception("Invalid resource capacity.");
                    proposed.Fuels.Add(new Fuel(resource.Name, Fmt(units), "100"));
                }
                if (UsedVolume(proposed) > SetupLimit(target))
                {
                    double factor = SetupLimit(target) / UsedVolume(proposed) * (1 - 1e-14);
                    foreach (var fuel in proposed.Fuels) fuel.Capacity = Fmt(Parse(fuel.Capacity) * factor);
                }
                if (UsedVolume(proposed) > SetupLimit(target)) throw new Exception("Mixture exceeds tank capacity.");
                return proposed.Fuels;
            }

            public List<Fuel> ScalePreset(PresetSetup source, Setup target)
            {
                double limit = SetupLimit(target);
                if (source.fuels.Length == 0)
                {
                    if (editor.fs || editor.ifs) throw new Exception("Empty setups are not supported by Firespitter or IFS.");
                    return new List<Fuel>();
                }
                if (!PositiveFinite(limit)) throw new Exception("No usable destination tank volume.");
                foreach (var f in source.fuels)
                    if (PartResourceLibrary.Instance.GetDefinition(f.name) == null) throw new Exception("Missing resource: " + f.name);
                double volume = source.fuels.Sum(f => f.weight * ResourceVolume(f.name));
                if (!PositiveFinite(volume)) throw new Exception("Invalid preset volume.");
                var result = source.fuels.Select(f => new Fuel(f.name, Fmt(limit * (f.weight / volume)), Fmt(f.fill))).ToList();
                if (result.Any(f => !PositiveFinite(Parse(f.Capacity))) || UsedVolume(new Setup { Fuels = result }) > limit + Math.Max(1e-9, limit * 1e-10)) throw new Exception("Scaled preset exceeds tank capacity or has an invalid resource amount.");
                return result;
            }
        }
    }
}
