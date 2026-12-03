"""Structural checks for tab routing; KSP runtime layout requires manual testing."""
import unittest
from pathlib import Path
S=(Path(__file__).resolve().parents[1]/'Source/FuelSwitchConfigurator.cs').read_text()
def section(start,end):
    return S[S.index(start):S.index(end,S.index(start)+len(start))]
class Tabs(unittest.TestCase):
    def test_navigation(self):
        draw=section('void Draw(int id)','void DrawHistory(')
        self.assertIn('Event.current.type == EventType.Layout',draw)
        self.assertIn('activePane = requestedPane;',draw)
        self.assertIn('if (activePane == EditorPane.Preview || activePane == EditorPane.Comparison)\n                        Run(false);',draw)
        self.assertIn('(i == 0 || HasConfiguration)',draw)
        self.assertIn('!pickingResources && !pickingRatio',draw)
        self.assertIn('case EditorPane.Preview: if (HasConfiguration) DrawPreview(false);',draw)
        self.assertIn('case EditorPane.Comparison: if (HasConfiguration) DrawPreview(true);',draw)
    def test_part_and_setup(self):
        part=section('void DrawPartPane(','void DrawReplacementConfirmation(')
        setup=section('void DrawSwitchersPane(','void DrawGeneratePane(')
        for text in ('Select part','DrawExternalImport();','Patch name:', 'B9 Part Switch','Import issues:'):
            self.assertIn(text,part)
        for text in ('Add setup','Duplicate setup','Remove setup','Fill all','Empty all','Apply tank ratio...','Change Resources'):
            self.assertIn(text,setup)
        self.assertNotIn('Save ModuleManager patch',setup)
    def test_generation(self):
        generate=section('void DrawGeneratePane(','void DrawExternalImport(')
        self.assertIn('DrawReplacementConfirmation();',generate)
        self.assertIn('Run(true)',generate)
        self.assertIn('Run(false)',generate)
        self.assertIn('GUIUtility.systemCopyBuffer = preview;',generate)
        self.assertNotIn('previewSections',generate)
    def test_comparison(self):
        pane=section('void DrawPreview(bool comparison)','void DrawDiffPane(')
        self.assertIn('previewSections.TryGetValue',pane)
        self.assertIn('if (!comparison)',pane)
        self.assertIn('DrawDiffPane("Original"',pane)
        self.assertIn('DrawDiffPane("Generated"',pane)
if __name__=='__main__': unittest.main()
