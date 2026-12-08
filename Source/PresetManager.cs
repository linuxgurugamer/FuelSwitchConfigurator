using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using RatioScanner = EngineRatioScanner.EngineRatioScanner;

namespace FuelSwitchConfigurator
{
    public partial class EditorWindow
    {
        // Preset library state, portable JSON, import/export and setup application.
        sealed class PresetManager
        {
            readonly EditorWindow editor;
            public PresetManager(EditorWindow editor) { this.editor = editor; }

            public readonly List<FuelPreset> presets = new List<FuelPreset>();
            public bool presetsLoaded, showPresetRatios;
            string presetDiskText;
            public string presetName = "", presetCategory = "General", presetFilter = "", presetFile = "FuelPresets.json", presetRatioSearch = "";
            public FuelPreset selectedPreset;
            public RatioScanner.TankMixture presetRatio;
            public Vector2 presetListScroll, presetDetailScroll, presetRatioScroll;
            Action pendingPresetAction;
            const int MaxPresetBytes = 4 * 1024 * 1024;
            string PresetLibraryPath() { return Path.Combine(KSPUtil.ApplicationRootPath, "GameData/FuelSwitchConfigurator/PluginData/FuelPresets.json"); }
            public string PresetSharePath()
            {
                string name = presetFile.Trim();
                if (name.Length == 0) throw new Exception("Enter a preset filename.");
                if (!name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) name += ".json";
                if (name.Length > 128 || !Safe(name) || name.StartsWith(".") || name.Contains("..")) throw new Exception("Enter a JSON filename without a directory path.");
                string stem = name.Split('.')[0].ToUpperInvariant();
                if (new[] { "CON", "PRN", "AUX", "NUL" }.Contains(stem) ||
                    (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && stem[3] >= '1' && stem[3] <= '9'))
                    throw new Exception("Reserved preset filename.");
                return Path.Combine(KSPUtil.ApplicationRootPath, "FuelSwitchConfiguratorPresets", name);
            }
            static void ValidatePresetDocument(PresetDocument doc)
            {
                if (doc == null || doc.version != 1 || doc.presets == null || doc.presets.Length > 1000) throw new Exception("Invalid or unsupported preset document.");
                foreach (var p in doc.presets)
                {
                    if (p == null || string.IsNullOrWhiteSpace(p.name) || p.name.Length > 200 || string.IsNullOrWhiteSpace(p.category) || p.category.Length > 100 ||
                        p.setups == null || p.setups.Length == 0 || p.setups.Length > 200 || (!p.group && p.setups.Length != 1)) throw new Exception("Invalid preset name, category or setup count.");
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var s in p.setups)
                    {
                        if (s == null || !SafeSetupName(s.name) || s.name.Length > 200 || !names.Add(s.name) || s.fuels == null || s.fuels.Length > 200) throw new Exception("Invalid preset setup.");
                        var resources = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var f in s.fuels)
                            if (f == null || !Safe(f.name) || !resources.Add(f.name) || !PositiveFinite(f.weight) || double.IsNaN(f.fill) || f.fill < 0 || f.fill > 100) throw new Exception("Invalid preset resource.");
                        if (s.fuels.Length > 0 && !PositiveFinite(s.fuels.Sum(f => f.weight))) throw new Exception("Invalid resource ratio sum.");
                    }
                }
            }
            public static string EncodePresets(IEnumerable<FuelPreset> entries)
            {
                var doc = new PresetDocument { version = 1, presets = entries.ToArray() };
                ValidatePresetDocument(doc);
                string text = JsonUtility.ToJson(doc, true);
                if (Encoding.UTF8.GetByteCount(text) > MaxPresetBytes) throw new Exception("Preset document exceeds 4 MB.");
                return text;
            }
            public static FuelPreset[] DecodePresets(string text)
            {
                if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > MaxPresetBytes) throw new Exception("Empty or oversized preset document.");
                var doc = JsonUtility.FromJson<PresetDocument>(text);
                ValidatePresetDocument(doc);
                return doc.presets;
            }
            public static string ReadPresetFile(string path)
            {
                var info = new FileInfo(path);
                if (info.Length > MaxPresetBytes || (info.Attributes & FileAttributes.ReparsePoint) != 0) throw new Exception("Oversized or linked preset file.");
                return File.ReadAllText(path);
            }
            static void WritePresetFile(string path, string expected, string text)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = Path.Combine(Path.GetDirectoryName(path), ".fsc-preset-" + Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    File.WriteAllText(temp, text, new UTF8Encoding(false));
                    if (expected == null) File.Move(temp, path); // Fails if a new file appeared.
                    else
                    {
                        if (!File.Exists(path) || ReadPresetFile(path) != expected) throw new Exception("Preset file changed on disk; reload before saving.");
                        File.Replace(temp, path, null);
                    }
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            public void ReloadPresets()
            {
                string path = PresetLibraryPath();
                string text = File.Exists(path) ? ReadPresetFile(path) : null;
                var entries = text == null ? new FuelPreset[0] : DecodePresets(text);
                presets.Clear(); presets.AddRange(entries); presetDiskText = text; presetsLoaded = true; selectedPreset = null;
            }
            void CommitPresets(List<FuelPreset> entries)
            {
                if (!presetsLoaded) throw new Exception("Reload the preset library first.");
                string text = EncodePresets(entries);
                WritePresetFile(PresetLibraryPath(), presetDiskText, text);
                presets.Clear(); presets.AddRange(entries); presetDiskText = text;
            }
            static PresetSetup MakePresetSetup(Setup setup)
            {
                var fuels = setup.Fuels.Select(f => new PresetFuel { name = f.Name, weight = Parse(f.Capacity), fill = Parse(f.Fill) }).ToArray();
                double sum = fuels.Sum(f => f.weight);
                if (fuels.Length > 0 && !PositiveFinite(sum)) throw new Exception("Invalid setup capacity.");
                foreach (var f in fuels) f.weight /= sum;
                return new PresetSetup { name = setup.Name.Trim(), fuels = fuels };
            }
            static FuelPreset CopyPreset(FuelPreset source)
            {
                return new FuelPreset
                {
                    name = source.name, category = source.category, group = source.group,
                    setups = source.setups.Select(s => new PresetSetup
                    {
                        name = s.name,
                        fuels = s.fuels.Select(f => new PresetFuel { name = f.name, weight = f.weight, fill = f.fill }).ToArray()
                    }).ToArray()
                };
            }
            public void AddPresets(IEnumerable<FuelPreset> incoming)
            {
                var validated = incoming.ToArray();
                ValidatePresetDocument(new PresetDocument { version = 1, presets = validated });
                var entries = new List<FuelPreset>(presets);
                FuelPreset last = null;
                foreach (var source in validated)
                {
                    var p = CopyPreset(source);
                    string stem = p.name; int n = 2;
                    while (entries.Any(x => string.Equals(x.name, p.name, StringComparison.OrdinalIgnoreCase) && string.Equals(x.category, p.category, StringComparison.OrdinalIgnoreCase)))
                        p.name = stem.Substring(0, Math.Min(stem.Length, 180)) + " (" + n++ + ")";
                    entries.Add(p); last = p;
                }
                CommitPresets(entries); selectedPreset = last; presetFilter = "";
                editor.SetStatus("Preset library saved.", false);
            }
            public void SaveSetupPreset(bool group)
            {
                if (!editor.HasConfiguration || editor.setups.Count == 0) throw new Exception("Select a part and setup first.");
                var items = group ? editor.setups.ToArray() : new[] { editor.setups[editor.tab] };
                AddPresets(new[] { new FuelPreset { name = string.IsNullOrWhiteSpace(presetName) ? (group ? editor.configPartName + " setups" : items[0].Name) : presetName.Trim(),
                    category = string.IsNullOrWhiteSpace(presetCategory) ? "General" : presetCategory.Trim(), group = group, setups = items.Select(MakePresetSetup).ToArray() } });
            }
            public void SaveRatioPreset()
            {
                if (presetRatio == null || !RatioScanner.IsReady) throw new Exception("Select an engine ratio first.");
                var s = new Setup { Name = string.Join(" + ", presetRatio.Resources.Select(r => r.Name)).Replace("+", "-") };
                foreach (var r in presetRatio.Resources) s.Fuels.Add(new Fuel(r.Name, Fmt(r.FuelRatio), "100"));
                // Use a valid setup name even when a scanner label contains unusual characters.
                if (!SafeSetupName(s.Name) || s.Name.Length > 200) s.Name = "Engine mixture";
                AddPresets(new[] { new FuelPreset { name = string.IsNullOrWhiteSpace(presetName) ? presetRatio.Label : presetName.Trim(),
                    category = string.IsNullOrWhiteSpace(presetCategory) ? "Engine ratios" : presetCategory.Trim(), setups = new[] { MakePresetSetup(s) } } });
            }
            public void ApplySelectedPreset(bool add)
            {
                if (!editor.HasConfiguration || selectedPreset == null || editor.setups.Count == 0) throw new Exception("Select a part and preset first.");
                if (!add)
                {
                    if (selectedPreset.group) throw new Exception("Use Add group as setups for a preset group.");
                    var target = editor.setups[editor.tab];
                    var resources = editor.Volume.ScalePreset(selectedPreset.setups[0], target);
                    if (editor.RestrictedEdit && !target.Fuels.Select(f => f.Name).SequenceEqual(resources.Select(f => f.Name))) throw new Exception("Restricted editing requires identical resource names and order.");
                    target.Fuels = resources; // Preserve all destination metadata.
                }
                else
                {
                    if (editor.RestrictedEdit) throw new Exception("Cannot add setups to a restricted import.");
                    var additions = new List<Setup>();
                    var names = new HashSet<string>(editor.setups.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
                    foreach (var source in selectedPreset.setups)
                    {
                        var target = new Setup { Name = source.name }; int n = 2;
                        while (!names.Add(target.Name)) target.Name = source.name + " " + n++;
                        target.Fuels = editor.Volume.ScalePreset(source, target);
                        additions.Add(target);
                    }
                    editor.tab = editor.setups.Count; editor.setups.AddRange(additions); // Commit the entire group only after validation.
                }
                editor.SetStatus("Preset applied at destination tank capacity.", false);
            }
            public void ExportPresets(bool all)
            {
                if (!all && selectedPreset == null) throw new Exception("Select a preset first.");
                string text = EncodePresets(all ? presets.ToArray() : new[] { selectedPreset });
                string path = PresetSharePath();
                string expected = File.Exists(path) ? ReadPresetFile(path) : null;
                Action write = () => { WritePresetFile(path, expected, text); editor.SetStatus("Exported presets: " + path, false); };
                if (expected != null) editor.RequestOverwrite(path, write); else write();
            }
            public void QueuePreset(Action action) { pendingPresetAction = action; }
            public void CancelPending() { pendingPresetAction = null; }
            public void ProcessPending()
            {
                if (pendingPresetAction == null) return;
                Action action = pendingPresetAction; pendingPresetAction = null; RunPresetAction(action);
            }
            public void RunPresetAction(Action action)
            {
                try { action(); }
                catch (Exception e) { editor.SetStatus("Preset: " + e.Message, true); }
            }
        }
    }
}
