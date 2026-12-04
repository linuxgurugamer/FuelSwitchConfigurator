"""Offline structural and arithmetic checks; actual Unity serialization/GUI require KSP."""
import unittest
from pathlib import Path
S=(Path(__file__).resolve().parents[1]/'Source/FuelSwitchConfigurator.cs').read_text()
def section(a,b): return S.split(a,1)[1].split(b,1)[0]
class Presets(unittest.TestCase):
    def test_tab_and_controls(self):
        self.assertIn('case EditorPane.Presets: DrawPresetsPane();',S)
        self.assertIn('|| i == (int)EditorPane.Presets',S)
        self.assertIn('pendingPresetAction = null; RunPresetAction(action);',S)
        pane=section('void DrawPresetsPane()', 'void DrawSwitchersPane(')
        for text in ('Save setup as preset','Save all setups as group','Save engine ratio as preset','Apply preset','Add preset/group as setups','Import file','Export selected','Export all','Import clipboard','Filter name/category'):
            self.assertIn(text,pane)
    def test_normalization_and_scaling(self):
        self.assertIn('f.weight /= sum',S)
        self.assertIn('limit * (f.weight / volume)',S)
        self.assertIn('f.weight * ResourceVolume(f.name)',S)
        for weights,volumes,limit in [([9,11],[5,5],2000),([1,4],[1,5],1234.5),([1],[2.5],40)]:
            scaled=[limit*w/sum(a*b for a,b in zip(weights,volumes)) for w in weights]
            self.assertAlmostEqual(sum(a*b for a,b in zip(scaled,volumes)),limit)
            for i in range(len(weights)): self.assertAlmostEqual(scaled[i]/scaled[0],weights[i]/weights[0])
        scale=section('List<Fuel> ScalePreset(', 'void ApplySelectedPreset(')
        self.assertIn('SetupLimit(target)',scale)
        self.assertIn('Missing resource:',scale)
        self.assertIn('Fmt(f.fill)',scale)
    def test_atomic_application(self):
        m=section('void ApplySelectedPreset(', 'void ExportPresets(')
        self.assertLess(m.index('ScalePreset(selectedPreset.setups[0], target)'),m.index('target.Fuels = resources'))
        self.assertLess(m.index('SequenceEqual(resources.Select'),m.index('target.Fuels = resources'))
        self.assertLess(m.index('additions.Add(target)'),m.index('setups.AddRange(additions)'))
        self.assertIn('if (RestrictedEdit) throw',m)
        self.assertNotIn('target.MassAdjustment =',m)
    def test_persistence_and_sharing(self):
        self.assertIn('GameData/FuelSwitchConfigurator/PluginData/FuelPresets.json',S)
        self.assertIn('JsonUtility.ToJson(doc, true)',S)
        self.assertIn('JsonUtility.FromJson<PresetDocument>',S)
        self.assertIn('doc.version != 1',S)
        self.assertIn('File.Replace(temp, path, null)',S)
        self.assertIn('RequestOverwrite(path, write)',S)
        self.assertIn('ReadPresetFile(path) != expected',S)
        self.assertIn('p.category, StringComparison.OrdinalIgnoreCase',S)
    def test_scanner(self):
        self.assertIn('RatioScanner.Ratios',S)
        self.assertIn('new Fuel(r.Name, Fmt(r.FuelRatio), "100")',S)
        self.assertIn('!RatioScanner.IsReady',S)
if __name__=='__main__': unittest.main()
