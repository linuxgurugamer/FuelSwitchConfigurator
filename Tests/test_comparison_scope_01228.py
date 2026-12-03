"""Offline structural checks for original comparison scope."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[1] / 'Source/FuelSwitchConfigurator.cs').read_text()

class ComparisonScope(unittest.TestCase):
    def test_both_import_paths(self):
        self.assertIn('originalConfig = OriginalFuelConfig(parts[0], candidates, tankDefs);', S)
        self.assertIn('originalConfig = OriginalFuelConfig(definition, candidates, tanks);', S)
        self.assertNotIn('originalConfig = NodeText(parts[0])', S)
        self.assertNotIn('originalConfig = NodeText(definition)', S)
    def test_relevant_blocks_only(self):
        helper = S.split('static string OriginalFuelConfig(', 1)[1].split('static string NodeText(', 1)[0]
        self.assertIn('definition.GetNodes("RESOURCE")', helper)
        self.assertIn('new List<ConfigNode>(candidates)', helper)
        self.assertIn('referencedTanks.Contains(t.GetValue("name"))', helper)
        self.assertIn('module.GetValue("name") != "ModuleB9PartSwitch"', helper)
        self.assertNotIn('setups', helper)
        self.assertEqual(S.count('var candidates = modules.Where('), 2)
        self.assertIn('modules.Where(m => IsResourceSwitcher(m, tankDefs))', S)
        self.assertIn('modules.Where(n => IsResourceSwitcher(n, tanks))', S)
