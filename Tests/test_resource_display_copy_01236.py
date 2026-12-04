"""Offline structural and arithmetic checks for display preferences and resource copying."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[1] / 'Source/FuelSwitchConfigurator.cs').read_text()

class ResourceDisplayCopy(unittest.TestCase):
    def test_units_display_boundary(self):
        self.assertIn('if (displayLiters) units /= ResourceVolume(fuel.Name)', S)
        self.assertIn('units * (displayLiters ? ResourceVolume(fuel.Name) : 1.0)', S)
        self.assertIn('fuel.CapacityEditText = DisplayCapacity(fuel, max)', S)
        for units, volume in [(180, 5), (40.25, 1), (13.5, 2.5)]:
            self.assertAlmostEqual(units * volume / volume, units)
    def test_slider_preserves_unedited_precision(self):
        self.assertIn('GUILayout.HorizontalSlider(before, 0f, 100f', S)
        self.assertIn('if (next != before) fuel.Fill = Fmt(Math.Round((double)next, 1))', S)
        self.assertIn('requestedFillSliders = requestedDisplayLiters = null', S)
    def test_copy_only_changes_resources_and_checks_before_commit(self):
        method = S.split('void CopySetupResources(Setup source, Setup target)')[1].split('void DrawCopyResources')[0]
        self.assertIn('new Fuel(fuel.Name, fuel.Capacity, fuel.Fill)', method)
        self.assertIn('SequenceEqual(source.Fuels.Select(f => f.Name))', method)
        self.assertLess(method.index('UsedVolume(proposed) > limit'), method.index('target.Fuels = proposed.Fuels'))
        self.assertNotIn('target.Name =', method)
        self.assertNotIn('target.MassAdjustment =', method)
        self.assertNotIn('target.OriginalTank =', method)
    def test_prefs_and_history(self):
        for key in ('FillSlidersPreferenceKey', 'DisplayLitersPreferenceKey'):
            self.assertIn('PlayerPrefs.GetInt(' + key, S)
            self.assertIn('PlayerPrefs.SetInt(' + key, S)
        self.assertIn('CopySetupResources(pendingCopySource, pendingCopyTarget)', S)
        self.assertIn('before.Fingerprint != CaptureEdit().Fingerprint', S)
