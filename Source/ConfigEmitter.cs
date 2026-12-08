using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace FuelSwitchConfigurator
{
    public partial class EditorWindow
    {
        // ModuleManager patches, drop-in CFG blocks and original-config rendering.
        sealed class ConfigEmitter
        {
            readonly EditorWindow editor;
            public ConfigEmitter(EditorWindow editor) { this.editor = editor; }

            // Capture the relevant original blocks at import time, independent of subsequent edits.
            public static string OriginalFuelConfig(ConfigNode definition, ConfigNode[] candidates, ConfigNode[] tankDefs)
            {
                if (candidates.Length == 0)
                    return string.Join("\n", definition.GetNodes("RESOURCE").Select(NodeText).ToArray());

                var blocks = new List<ConfigNode>(candidates);
                var referencedTanks = new HashSet<string>(StringComparer.Ordinal);
                foreach (ConfigNode module in candidates)
                {
                    if (module.GetValue("name") != "ModuleB9PartSwitch") continue;
                    foreach (ConfigNode subtype in module.GetNodes("SUBTYPE"))
                    {
                        string tank = subtype.GetValue("tankType");
                        if (!string.IsNullOrEmpty(tank)) referencedTanks.Add(tank);
                    }
                }
                blocks.AddRange(tankDefs.Where(t => referencedTanks.Contains(t.GetValue("name"))).Distinct());
                return string.Join("\n", blocks.Select(NodeText).ToArray());
            }

            static string NodeText(ConfigNode node)
            {
                var sb = new StringBuilder(); EmitNode(sb, node, ""); 
                return sb.ToString();
            }
            static string Initial(Fuel fuel)
            {
                return Fmt(Parse(fuel.Capacity) * (Parse(fuel.Fill) / 100));
            }

            static string SetupId(string name)
            {
                // Escape underscores and spaces separately to avoid identifier collisions.
                return name.Replace("_", "_u").Replace(" ", "_s").Replace("/", "_f");
            }

            public string Generate()
            {
                var sb=new StringBuilder();
                editor.previewSections.Clear();
                string p=editor.configPartName;
                string prefix="FSC_"+p.Replace('.','_').Replace('-','_');
                var resources=editor.setups.SelectMany(s=>s.Fuels).Select(f=>f.Name).Concat(editor.originalResources).Distinct().ToArray();
                if (editor.dropInConfig)
                    sb.AppendLine("// Drop-in configuration for " + p + "\n// Replace existing managed RESOURCE and fuel switch MODULE nodes in the original PART.\n// Keep unrelated modules. Place B9_TANK_TYPE definitions at file root, not inside PART.\n// These are insertion blocks, not a complete PART or a ModuleManager replacement patch.\n");
                if (editor.ignoreUnsupported && editor.imported != null)
                    sb.AppendLine("// Ignore unsupported settings enabled: conversion may discard ancillary settings. Review all linked modules.");
                if (editor.RestrictedOutput && !editor.EditB9)
                {
                    EmitRestrictedListSwitcher(sb, p);
                    editor.previewSections[editor.imported.GetValue("name") == "FSfuelSwitch" ? 3 : 4] = sb.ToString();
                    return sb.ToString();
                }
                string sectionHeader = sb.ToString();
                int sectionStart = sb.Length;
                if (editor.EditB9)
                {
                    EmitExistingB9(sb, p, prefix);
                }
                else if(editor.b9)
                {
                    foreach(var s in editor.setups.Where(x=>x.Fuels.Count>0))
                    {
                        sb.AppendLine("B9_TANK_TYPE:NEEDS[B9PartSwitch]\n{\n    name = "+prefix+"_"+SetupId(s.Name)+"\n    tankMass = 0\n    tankCost = 0");
                        foreach(var f in s.Fuels)sb.AppendLine("    RESOURCE\n    {\n        name = "+f.Name+"\n        unitsPerVolume = "+Fmt(Parse(f.Capacity) / editor.Volume.EffectiveTankVolume)+"\n        percentFilled = "+f.Fill+"\n    }");
                        sb.AppendLine("}\n");
                    }
                }
                if(editor.b9 && !editor.EditB9)Emit(sb,"B9PartSwitch","ModuleB9PartSwitch",p,prefix,resources);
                if (editor.b9) editor.previewSections[2] = sectionHeader + sb.ToString(sectionStart, sb.Length - sectionStart);
                sectionStart = sb.Length;
                if(editor.fs)Emit(sb,"Firespitter"+(editor.b9?",!B9PartSwitch":""),"FSfuelSwitch",p,prefix,resources);
                if (editor.fs) editor.previewSections[3] = sectionHeader + sb.ToString(sectionStart, sb.Length - sectionStart);
                sectionStart = sb.Length;
                if(editor.ifs)Emit(sb,"InterstellarFuelSwitch"+(editor.b9?",!B9PartSwitch":"")+(editor.fs?",!Firespitter":""),"InterstellarFuelSwitch",p,prefix,resources);
                if (editor.ifs) editor.previewSections[4] = sectionHeader + sb.ToString(sectionStart, sb.Length - sectionStart);
                sectionStart = sb.Length;
                if (editor.stock)
                {
                    var exclusions = new List<string>();
                    if (editor.b9) exclusions.Add("!B9PartSwitch");
                    if (editor.fs) exclusions.Add("!Firespitter");
                    if (editor.ifs) exclusions.Add("!InterstellarFuelSwitch");
                    Emit(sb, string.Join(",", exclusions.ToArray()), null, p, prefix, resources);
                    editor.previewSections[1] = sectionHeader + sb.ToString(sectionStart, sb.Length - sectionStart);
                }
                return sb.ToString();
            }
            // Write a private tank definition per setup, retaining the original tank's
            // non-resource metadata. Do not alter shared B9_TANK_TYPE definitions.
            static void EmitNode(StringBuilder sb, ConfigNode node, string indent)
            {
                sb.AppendLine(indent + node.name);
                sb.AppendLine(indent + "{");
                foreach (ConfigNode.Value v in node.values)
                    sb.AppendLine(indent + "    " + v.name + " = " + v.value);
                foreach (ConfigNode child in node.nodes) EmitNode(sb, child, indent + "    ");
                sb.AppendLine(indent + "}");
            }

            static void EmitRawSettings(StringBuilder sb, ConfigNode original, string indent,
                string[] editedValues, string[] editedNodes)
            {
                foreach (ConfigNode.Value v in original.values)
                    if (!editedValues.Contains(v.name)) sb.AppendLine(indent + v.name + " = " + v.value);
                foreach (ConfigNode node in original.nodes)
                    if (!editedNodes.Contains(node.name)) EmitNode(sb, node, indent);
            }

            // Re-emit imported ancillary data explicitly in the in-place patch.
            // Remove all occurrences before restoring them, so repeated values and
            // nested nodes do not accumulate on the existing module or subtype.
            static void EmitPreservedSettings(StringBuilder sb, ConfigNode original, string indent,
                string[] editedValues, string[] editedNodes)
            {
                foreach (var group in original.values.Cast<ConfigNode.Value>()
                    .Where(v => !editedValues.Contains(v.name)).GroupBy(v => v.name))
                {
                    if (!Safe(group.Key)) throw new Exception("Cannot safely write imported field: " + group.Key);
                    sb.AppendLine(indent + "!" + group.Key + ",* = DELETE");
                    foreach (ConfigNode.Value value in group)
                        sb.AppendLine(indent + value.name + " = " + value.value);
                }
                foreach (var group in original.nodes.Cast<ConfigNode>()
                    .Where(n => !editedNodes.Contains(n.name)).GroupBy(n => n.name))
                {
                    if (!Safe(group.Key)) throw new Exception("Cannot safely write imported node: " + group.Key);
                    sb.AppendLine(indent + "!" + group.Key + ",* {}");
                    foreach (ConfigNode node in group) EmitNode(sb, node, indent);
                }
            }

            void EmitExistingB9(StringBuilder sb, string p, string prefix)
            {
                string id = editor.imported.GetValue("moduleID");
                string selector = !string.IsNullOrEmpty(id) && Safe(id)
                    ? "MODULE[ModuleB9PartSwitch]:HAS[#moduleID[" + id + "]]"
                    : "MODULE[ModuleB9PartSwitch]," + editor.sourceIndex;
                string guard = !string.IsNullOrEmpty(id) && Safe(id)
                    ? "MODULE[ModuleB9PartSwitch]:HAS[#moduleID[" + id + "]]," : "MODULE[ModuleB9PartSwitch],";
                var tankNames = new Dictionary<Setup, string>();
                foreach (Setup setup in editor.setups)
                {
                    string tankName = prefix + "_" + SetupId(setup.Name);
                    tankNames[setup] = setup.Fuels.Count == 0 && setup.OriginalTank == null ? "Structural" : tankName;
                    if (tankNames[setup] == "Structural") continue;
                    double nominal = setup.OriginalSubtype == null ? Number(editor.imported, "baseVolume", 0) : setup.B9Volume;
                    if (!(nominal > 0)) throw new Exception("No positive nominal B9 volume for " + setup.Name);
                    sb.AppendLine("B9_TANK_TYPE:NEEDS[B9PartSwitch]\n{\n    name = " + tankName);
                    if (setup.OriginalTank != null)
                    {
                        foreach (ConfigNode.Value v in setup.OriginalTank.values)
                            if (v.name != "name") sb.AppendLine("    " + v.name + " = " + v.value);
                        foreach (ConfigNode child in setup.OriginalTank.nodes)
                            if (child.name != "RESOURCE") EmitNode(sb, child, "    ");
                    }
                    else sb.AppendLine("    tankMass = 0\n    tankCost = 0");
                    foreach (Fuel f in setup.Fuels)
                    {
                        sb.AppendLine("    RESOURCE\n    {\n        name = " + f.Name + "\n        unitsPerVolume = " + Fmt(Parse(f.Capacity) / nominal) + "\n        percentFilled = " + f.Fill);
                        ConfigNode original = setup.OriginalTank == null ? null : setup.OriginalTank.GetNodes("RESOURCE").FirstOrDefault(x => x.GetValue("name") == f.Name);
                        if (original != null)
                        {
                            foreach (ConfigNode.Value v in original.values)
                                if (v.name != "name" && v.name != "unitsPerVolume" && v.name != "percentFilled") sb.AppendLine("        " + v.name + " = " + v.value);
                            foreach (ConfigNode child in original.nodes) EmitNode(sb, child, "        ");
                        }
                        sb.AppendLine("    }");
                    }
                    sb.AppendLine("}\n");
                }
                if (editor.dropInConfig)
                {
                    sb.AppendLine("// Insert the following module inside PART (replacing the original fuel module).\nMODULE:NEEDS[B9PartSwitch]\n{");
                    EmitRawSettings(sb, editor.imported, "    ", new string[0], new[] { "SUBTYPE" });
                    EmitOrderedB9Subtypes(sb, tankNames, "    ");
                    sb.AppendLine("}\n");
                    return;
                }
                sb.AppendLine("@PART[" + p + "]:HAS[" + guard + "!MODULE[ModuleFuelTanks]]:NEEDS[B9PartSwitch]:FINAL\n{");
                foreach (string resource in editor.originalResources.OrderBy(x => x, StringComparer.Ordinal))
                    if (Safe(resource)) sb.AppendLine("    !RESOURCE[" + resource + "] {}");
                sb.AppendLine("    @" + selector + "\n    {");
                EmitPreservedSettings(sb, editor.imported, "        ", new[] { "name" }, new[] { "SUBTYPE" });
                // Rebuild only the subtype list, preserving identities and all metadata.
                sb.AppendLine("        !SUBTYPE,* {}");
                EmitOrderedB9Subtypes(sb, tankNames, "        ");
                sb.AppendLine("    }\n}\n");
            }

            static string ReserveNewB9SubtypeName(HashSet<string> names, string stem)
            {
                if (names.Add(stem)) return stem;
                // At most names.Count occupied candidates; one more must be free.
                long limit = (long)names.Count + 1;
                for (long i = 1; i <= limit; i++)
                {
                    string candidate = stem + "_new" + (i == 1 ? "" : i.ToString(CultureInfo.InvariantCulture));
                    if (names.Add(candidate)) return candidate;
                }
                throw new InvalidOperationException("Unable to allocate a unique B9 subtype name: " + stem);
            }

            string NewB9SubtypePriority()
            {
                // Keep new subtypes below retained imported subtypes, even when
                // imported priorities are zero or negative. B9 uses float priorities.
                float lowest = float.PositiveInfinity;
                foreach (Setup setup in editor.setups)
                {
                    if (setup.OriginalIndex < 0 || setup.OriginalSubtype == null) continue;
                    float priority = (float)Number(setup.OriginalSubtype, "defaultSubtypePriority", 0);
                    if (float.IsInfinity(priority)) throw new Exception("Invalid B9 defaultSubtypePriority for " + setup.Name);
                    lowest = Math.Min(lowest, priority);
                }
                if (lowest > 0) return "0";
                double lower = (double)lowest - Math.Max(1.0, Math.Abs((double)lowest) * 0.000001);
                // No finite float is smaller than float.MinValue; ties follow B9 ordering.
                return ((float)Math.Max(float.MinValue, lower)).ToString("R", CultureInfo.InvariantCulture);
            }

            void EmitOrderedB9Subtypes(StringBuilder sb, Dictionary<Setup, string> tankNames, string indent)
            {
                var names = new HashSet<string>(editor.imported.GetNodes("SUBTYPE").Select(x => x.GetValue("name")), StringComparer.OrdinalIgnoreCase);
                string newPriority = !editor.defaultChanged && editor.setups.Any(x => x.OriginalIndex < 0) ? NewB9SubtypePriority() : "0";
                foreach (Setup setup in editor.setups)
                {
                    string inner = indent + "    ";
                    sb.AppendLine(indent + "SUBTYPE\n" + indent + "{");
                    if (setup.OriginalSubtype != null)
                        EmitRawSettings(sb, setup.OriginalSubtype, inner, new[] { "name", "title", "tankType", "percentFilled", "addedMass", "addedCost" }.Concat(editor.defaultChanged || setup.OriginalIndex < 0 ? new[] { "defaultSubtypePriority" } : new string[0]).ToArray(), new string[0]);
                    string name = setup.OriginalIndex >= 0 && setup.OriginalSubtype != null ? setup.OriginalSubtype.GetValue("name") : SetupId(setup.Name);
                    if (setup.OriginalIndex < 0) name = ReserveNewB9SubtypeName(names, name);
                    sb.AppendLine(inner + "name = " + name);
                    string title = setup.OriginalSubtype != null && setup.Name == setup.ImportedDisplayName ? setup.OriginalSubtype.GetValue("title") : setup.Name;
                    if (!string.IsNullOrEmpty(title)) sb.AppendLine(inner + "title = " + title);
                    sb.AppendLine(inner + "tankType = " + tankNames[setup]);
                    EmitB9MassCost(sb, setup, inner);
                    if (editor.defaultChanged) sb.AppendLine(inner + "defaultSubtypePriority = " + (setup == editor.setups[0] ? "1" : "0"));
                    else if (setup.OriginalIndex < 0) sb.AppendLine(inner + "defaultSubtypePriority = " + newPriority);
                    sb.AppendLine(indent + "}");
                }
            }
            void EmitRestrictedListSwitcher(StringBuilder sb, string p)
            {
                string type = editor.imported.GetValue("name");
                string labels = type == "FSfuelSwitch" ? "tankGuiNames" : "tankSwitchNames";
                if (editor.imported.HasValue("tankSwitchNames")) labels = "tankSwitchNames";
                else if (editor.imported.HasValue("tankGuiNames")) labels = "tankGuiNames";
                if (editor.dropInConfig)
                {
                    sb.AppendLine("// Insert inside PART, replacing the original fuel module.\nMODULE:NEEDS[" + (type == "FSfuelSwitch" ? "Firespitter" : "InterstellarFuelSwitch") + "]\n{");
                    EmitRawSettings(sb, editor.imported, "    ", new[] { "resourceAmounts", "initialResourceAmounts", labels, "tankMass", "tankCost", "basePartMass" }, new string[0]);
                    EmitListMassCost(sb, type, "    ");
                    sb.AppendLine("    resourceAmounts = " + string.Join(";", editor.setups.Select(x => string.Join(",", x.Fuels.Select(f => f.Capacity).ToArray())).ToArray()));
                    sb.AppendLine("    initialResourceAmounts = " + string.Join(";", editor.setups.Select(x => string.Join(",", x.Fuels.Select(Initial).ToArray())).ToArray()));
                    string[] rawLabels = Split(editor.imported.GetValue(labels), ';');
                    sb.AppendLine("    " + labels + " = " + string.Join(";", editor.setups.Select(x => x.Name == x.ImportedDisplayName && rawLabels.Length == editor.setups.Count ? rawLabels[x.OriginalIndex] : x.Name).ToArray()));
                    sb.AppendLine("}\n");
                    return;
                }
                sb.AppendLine("@PART[" + p + "]:HAS[MODULE[" + type + "],!MODULE[ModuleFuelTanks]]:NEEDS[" + (type == "FSfuelSwitch" ? "Firespitter" : "InterstellarFuelSwitch") + "]:FINAL\n{");
                sb.AppendLine("    @MODULE[" + type + "]," + editor.sourceIndex + "\n    {");
                EmitPreservedSettings(sb, editor.imported, "        ",
                    editor.setups.Any(x => x.Name != x.ImportedDisplayName)
                        ? new[] { "name", "resourceAmounts", "initialResourceAmounts", labels, "tankMass", "tankCost", "basePartMass" }
                        : new[] { "name", "resourceAmounts", "initialResourceAmounts", "tankMass", "tankCost", "basePartMass" }, new string[0]);
                EmitListMassCost(sb, type, "        ", "%");
                sb.AppendLine("        %resourceAmounts = " + string.Join(";", editor.setups.Select(x => string.Join(",", x.Fuels.Select(f => f.Capacity).ToArray())).ToArray()));
                sb.AppendLine("        %initialResourceAmounts = " + string.Join(";", editor.setups.Select(x => string.Join(",", x.Fuels.Select(Initial).ToArray())).ToArray()));
                if (editor.setups.Any(x => x.Name != x.ImportedDisplayName))
                {
                    string[] originalLabels = Split(editor.imported.GetValue(labels), ';');
                    sb.AppendLine("        %" + labels + " = " + string.Join(";", editor.setups.Select(x => x.Name == x.ImportedDisplayName && originalLabels.Length == editor.setups.Count ? originalLabels[x.OriginalIndex] : x.Name).ToArray()));
                }
                sb.AppendLine("    }\n}\n");
            }

            void EmitB9MassCost(StringBuilder sb, Setup setup, string indent)
            {
                if (!string.IsNullOrWhiteSpace(setup.MassAdjustment)) sb.AppendLine(indent + "addedMass = " + Fmt(Parse(setup.MassAdjustment)));
                if (!string.IsNullOrWhiteSpace(setup.CostAdjustment)) sb.AppendLine(indent + "addedCost = " + Fmt(Parse(setup.CostAdjustment)));
            }
            void EmitListMassCost(StringBuilder sb, string module, string indent, string op = "")
            {
                if (editor.HasAdjustment(true)) sb.AppendLine(indent + op + "tankMass = " + string.Join(";", editor.setups.Select(x => Fmt(editor.ListAdjustment(x, true))).ToArray()));
                else if (op != "" && editor.imported.HasValue("tankMass")) sb.AppendLine(indent + "!tankMass = DELETE");
                if (editor.HasAdjustment(false)) sb.AppendLine(indent + op + "tankCost = " + string.Join(";", editor.setups.Select(x => Fmt(editor.ListAdjustment(x, false))).ToArray()));
                else if (op != "" && editor.imported.HasValue("tankCost")) sb.AppendLine(indent + "!tankCost = DELETE");
                if (editor.imported != null && editor.imported.HasValue("basePartMass")) sb.AppendLine(indent + op + "basePartMass = " + Fmt(editor.ConversionBaseMass()));
            }

            void Emit(StringBuilder sb, string needs, string module, string p, string prefix, string[] resources)
            {
                string condition = string.IsNullOrEmpty(needs) ? "" : ":NEEDS[" + needs + "]";
                string indent = editor.dropInConfig ? "" : "    ";
                if (!editor.dropInConfig)
                {
                    string guard = editor.imported == null
                        ? (editor.verifiedCosmeticB9 ? "!MODULE[ModuleB9PartSwitch]:HAS[#moduleID[FSCFuel]]," : "!MODULE[ModuleB9PartSwitch],") + "!MODULE[FSfuelSwitch],!MODULE[InterstellarFuelSwitch],"
                        : "MODULE[" + editor.imported.GetValue("name") + "],";
                    sb.AppendLine("@PART[" + p + "]:HAS[" + guard + "!MODULE[ModuleFuelTanks]]" + condition + ":FINAL\n{");
                    if (editor.imported != null) sb.AppendLine("    !MODULE[" + editor.imported.GetValue("name") + "]," + editor.sourceIndex + " {}");
                    foreach (string r in resources) sb.AppendLine("    !RESOURCE[" + r + "] {}");
                }
                else sb.AppendLine("// Insert the following " + (module ?? "stock RESOURCE") + " block(s) inside PART.");
                if (module == null)
                {
                    sb.AppendLine(indent + "// Setup: " + editor.setups[0].Name);
                    foreach (var f in editor.setups[0].Fuels)
                    {
                        sb.AppendLine(indent + "RESOURCE" + (editor.dropInConfig ? condition : ""));
                        sb.AppendLine(indent + "{");
                        sb.AppendLine(indent + "    name = " + f.Name + "\n" + indent + "    amount = " + Initial(f) + "\n" + indent + "    maxAmount = " + f.Capacity);
                        sb.AppendLine(indent + "}");
                    }
                }
                else
                {
                    sb.AppendLine(indent + "MODULE" + (editor.dropInConfig ? condition : "") + "\n" + indent + "{");
                    string inner = indent + "    ";
                    sb.AppendLine(inner + "name = " + module);
                    if (module == "ModuleB9PartSwitch")
                    {
                        string moduleId = editor.imported != null && editor.imported.GetValue("name") == module && !string.IsNullOrEmpty(editor.imported.GetValue("moduleID")) ? editor.imported.GetValue("moduleID") : "FSCFuel";
                        sb.AppendLine(inner + "moduleID = " + moduleId + "\n" + inner + "switcherDescription = Fuel type\n" + inner + "baseVolume = " + Fmt(editor.Volume.EffectiveTankVolume) + "\n" + inner + "switchInFlight = false");
                        foreach (var setup in editor.setups)
                        {
                            sb.AppendLine(inner + "SUBTYPE\n" + inner + "{");
                            sb.AppendLine(inner + "    name = " + SetupId(setup.Name) + "\n" + inner + "    title = " + setup.Name + "\n" + inner + "    tankType = " + (setup.Fuels.Count == 0 ? "Structural" : prefix + "_" + SetupId(setup.Name)));
                            // A list switcher stores initial amounts per resource. The importer
                            // converts these to percentages; use the edited values on export.
                            // A subtype-wide percentage is valid only for a uniform mixture.
                            if (editor.imported != null &&
                                (editor.imported.GetValue("name") == "FSfuelSwitch" || editor.imported.GetValue("name") == "InterstellarFuelSwitch") &&
                                setup.Fuels.Count > 0)
                            {
                                double fill = Parse(setup.Fuels[0].Fill);
                                if (setup.Fuels.All(f => Parse(f.Fill) == fill))
                                    sb.AppendLine(inner + "    percentFilled = " + Fmt(fill));
                            }
                            EmitB9MassCost(sb, setup, inner + "    ");
                            sb.AppendLine(inner + "    defaultSubtypePriority = " + (setup == editor.setups[0] ? "1" : "0"));
                            sb.AppendLine(inner + "}");
                        }
                    }
                    else
                    {
                        sb.AppendLine(inner + (module == "FSfuelSwitch" ? "tankGuiNames" : "tankSwitchNames") + " = " + string.Join(";", editor.setups.Select(x => x.Name).ToArray()));
                        sb.AppendLine(inner + "resourceNames = " + string.Join(";", editor.setups.Select(x => string.Join(",", x.Fuels.Select(f => f.Name).ToArray())).ToArray()));
                        sb.AppendLine(inner + "resourceAmounts = " + string.Join(";", editor.setups.Select(x => string.Join(",", x.Fuels.Select(f => f.Capacity).ToArray())).ToArray()));
                        sb.AppendLine(inner + "initialResourceAmounts = " + string.Join(";", editor.setups.Select(x => string.Join(",", x.Fuels.Select(Initial).ToArray())).ToArray()));
                        EmitListMassCost(sb, module, inner);
                        bool sameList = editor.imported != null && editor.imported.GetValue("name") == module && !editor.ignoreUnsupported;
                        if (sameList)
                        {
                            foreach (string field in new[] { "displayCurrentTankCost", "displayTankCost" })
                                foreach (string value in editor.imported.GetValues(field)) sb.AppendLine(inner + field + " = " + value);
                            foreach (string field in new[] { "tankResourceMassDivider", "resourceMassDivider", "tankTechReq", "tankTechReqs" })
                            {
                                if (!editor.imported.HasValue(field)) continue;
                                string[] values = Split(editor.imported.GetValue(field), ';');
                                if (values.Length == 1) sb.AppendLine(inner + field + " = " + values[0]);
                                else if (values.Length == editor.originalSetupCount)
                                    sb.AppendLine(inner + field + " = " + string.Join(";", editor.setups.Select(x => x.MetadataIndex >= 0 ? values[x.MetadataIndex] : "0").ToArray()));
                                else throw new Exception("Unsupported list length for " + field);
                            }
                        }
                        sb.AppendLine(inner + "availableInEditor = " + (sameList && editor.imported.HasValue("availableInEditor") ? editor.imported.GetValue("availableInEditor") : "true"));
                        sb.AppendLine(inner + "availableInFlight = " + (sameList && editor.imported.HasValue("availableInFlight") ? editor.imported.GetValue("availableInFlight") : "false"));
                    }
                    sb.AppendLine(indent + "}");
                }
                if (!editor.dropInConfig) sb.AppendLine("}");
                sb.AppendLine();
            }
        }
    }
}
