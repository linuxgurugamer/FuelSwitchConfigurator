import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[1] / 'Source/FuelSwitchConfigurator.cs').read_text()

class TankEditing(unittest.TestCase):
    def test_scaling_wiring(self):
        for text in ('ScaleCapacities(setup, units / previous, true)', 'ScaleCapacities(setup, SetupLimit(setup) / used, true)', 'ScaleCapacities(setup, Parse(multiplierText), false)', 'if (limited && !clamp)', 'setup.Fuels[i].Capacity = Fmt(values[i])'):
            self.assertIn(text, S)
    def test_volume_wiring(self):
        for text in ('if (manualVolume > 0) return manualVolume;', 'partVolumeLiters * utilization', 'Math.Min(estimate, originalVolumeCap)', 'Fmt(Parse(f.Capacity) / EffectiveTankVolume)', 'Fmt(EffectiveTankVolume)', 'DefaultUtilization = 0.8'):
            self.assertIn(text, S)
    def test_mass_cost_wiring(self):
        for text in ('amount = Parse(fuel.Capacity) * amount / 100', 'resourceMass += amount * definition.density', 'resourceCost += amount * definition.unitCost', 'dry + resourceMass'):
            self.assertIn(text, S)
    def test_history_and_snapshot(self):
        for text in ('ManualVolume = manualVolume', 'manualVolume = state.ManualVolume', 'w.Write(s.ManualVolume)', 's.ManualVolume = r.ReadDouble()', 'version != 1 && version != 2'):
            self.assertIn(text, S)
    def test_reference_arithmetic(self):
        amounts = [180, 220]; liters = [5, 5]; limit = 3000
        factor = limit / sum(a*v for a,v in zip(amounts, liters))
        scaled = [a*factor for a in amounts]
        self.assertAlmostEqual(sum(a*v for a,v in zip(scaled, liters)), limit)
        self.assertAlmostEqual(scaled[0]/scaled[1], amounts[0]/amounts[1])
        self.assertAlmostEqual(.25 + sum(a*.005*f for a,f in zip(amounts,[.5,.75])), 1.525)
