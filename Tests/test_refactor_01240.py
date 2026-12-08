"""Offline class-boundary checks; these do not replace a KSP/Unity build."""
import re
import unittest
import xml.etree.ElementTree as ET
from source_layout import ROOT, SOURCES, TOKEN, section


class Refactor(unittest.TestCase):
    def test_components_are_real_classes_and_are_compiled(self):
        project = ET.parse(ROOT / 'Source/FuelSwitchConfigurator.csproj')
        included = {item.attrib['Include'] for item in project.findall('.//{*}Compile')}
        for name in ('EditorUi', 'ConfigEmitter', 'SnapshotSerializer', 'PresetManager', 'VolumeMath'):
            self.assertIn(name + '.cs', included)
            self.assertRegex(SOURCES[name], r'\b(?:sealed|static) class ' + name + r'\b')
            self.assertNotRegex(SOURCES['FuelSwitchConfigurator'], r'\b(?:sealed|static) class ' + name + r'\b')
        self.assertIn('public partial class EditorWindow : MonoBehaviour', SOURCES['FuelSwitchConfigurator'])
        self.assertEqual(sum(text.count('[KSPAddon(KSPAddon.Startup.EditorAny, false)]') for text in SOURCES.values()), 1)

    def test_ui_and_lifecycle_routing(self):
        host = SOURCES['FuelSwitchConfigurator']
        ui = SOURCES['EditorUi']
        self.assertIn('void OnGUI() { Ui.OnGUI(); }', host)
        self.assertNotIn('GUILayout.', host)
        self.assertNotIn('GUILayoutWindow(', host)
        for method in ('DrawPartPane', 'DrawSwitchersPane', 'DrawGeneratedBrowser', 'DrawResourcePicker', 'DrawPresetsPane', 'DrawMassSummary'):
            self.assertRegex(ui, r'\bvoid ' + method + r'\(')
        for method in ('Start', 'Update', 'OnDestroy', 'CaptureEdit', 'RestoreEdit', 'Run'):
            self.assertRegex(host, r'\b(?:void|EditState) ' + method + r'\(')
        self.assertIn('editor.GetInstanceID()', ui)
        self.assertIn('ref editor.originalScroll', ui)

    def test_emitter_and_serializer_are_separate(self):
        host = SOURCES['FuelSwitchConfigurator']
        emitter = SOURCES['ConfigEmitter']
        codec = SOURCES['SnapshotSerializer']
        self.assertIn('preview=Emitter.Generate();', host)
        self.assertIn('string regenerated = Emitter.Generate();', host)
        self.assertIn('ConfigEmitter.OriginalFuelConfig(', host)
        self.assertIn('SnapshotSerializer.BuildSavedPatch(preview, CaptureEdit())', host)
        self.assertIn('SnapshotSerializer.DecodeSnapshot(encoded)', host)
        self.assertIn('SnapshotSerializer.SavedPayload(', host)
        self.assertIn('public static string BuildSavedPatch(string patch, EditState state)', codec)
        self.assertIn('string encoded = EncodeSnapshot(state);', codec)
        self.assertIn('w.Write(2); w.Write(s.Stock);', codec)
        self.assertIn('version != 1 && version != 2', codec)
        self.assertNotIn('readonly EditorWindow editor', codec)
        self.assertNotIn('GUILayout.', emitter)
        self.assertNotIn('BinaryWriter', emitter)
        self.assertNotIn('File.WriteAllText', emitter)
        self.assertNotRegex(host, r'\b(?:void|int|string|EditState) (?:Emit\w*|EncodeSnapshot|DecodeSnapshot|SavedPayload)\(')
        self.assertIn('void EmitOrderedB9Subtypes(', emitter)

    def test_preset_state_and_queue_owned_by_manager(self):
        host = SOURCES['FuelSwitchConfigurator']
        ui = SOURCES['EditorUi']
        presets = SOURCES['PresetManager']
        self.assertIn('readonly List<FuelPreset> presets', presets)
        self.assertIn('Action pendingPresetAction;', presets)
        self.assertNotIn('pendingPresetAction', host)
        self.assertNotIn('pendingPresetAction', ui)
        self.assertIn('Presets.CancelPending();', host)
        self.assertIn('editor.Presets.ProcessPending();', ui)
        self.assertIn('editor.Volume.ScalePreset(', presets)
        self.assertIn('File.Replace(temp, path, null)', presets)
        self.assertNotIn('GUILayout.', presets)

    def test_volume_calculations_and_cache_owned_by_volume_math(self):
        host = SOURCES['FuelSwitchConfigurator']
        ui = SOURCES['EditorUi']
        volumes = SOURCES['VolumeMath']
        for method in ('CalculatePartVolume', 'LoadResourceVolumes', 'ResourceVolume', 'UsedVolume', 'SetupLimit', 'MaxUnits', 'ScaleCapacities', 'ScalePreset', 'BuildRatioResources', 'TryAllocateResources'):
            self.assertRegex(volumes, r'\b(?:void|bool|double|List<Fuel>) ' + method + r'\(')
            self.assertNotRegex(host, r'\b(?:void|bool|double|List<Fuel>) ' + method + r'\(')
        self.assertIn('Volume.CaptureResourceVolumes()', host)
        self.assertIn('Volume.RestoreResourceVolumes(oldVolumes)', host)
        self.assertNotIn('litersPerUnit', host)
        self.assertIn('ratioSetup.Fuels = Volume.BuildRatioResources(selectedRatio, ratioSetup);', host)
        self.assertIn('editor.Volume.TryAllocateResources(', ui)
        self.assertNotIn('GUILayout.', volumes)
        allocation = section('bool TryAllocateResources(')
        self.assertIn('added.Length > 0 && !(free > 0)', allocation)
        self.assertIn('Math.Min(100, free / added.Length / ResourceVolume(name))', allocation)
        self.assertIn('resources = proposed.Fuels;', allocation)
        self.assertNotIn('target.Fuels =', allocation)

    def test_balanced_source_delimiters(self):
        pairs = {'}': '{', ')': '(', ']': '['}
        for name, text in SOURCES.items():
            stack = []
            for token in TOKEN.findall(text):
                if token in ('{', '(', '['):
                    stack.append(token)
                elif token in pairs:
                    self.assertTrue(stack, name)
                    self.assertEqual(stack.pop(), pairs[token], name)
            self.assertFalse(stack, name)


if __name__ == '__main__':
    unittest.main()
