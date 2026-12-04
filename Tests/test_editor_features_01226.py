"""Offline structural and arithmetic checks; not a substitute for compiling in KSP."""
import json
import unittest
from pathlib import Path
from decimal import Decimal as D

ROOT = Path(__file__).resolve().parents[1]
S = (ROOT / 'Source/FuelSwitchConfigurator.cs').read_text()

class EditorFeatures(unittest.TestCase):
    def test_version(self):
        self.assertEqual(json.loads((ROOT/'FuelSwitchConfigurator.version').read_text())['VERSION']['BUILD'], 37)
        self.assertIn('0.1.2.37', (ROOT/'Source/AssemblyVersion.cs').read_text())
        self.assertIn('1.1.0.0', (ROOT/'EngineRatioScanner/AssemblyVersion.cs').read_text(encoding='utf-8-sig'))
        self.assertIn('Changes (0.1.2.26)', (ROOT/'Changelog.md').read_text())
    def test_mass_cost_convention(self):
        for original, base, expected in [('0.30','0.20','0.10'),('0.15','0.20','-0.05'),('600','500','100'),('450','500','-50')]:
            delta = D(original)-D(base)
            self.assertEqual(delta,D(expected))
            self.assertEqual(D(base)+delta,D(original))
        self.assertIn('m.Value - ConversionBaseMass()', S)
        self.assertIn('c.Value - originalPartCost', S)
        self.assertIn('return baseline + delta;', S)
        self.assertIn('EmitB9MassCost(sb, setup, inner);', S)
        self.assertIn('EmitListMassCost(sb, type, "        ", "%");', S)
    def test_copy_and_history(self):
        self.assertIn('copy.Fuels = x.Fuels.Select(f => new Fuel',S)
        self.assertIn('x.OriginalIndex = -1; setups.Insert',S)
        self.assertIn('before.Fingerprint != CaptureEdit().Fingerprint',S)
        self.assertIn('redo.Push(CaptureEdit()); RestoreEdit(undo.Pop())',S)
        self.assertIn('undo.Push(CaptureEdit()); RestoreEdit(redo.Pop())',S)
        self.assertIn('if (undo.Count > 100)',S)
        self.assertIn('RestoreEdit(old); throw;',S)
    def test_order_and_fill(self):
        self.assertIn('setups.RemoveAt(tab); setups.Insert(destination, selected)',S)
        self.assertIn('Set as default")) MoveSetup(0)',S)
        self.assertIn('defaultSubtypePriority = ',S)
        self.assertIn('Fill all")) foreach (var f in current.Fuels) f.Fill = "100"',S)
        self.assertIn('Empty all")) foreach (var f in current.Fuels) f.Fill = "0"',S)
    def test_import_and_preview(self):
        self.assertIn('if (part != null || externalImport || loadedGeneratedPath != null)',S)
        self.assertIn('ConfigNode root = ConfigNode.Load(path)',S)
        self.assertIn('File.WriteAllText(temp, GUIUtility.systemCopyBuffer)',S)
        self.assertIn('if (externalImport && !dropInConfig) throw',S)
        self.assertIn('previewSections.TryGetValue(previewFormat, out shown)',S)
        self.assertIn('DrawDiffPane("Original"',S)
        self.assertIn('GUIUtility.systemCopyBuffer = preview;',S)
        self.assertIn('SaveNewOrConfirm(path, BuildSavedPatch(preview),',S)
        self.assertIn('!SUBTYPE,* {}', S)

if __name__ == '__main__': unittest.main()
