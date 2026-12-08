"""Offline structural checks for original comparison scope."""
import unittest
from pathlib import Path
from source_layout import S, section

class ComparisonScope(unittest.TestCase):
    def test_both_import_paths(self):
        self.assertIn('originalConfig = OriginalFuelConfig(parts[0], candidates, tankDefs);', S)
        self.assertIn('originalConfig = OriginalFuelConfig(definition, candidates, tanks);', S)
        self.assertNotIn('originalConfig = NodeText(parts[0])', S)
        self.assertNotIn('originalConfig = NodeText(definition)', S)
    def test_relevant_blocks_only(self):
        helper = section('static string OriginalFuelConfig(')
        self.assertIn('definition.GetNodes("RESOURCE")', helper)
        self.assertIn('new List<ConfigNode>(candidates)', helper)
        self.assertIn('referencedTanks.Contains(t.GetValue("name"))', helper)
        self.assertIn('module.GetValue("name") != "ModuleB9PartSwitch"', helper)
        self.assertNotIn('setups', helper)
        self.assertEqual(S.count('var candidates = modules.Where('), 2)
        self.assertIn('modules.Where(m => IsResourceSwitcher(m, tankDefs))', S)
        self.assertIn('modules.Where(n => IsResourceSwitcher(n, tanks))', S)
