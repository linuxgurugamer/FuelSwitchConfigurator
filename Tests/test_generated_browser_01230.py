"""Offline structural checks; Unity, ConfigNode and ModuleManager need runtime testing."""
import json
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
S = (ROOT / 'Source/FuelSwitchConfigurator.cs').read_text()

def section(a, b):
    return S.split(a, 1)[1].split(b, 1)[0]

class GeneratedBrowser(unittest.TestCase):
    def test_listing_and_path_scope(self):
        self.assertIn('GameData/FuelSwitchConfigurator/Generated', S)
        self.assertIn('SearchOption.TopDirectoryOnly', S)
        self.assertIn('Path.GetExtension(p), ".cfg"', S)
        check = section('string SafeGeneratedFile(', 'string ReadGeneratedFile(')
        for value in ('Path.GetFullPath', 'Path.GetDirectoryName(full)', 'File.Exists(full)', 'FileAttributes.ReparsePoint'):
            self.assertIn(value, check)

    def test_window_and_locking(self):
        self.assertIn('GUILayout.Toggle(generatedBrowser || openGeneratedBrowser, "Load...", GUI.skin.button)', S)
        self.assertIn('generatedRect = ClickThruBlocker.GUILayoutWindow', S)
        self.assertIn('previousEnabled && !generatedBrowser', S)
        self.assertIn('pickingRatio || generatedBrowser || openGeneratedBrowser', S)
        self.assertIn('if (Event.current.type == EventType.Layout) ProcessGeneratedBrowser();', S)

    def test_text_save_and_stale_guard(self):
        self.assertIn('LoadGeneratedText();', S)
        self.assertIn('GUILayout.TextArea(generatedText', S)
        self.assertIn('Save or discard unsaved CFG edits before closing.', S)
        replace = section('void ReplaceGeneratedFile(', 'void SaveGeneratedText(')
        self.assertIn('ReadGeneratedFile(full) != expected', replace)
        self.assertIn('File.Replace(temp, full, null)', replace)
        self.assertNotIn('File.Delete(full)', replace)

    def test_confirm_delete(self):
        draw = section('void DrawGeneratedBrowser(', 'static void WriteText(')
        self.assertIn('if (GUILayout.Button("Delete config")) pendingDelete = generatedSelected;', draw)
        self.assertIn('if (GUILayout.Button("Confirm delete")) deleteGeneratedRequested = true;', draw)
        self.assertNotIn('File.Delete(', draw)
        delete = section('void DeleteGeneratedFile()', 'void DrawGeneratedBrowser(')
        self.assertIn('SafeGeneratedFile(pendingDelete)', delete)
        self.assertIn('File.Delete(full)', delete)
        self.assertIn('RefreshGeneratedFiles()', delete)

    def test_saved_editor_snapshot(self):
        self.assertIn('FSC_EDITOR_STATE_V1', S)
        self.assertIn('PatchHash(payload)', S)
        self.assertIn('EncodeSnapshot(CaptureEdit())', S)
        self.assertIn('state.GeneratedPath = full; state.GeneratedOriginal = text;', S)
        self.assertIn('Validate(false);', section('void OpenGeneratedInEditor(', 'void ProcessGeneratedBrowser('))
        self.assertIn('Snapshot does not reproduce this patch.', S)
        self.assertIn('ReplaceGeneratedFile(loadedGeneratedPath, loadedGeneratedOriginal, contents)', S)
        self.assertIn('Legacy patches have no visual editor snapshot.', S)
        self.assertNotIn('BinaryFormatter', S)

    def test_versions(self):
        for name in ('FuelSwitchConfigurator.version', 'GameData/FuelSwitchConfigurator/FuelSwitchConfigurator.version'):
            self.assertEqual(json.loads((ROOT / name).read_text())['VERSION']['BUILD'], 37)
        self.assertIn('0.1.2.37', (ROOT / 'Source/AssemblyVersion.cs').read_text())
        self.assertIn('Changes (0.1.2.30)', (ROOT / 'Changelog.md').read_text())

if __name__ == '__main__': unittest.main()
