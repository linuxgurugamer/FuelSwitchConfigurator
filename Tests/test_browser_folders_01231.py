"""Offline structural regression checks; IMGUI behavior needs KSP testing."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[1]/'Source/FuelSwitchConfigurator.cs').read_text()
def section(a,b): return S.split(a,1)[1].split(b,1)[0]
class BrowserFolders(unittest.TestCase):
    def test_tab_launcher(self):
        self.assertIn('"Load...", GUI.skin.button',section('void Draw(int id)','void DrawHistory('))
        self.assertNotIn('Generated configs...',section('void DrawPartPane(','void DrawReplacementConfirmation('))
    def test_load_position(self):
        draw = section('void Draw(int id)', 'void DrawHistory(')
        loop = draw.split('for (int i = 0; i < PaneNames.Length; i++)', 1)[1].split('if (GUILayout.Button("Clear"', 1)[0]
        self.assertIn('if (i == 0)', loop)
        self.assertLess(loop.index('PaneNames[i]'), loop.index('if (i == 0)'))
        self.assertLess(loop.index('if (i == 0)'), loop.index('"Load..."'))
    def test_folders(self):
        self.assertIn('browseExports ? ExportsDirectory() : GeneratedDirectory()',S)
        self.assertIn('string dir = BrowserDirectory();',S)
        self.assertIn('Path.GetFullPath(ExportsDirectory())',S)
        self.assertIn('!string.Equals(parent, exports',S)
        self.assertIn('dropInConfig ? ExportsDirectory() : GeneratedDirectory()',S)
    def test_selection_preview(self):
        self.assertIn('pendingPreviewFile = file;',S)
        self.assertIn('generatedSelected = path; pendingDelete = null;',S)
        self.assertIn('PreviewGeneratedFile(); GUI.FocusControl(null);',S)
        self.assertIn('GUI.enabled = enabled && generatedEditing && generatedLoaded != null;',S)
        self.assertIn('ClearBrowserPreview();\n            LoadGeneratedText();',S)
    def test_dirty_guard(self):
        self.assertIn('browseExports != requestedBrowseExports && !GeneratedDirty',S)
        self.assertIn('!GeneratedDirty && generatedFiles.Contains(path)',S)
        self.assertIn('generatedHasSnapshot = state != null && !browseExports;',S)
if __name__ == '__main__': unittest.main()
