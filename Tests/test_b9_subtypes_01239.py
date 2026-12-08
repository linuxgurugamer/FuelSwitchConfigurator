"""Offline source checks and reference cases; not an in-game B9 test."""
import unittest
from pathlib import Path
from source_layout import S, section

class B9SubtypeFixes(unittest.TestCase):
    def test_snapshot_rename(self):
        for snippet in ('OriginalConfigText = originalConfig', 'originalConfig = state.OriginalConfigText',
                        'WriteText(w, s.ConfigPartName); WriteText(w, s.OriginalConfigText); WriteText(w, s.ImportProblem)',
                        'ConfigPartName = r.ReadString(), OriginalConfigText = r.ReadString(), ImportProblem = r.ReadString()'):
            self.assertIn(snippet, S)
        self.assertNotIn('state.OriginalConfig;', S)
    def test_bounded_names(self):
        self.assertIn('long limit = (long)names.Count + 1;', S)
        self.assertIn('i <= limit', S)
        self.assertIn('name = ReserveNewB9SubtypeName(names, name);', S)
        self.assertNotIn('while (!names.Add(name))', S)
        names = {'fuel', 'fuel_new', 'fuel_new2'}
        candidates = ['Fuel'] + ['Fuel_new' + (str(i) if i > 1 else '') for i in range(1, len(names)+2)]
        self.assertEqual(next(x for x in candidates if x.lower() not in names), 'Fuel_new3')
    def test_explicit_priority(self):
        self.assertIn('else if (setup.OriginalIndex < 0) sb.AppendLine(inner + "defaultSubtypePriority = " + newPriority);', S)
        self.assertIn('defaultChanged || setup.OriginalIndex < 0 ? new[] { "defaultSubtypePriority" }', S)
        self.assertIn('if (lowest > 0) return "0";', S)
        self.assertIn('Math.Max(1.0, Math.Abs((double)lowest) * 0.000001)', S)
        self.assertIn('Math.Max(float.MinValue, lower)', S)
        for lowest in [0, -2, -1e20]:
            self.assertLess(lowest - max(1, abs(lowest)*.000001), lowest)
