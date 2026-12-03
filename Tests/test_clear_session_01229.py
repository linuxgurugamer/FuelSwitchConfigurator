"""Offline structural checks for session clearing; runtime testing requires KSP."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[1] / 'Source/FuelSwitchConfigurator.cs').read_text()
class ClearSession(unittest.TestCase):
    def test_reset(self):
        clear = S.split('void ClearConfiguration()',1)[1].split('void HideWindow()',1)[0]
        for token in ('part = null', 'imported = null', 'externalImport = false', 'setups.Clear()', 'previewSections.Clear()', 'undo.Clear(); redo.Clear()', 'historyRestored = true', 'activePane = requestedPane = EditorPane.Part', 'RefreshEditorLock()', 'pickingResources = pickingRatio = false', 'replacementProblems.Clear()', 'SetStatus("", false)'):
            self.assertIn(token, clear)
        for token in ('PlayerPrefs', 'File.Delete', 'systemCopyBuffer', 'consumeSelectionClick = false'):
            self.assertNotIn(token, clear)
    def test_close_and_clear(self):
        self.assertIn('AddToAllToolbars(ShowWindow, HideWindow,', S)
        self.assertIn('visible = false;\n            ClearConfiguration();', S)
        self.assertIn('GUILayout.Button("Clear", GUILayout.Width(70))', S)
        self.assertIn('if (clearRequested && Event.current.type == EventType.Layout)\n                ClearConfiguration();', S)
        self.assertIn('if (closeRequested)\n            {\n                HideWindow();', S)
