"""Offline structural regression checks; Unity GUI and file failures require runtime tests."""
import unittest
from pathlib import Path
from source_layout import S, section
class MassAndPresets(unittest.TestCase):
    def test_mass_diagnostic(self):
        m = section('void DrawMassSummary(', 'bool stock = true')
        self.assertIn('catch (Exception e) { dryProblem = e.Message; }', m)
        self.assertIn('if (double.IsNaN(dry) || double.IsInfinity(dry))', m)
        self.assertIn('if (dryProblem != null) DrawWarning(', m)
        self.assertIn('double.TryParse(fuel.Capacity', m)
        self.assertIn('!PositiveFinite(capacity)', m)
        self.assertNotIn('Parse(fuel.Capacity) *', m)
        self.assertNotIn('SetStatus(', m)
    def test_presets_copy_before_rename(self):
        m = section('void AddPresets(', 'void SaveSetupPreset(')
        self.assertLess(m.index('ValidatePresetDocument('), m.index('CopyPreset(source)'))
        self.assertLess(m.index('CopyPreset(source)'), m.index('p.name = stem.'))
        self.assertIn('entries.Add(p); last = p;', m)
        self.assertNotIn('source.name =', m)
        self.assertLess(m.index('CommitPresets(entries)'), m.index('selectedPreset = last'))
    def test_deep_copy_and_commit_order(self):
        m = section('static FuelPreset CopyPreset(', 'void AddPresets(')
        for token in ('new FuelPreset', 'name = source.name', 'category = source.category', 'group = source.group', 'new PresetSetup', 'name = s.name', 'new PresetFuel', 'name = f.name, weight = f.weight, fill = f.fill'):
            self.assertIn(token, m)
        self.assertEqual(m.count('.ToArray()'), 2)
        c = section('void CommitPresets(', 'static PresetSetup MakePresetSetup(')
        self.assertLess(c.index('WritePresetFile('), c.index('presets.Clear()'))
    def test_preset_object_initializer_targets(self):
        for signature, assignment in (
            ('static FuelPreset CopyPreset(', 'setups = source.setups.Select('),
            ('void SaveSetupPreset(', 'setups = items.Select(MakePresetSetup).ToArray()'),
            ('void SaveRatioPreset(', 'setups = new[] { MakePresetSetup(s) }'),
        ):
            method = section(signature)
            self.assertIn(assignment, method)
            self.assertNotIn('editor.setups =', method)
if __name__ == '__main__': unittest.main()
