"""Offline checks for overwrite routing; modal behavior requires Unity testing."""
import unittest
from pathlib import Path
from source_layout import S, section
class Overwrite(unittest.TestCase):
    def test_new_file_and_existing_file(self):
        s = section('void SaveNewOrConfirm(', 'void SaveGeneratedText(')
        self.assertIn('if (File.Exists(path))',s)
        self.assertIn('RequestOverwrite(path, () =>',s)
        self.assertIn('ReplaceGeneratedFile(path, expected, contents)',s)
        self.assertIn('FileMode.CreateNew',s)
    def test_all_save_routes(self):
        s = section('void Run(bool save)', 'string Generate()')
        self.assertIn('SaveNewOrConfirm(path, preview,',s)
        self.assertIn('SaveNewOrConfirm(path, BuildSavedPatch(preview, CaptureEdit()),',s)
        self.assertIn('RequestOverwrite(path, () =>',s)
        self.assertIn('RequestOverwrite(path, () =>',section('void SaveGeneratedText()', 'void DeleteGeneratedFile()'))
    def test_cancel_and_modal(self):
        s = section('void ProcessOverwrite()', 'void DrawOverwrite(')
        self.assertIn('if (confirmed)',s)
        self.assertIn('Overwrite cancelled; file unchanged.',s)
        self.assertIn('previousEnabled && !generatedBrowser && !showOverwrite',S)
        self.assertIn('previousEnabled && !showOverwrite',S)
        self.assertIn('DrawOverwrite, "Confirm overwrite"',S)
        self.assertIn('pendingOverwrite = null; overwriteDecision = 0; showOverwrite = false;',S)
if __name__ == '__main__': unittest.main()
