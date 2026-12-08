using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace FuelSwitchConfigurator
{
    public partial class EditorWindow
    {
        // Versioned binary editor snapshots and the hashed CFG comment envelope.
        static class SnapshotSerializer
        {
            // Generated patches are ModuleManager source, not resolved PART nodes. Keep
            // a lossless text editor for every CFG, and a versioned edit snapshot for
            // patches saved by this release. The snapshot is ignored by ModuleManager.
            const string StateMarker = "// FSC_EDITOR_STATE_V1 ";
            const string StateData = "// FSC_EDITOR_DATA ";
            static string PatchHash(string value)
            {
                using (var hash = System.Security.Cryptography.SHA256.Create())
                    return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(value.Replace("\r\n", "\n"))));
            }
            public static string SavedPayload(string text, out string encoded)
            {
                encoded = null;
                int start = text.LastIndexOf("\n" + StateMarker, StringComparison.Ordinal);
                if (start < 0) return text;
                int marker = start + 1;
                string payload = text.Substring(0, marker);
                using (var reader = new StringReader(text.Substring(marker)))
                {
                    string header = reader.ReadLine();
                    if (header != StateMarker + PatchHash(payload)) return text;
                    var data = new StringBuilder(); string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (!line.StartsWith(StateData, StringComparison.Ordinal)) return text;
                        data.Append(line.Substring(StateData.Length));
                    }
                    if (data.Length == 0) return text;
                    encoded = data.ToString();
                }
                return payload;
            }
            // Explicit binary schema, not object deserialization. All counts and total
            // file size are bounded. ConfigNode trees are copied field-by-field.
            static void WriteText(BinaryWriter w, string s) { w.Write(s ?? ""); }
            static int ReadCount(BinaryReader r)
            {
                int count = r.ReadInt32();
                if (count < 0 || count > 100000) throw new IOException("Invalid editor snapshot count.");
                return count;
            }
            static void WriteStrings(BinaryWriter w, string[] values)
            {
                w.Write(values == null ? -1 : values.Length);
                if (values != null) foreach (string value in values) WriteText(w, value);
            }
            static string[] ReadStrings(BinaryReader r)
            {
                int count = r.ReadInt32();
                if (count == -1) return null;
                if (count < 0 || count > 100000) throw new IOException("Invalid editor snapshot list.");
                var values = new string[count];
                for (int i = 0; i < count; i++) values[i] = r.ReadString();
                return values;
            }
            static void WriteSnapshotNode(BinaryWriter w, ConfigNode node)
            {
                w.Write(node != null);
                if (node == null) return;
                WriteText(w, node.name);
                var values = node.values.Cast<ConfigNode.Value>().ToArray(); w.Write(values.Length);
                foreach (var value in values) { WriteText(w, value.name); WriteText(w, value.value); }
                var children = node.nodes.Cast<ConfigNode>().ToArray(); w.Write(children.Length);
                foreach (var child in children) WriteSnapshotNode(w, child);
            }
            static ConfigNode ReadSnapshotNode(BinaryReader r, int depth = 0)
            {
                if (depth > 64) throw new IOException("Editor snapshot has too many nested nodes.");
                if (!r.ReadBoolean()) return null;
                var node = new ConfigNode(r.ReadString());
                int count = ReadCount(r);
                for (int i = 0; i < count; i++) node.AddValue(r.ReadString(), r.ReadString());
                count = ReadCount(r);
                for (int i = 0; i < count; i++)
                {
                    var child = ReadSnapshotNode(r, depth + 1);
                    if (child == null) throw new IOException("Invalid editor snapshot node.");
                    node.AddNode(child);
                }
                return node;
            }
            static string EncodeSnapshot(EditState s)
            {
                using (var stream = new MemoryStream())
                {
                    using (var w = new BinaryWriter(stream, Encoding.UTF8, true))
                    {
                        w.Write(2); w.Write(s.Stock); w.Write(s.B9); w.Write(s.FS); w.Write(s.IFS);
                        w.Write(s.Ignore); w.Write(s.DefaultChanged); w.Write(s.VerifiedCosmetic);
                        WriteText(w, s.ConfigPartName); WriteText(w, s.OriginalConfigText); WriteText(w, s.ImportProblem); WriteText(w, s.VolumeProblem);
                        WriteStrings(w, s.ReplacementProblems); WriteStrings(w, s.RestrictedProblems); WriteStrings(w, s.ConversionProblems); WriteStrings(w, s.OriginalResources);
                        w.Write(s.SourceIndex); w.Write(s.OriginalSetupCount); w.Write(s.OriginalMass); w.Write(s.OriginalCost); w.Write(s.ModelVolume); w.Write(s.TankVolume);
                        WriteSnapshotNode(w, s.Imported);
                        w.Write(s.Setups.Count);
                        foreach (Setup x in s.Setups)
                        {
                            WriteText(w, x.Name); WriteText(w, x.ImportedDisplayName); WriteText(w, x.MassAdjustment); WriteText(w, x.CostAdjustment);
                            w.Write(x.OriginalIndex); w.Write(x.MetadataIndex); w.Write(x.B9Volume); w.Write(x.OriginalCapacityLiters);
                            WriteStrings(w, x.OriginalResourceNames); WriteSnapshotNode(w, x.OriginalSubtype); WriteSnapshotNode(w, x.OriginalTank);
                            w.Write(x.Fuels.Count);
                            foreach (Fuel f in x.Fuels) { WriteText(w, f.Name); WriteText(w, f.Capacity); WriteText(w, f.Fill); }
                        }
                        w.Write(s.Utilization); w.Write(s.ManualVolume); w.Write(s.OriginalVolumeCap); w.Write(s.LockRatios);
                    }
                    return Convert.ToBase64String(stream.ToArray());
                }
            }
            public static EditState DecodeSnapshot(string encoded)
            {
                using (var stream = new MemoryStream(Convert.FromBase64String(encoded), false))
                using (var r = new BinaryReader(stream, Encoding.UTF8))
                {
                    int version = r.ReadInt32();
                    if (version != 1 && version != 2) throw new IOException("Unsupported editor snapshot version.");
                    var s = new EditState { Stock = r.ReadBoolean(), B9 = r.ReadBoolean(), FS = r.ReadBoolean(), IFS = r.ReadBoolean(),
                        Ignore = r.ReadBoolean(), DefaultChanged = r.ReadBoolean(), VerifiedCosmetic = r.ReadBoolean(),
                        ConfigPartName = r.ReadString(), OriginalConfigText = r.ReadString(), ImportProblem = r.ReadString(), VolumeProblem = r.ReadString(),
                        ReplacementProblems = ReadStrings(r), RestrictedProblems = ReadStrings(r), ConversionProblems = ReadStrings(r), OriginalResources = ReadStrings(r),
                        SourceIndex = r.ReadInt32(), OriginalSetupCount = r.ReadInt32(), OriginalMass = r.ReadDouble(), OriginalCost = r.ReadDouble(), ModelVolume = r.ReadDouble(), TankVolume = r.ReadDouble(),
                        Imported = ReadSnapshotNode(r), Setups = new List<Setup>() };
                    int count = ReadCount(r);
                    for (int i = 0; i < count; i++)
                    {
                        var x = new Setup { Name = r.ReadString(), ImportedDisplayName = r.ReadString(), MassAdjustment = r.ReadString(), CostAdjustment = r.ReadString(),
                            OriginalIndex = r.ReadInt32(), MetadataIndex = r.ReadInt32(), B9Volume = r.ReadDouble(), OriginalCapacityLiters = r.ReadDouble(),
                            OriginalResourceNames = ReadStrings(r), OriginalSubtype = ReadSnapshotNode(r), OriginalTank = ReadSnapshotNode(r) };
                        int fuels = ReadCount(r);
                        for (int j = 0; j < fuels; j++) x.Fuels.Add(new Fuel(r.ReadString(), r.ReadString(), r.ReadString()));
                        s.Setups.Add(x);
                    }
                    if (version == 2)
                    {
                        s.Utilization = r.ReadDouble(); s.ManualVolume = r.ReadDouble(); s.OriginalVolumeCap = r.ReadDouble(); s.LockRatios = r.ReadBoolean();
                        if (!(s.Utilization > 0 && s.Utilization <= 1) || !(s.ManualVolume >= 0) || double.IsInfinity(s.ManualVolume) ||
                            !(s.OriginalVolumeCap >= 0) || double.IsInfinity(s.OriginalVolumeCap)) throw new IOException("Invalid volume settings.");
                    }
                    else s.OriginalVolumeCap = s.TankVolume; // Legacy snapshots did not retain the original cap.
                    if (stream.Position != stream.Length || count == 0 || (!(s.TankVolume > 0) && !(s.ManualVolume > 0)) || double.IsInfinity(s.TankVolume) || s.ReplacementProblems == null || s.RestrictedProblems == null || s.ConversionProblems == null || s.OriginalResources == null)
                        throw new IOException("Invalid editor snapshot.");
                    return s;
                }
            }
            public static string BuildSavedPatch(string patch, EditState state)
            {
                if (!patch.EndsWith("\n", StringComparison.Ordinal)) patch += "\n";
                string encoded = EncodeSnapshot(state);
                var text = new StringBuilder(patch);
                text.Append(StateMarker).Append(PatchHash(patch)).Append('\n');
                for (int i = 0; i < encoded.Length; i += 120)
                    text.Append(StateData).Append(encoded, i, Math.Min(120, encoded.Length - i)).Append('\n');
                string result = text.ToString();
                if (Encoding.UTF8.GetByteCount(result) > MaxGeneratedBytes) throw new IOException("Configuration exceeds the 16 MB editor limit.");
                return result;
            }
        }
    }
}
