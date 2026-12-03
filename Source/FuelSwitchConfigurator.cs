using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using ToolbarControl_NS;
using ClickThroughFix;
using KSP.UI.Screens;
using RatioScanner = EngineRatioScanner.EngineRatioScanner;

[assembly: KSPAssemblyDependency("EngineRatioScanner", 1, 0)]

[assembly: KSPAssemblyDependency("ToolbarController", 1, 0)]
[assembly: KSPAssemblyDependency("ClickThroughBlocker", 1, 0)]
namespace FuelSwitchConfigurator
{
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    internal class RegisterToolbar : MonoBehaviour
    {
        private void Start()
        {
            ToolbarControl.RegisterMod(EditorWindow.ModId, "Fuel Switch Configurator");
        }
    }

    [KSPAddon(KSPAddon.Startup.EditorAny, false)] public class EditorWindow : MonoBehaviour
    {
        class Fuel
        {
            public string Name, Capacity, Fill;
            public string CapacityEditText;
            public Fuel(string n, string c, string fill = "100")
            {
                Name=n;
                Capacity = c;
                Fill = fill;
            }
        }
        class Setup
        {
            public string Name="Tank";
            public string ImportedDisplayName;
            public string MassAdjustment = "", CostAdjustment = "";
            public List<Fuel> Fuels=new List<Fuel>();
            public ConfigNode OriginalSubtype, OriginalTank;
            public int OriginalIndex = -1;
            public int MetadataIndex = -1;
            public double B9Volume;
            public double OriginalCapacityLiters;
            public string[] OriginalResourceNames;
            public Setup MemberwiseCloneForEditor() { return (Setup)MemberwiseClone(); }

        }
        // History stores editable values, with immutable imported metadata shared between snapshots.
        class EditState
        {
            public List<Setup> Setups;
            public int Tab;
            public bool Stock, B9, FS, IFS, DropIn, Ignore, Replace, DefaultChanged;
            public string PatchName, Fingerprint, ConfigPartName, OriginalConfig, ImportProblem, VolumeProblem;
            public bool External, VerifiedCosmetic;
            public ConfigNode Imported;
            public string[] ReplacementProblems, RestrictedProblems, ConversionProblems, OriginalResources;
            public int SourceIndex, OriginalSetupCount;
            public double OriginalMass, OriginalCost, ModelVolume, TankVolume;
        }
        readonly Stack<EditState> undo = new Stack<EditState>(), redo = new Stack<EditState>();
        bool historyRestored, defaultChanged, externalImport;
        string originalConfig = "", importPath = "";
        enum EditorPane { Part, Switchers, Preview, Comparison, Generate }
        EditorPane activePane = EditorPane.Part, requestedPane = EditorPane.Part;
        static readonly string[] PaneNames = { "Part", "Switchers", "Preview", "Comparison", "Generate" };
        int previewFormat;
        Vector2 originalScroll;
        readonly Dictionary<int, string> previewSections = new Dictionary<int, string>();
        static Setup CloneSetup(Setup x)
        {
            var copy = x.MemberwiseCloneForEditor();
            copy.Fuels = x.Fuels.Select(f => new Fuel(f.Name, f.Capacity, f.Fill)).ToList();
            return copy;
        }
        EditState CaptureEdit()
        {
            var state = new EditState { Setups = setups.Select(CloneSetup).ToList(), Tab = tab,
                Stock = stock, B9 = b9, FS = fs, IFS = ifs, DropIn = dropInConfig, Ignore = ignoreUnsupported,
                Replace = replaceExisting, DefaultChanged = defaultChanged, PatchName = patchName,
                External = externalImport, VerifiedCosmetic = verifiedCosmeticB9, Imported = imported,
                ConfigPartName = configPartName, OriginalConfig = originalConfig, ImportProblem = importProblem, VolumeProblem = volumeProblem,
                ReplacementProblems = replacementProblems.ToArray(), RestrictedProblems = restrictedProblems.ToArray(), ConversionProblems = conversionProblems.ToArray(),
                OriginalResources = originalResources.ToArray(), SourceIndex = sourceIndex, OriginalSetupCount = originalSetupCount,
                OriginalMass = originalPartMass, OriginalCost = originalPartCost, ModelVolume = partVolumeLiters, TankVolume = tankVolumeLiters };
            var key = new StringBuilder();
            Action<string> add = v => { v = v ?? ""; key.Append(v.Length).Append(':').Append(v); };
            add(stock + ":" + b9 + ":" + fs + ":" + ifs + ":" + dropInConfig + ":" + ignoreUnsupported + ":" + replaceExisting + ":" + defaultChanged);
            add(patchName); add(configPartName); add(externalImport.ToString()); add(originalConfig);
            foreach (var x in setups)
            {
                add("setup"); add(x.Name); add(x.OriginalIndex.ToString()); add(x.MetadataIndex.ToString()); add(x.MassAdjustment); add(x.CostAdjustment);
                foreach (var f in x.Fuels) { add("fuel"); add(f.Name); add(f.Capacity); add(f.Fill); }
            }
            state.Fingerprint = key.ToString();
            return state;
        }
        void RestoreEdit(EditState state)
        {
            setups.Clear(); setups.AddRange(state.Setups.Select(CloneSetup)); tab = Math.Max(0, Math.Min(state.Tab, setups.Count - 1));
            stock = state.Stock; b9 = state.B9; fs = state.FS; ifs = state.IFS; dropInConfig = state.DropIn;
            ignoreUnsupported = state.Ignore; replaceExisting = state.Replace; defaultChanged = state.DefaultChanged; patchName = state.PatchName;
            externalImport = state.External; verifiedCosmeticB9 = state.VerifiedCosmetic; imported = state.Imported;
            configPartName = state.ConfigPartName; originalConfig = state.OriginalConfig; importProblem = state.ImportProblem; volumeProblem = state.VolumeProblem;
            replacementProblems.Clear(); replacementProblems.AddRange(state.ReplacementProblems);
            restrictedProblems.Clear(); restrictedProblems.AddRange(state.RestrictedProblems);
            conversionProblems.Clear(); conversionProblems.AddRange(state.ConversionProblems);
            originalResources.Clear(); foreach (string resource in state.OriginalResources) originalResources.Add(resource);
            sourceIndex = state.SourceIndex; originalSetupCount = state.OriginalSetupCount;
            originalPartMass = state.OriginalMass; originalPartCost = state.OriginalCost; partVolumeLiters = state.ModelVolume; tankVolumeLiters = state.TankVolume;
            pickingRatio = pickingResources = false; pickerSetup = ratioSetup = null; selectedRatio = null; GUI.FocusControl(null); historyRestored = true; preview = ""; previewSections.Clear();
        }
        void MoveSetup(int destination)
        {
            if (RestrictedEdit || destination < 0 || destination >= setups.Count) return;
            var selected = setups[tab]; setups.RemoveAt(tab); setups.Insert(destination, selected); tab = destination;
            defaultChanged = true;
        }
        void DuplicateSetup()
        {
            var x = CloneSetup(setups[tab]); string stem = x.Name + " Copy"; x.Name = stem;
            int i = 2; while (setups.Any(y => string.Equals(y.Name, x.Name, StringComparison.OrdinalIgnoreCase))) x.Name = stem + " " + i++;
            x.OriginalIndex = -1; setups.Insert(tab + 1, x); tab++;
        }
        readonly List<Setup> setups=new List<Setup>();
        ConfigNode imported;
        bool verifiedCosmeticB9;
        string importProblem="";
        readonly List<string> replacementProblems = new List<string>();
        readonly List<string> restrictedProblems = new List<string>();
        Vector2 issueScroll;
        bool dropInConfig;
        bool ignoreUnsupported;
        double originalPartMass = double.NaN, originalPartCost = double.NaN;
        int originalSetupCount;
        bool HasListMassCost
        {
            get { return imported != null && imported.GetValue("name") != "ModuleB9PartSwitch" &&
                (imported.HasValue("tankMass") || imported.HasValue("tankCost") || imported.HasValue("basePartMass")); }
        }
        bool CanConvertListToB9
        {
            get { return HasListMassCost && b9 && !stock && !fs && !ifs &&
                restrictedProblems.Count == 0 && conversionProblems.Count == 0 && replacementProblems.Count == 0 && importProblem.Length == 0; }
        }
        bool RestrictedEdit { get { return !ignoreUnsupported && (restrictedProblems.Count > 0 || conversionProblems.Count > 0 || replacementProblems.Count > 0 || importProblem.Length > 0); } }
        bool RestrictedOutput { get { return imported != null && RestrictedEdit && !CanConvertListToB9; } }
        void RestrictEditing(string reason)
        {
            if (!restrictedProblems.Contains(reason)) restrictedProblems.Add(reason);
        }
        readonly List<string> conversionProblems = new List<string>();
        bool EditB9 { get { return imported != null && imported.GetValue("name") == "ModuleB9PartSwitch" && b9; } }
        void RestrictConversion(string reason)
        {
            if (!conversionProblems.Contains(reason)) conversionProblems.Add(reason);
        }
        void RestrictReplacement(string reason)
        {
            if (!replacementProblems.Contains(reason)) replacementProblems.Add(reason);
        }
        readonly HashSet<string> originalResources=new HashSet<string>();
        int sourceIndex;
        string configPartName;
        string patchName = "";
        bool replaceExisting;
        Part part;
        bool visible, b9=true, fs=true, ifs=true, choosing;
        int tab;
        bool consumeSelectionClick;
        int selectionReleaseFrame = -1;
        const string EditorLockId = "FuelSwitchConfigurator";
        double partVolumeLiters, tankVolumeLiters;
        string volumeProblem = "";
        readonly Dictionary<string, double> litersPerUnit = new Dictionary<string, double>(StringComparer.Ordinal);
        const double Utilization = 0.8;

        void CalculatePartVolume()
        {
            partVolumeLiters = tankVolumeLiters = 0;
            volumeProblem = "";
            // Capture original capacity before editing any setup. Never use remaining space.
            double existing = 0;
            foreach (Setup setup in setups)
                existing = Math.Max(existing, UsedVolume(setup));
            if (part.partInfo.partPrefab != null)
            {
                double prefabCapacity = 0;
                foreach (PartResource resource in part.partInfo.partPrefab.Resources)
                    prefabCapacity += resource.maxAmount * ResourceVolume(resource.resourceName);
                existing = Math.Max(existing, prefabCapacity);
            }
            try
            {
                // A definition-wide patch must not use a resized craft instance.
                Part model = part.partInfo.partPrefab;
                if (model == null) throw new Exception("Part prefab unavailable.");
                Bounds bounds = new Bounds();
                bool found = false;
                foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (filter.sharedMesh == null) continue;
                    // Walk the hierarchy explicitly: inactive prefabs are valid owners.
                    Transform owner = filter.transform;
                    while (owner != null && owner.GetComponent<Part>() == null)
                        owner = owner.parent;
                    if (owner != model.transform) continue;
                    if (!filter.GetComponent<MeshRenderer>()) continue;
                    // Prefabs may themselves be inactive: inspect local activation instead.
                    bool active = true;
                    for (Transform t = filter.transform; t != model.transform && t != null; t = t.parent)
                        if (!t.gameObject.activeSelf) { active = false; break; }
                    if (!active) continue; // Renderers may be disabled on loaded prefabs.
                    Bounds b = filter.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 v = new Vector3((i & 1) == 0 ? b.min.x : b.max.x,
                            (i & 2) == 0 ? b.min.y : b.max.y,
                            (i & 4) == 0 ? b.min.z : b.max.z);
                        v = model.transform.InverseTransformPoint(filter.transform.TransformPoint(v));
                        if (!found) { bounds = new Bounds(v, Vector3.zero); found = true; }
                        else bounds.Encapsulate(v);
                    }
                }
                Vector3 scale = model.transform.lossyScale;
                Vector3 size = bounds.size;
                partVolumeLiters = 1000.0 * Math.Abs((double)size.x * size.y * size.z * scale.x * scale.y * scale.z);
                if (!found || !(partVolumeLiters > 0) || double.IsInfinity(partVolumeLiters))
                    throw new Exception("No usable model bounds.");
                tankVolumeLiters = partVolumeLiters * Utilization;
                // Existing tank capacities are a more conservative limit where available.
                if (existing > 0) tankVolumeLiters = Math.Min(tankVolumeLiters, existing);
            }
            catch (Exception e)
            {
                tankVolumeLiters = existing > 0 && !double.IsInfinity(existing) ? existing : 0;
                volumeProblem = tankVolumeLiters > 0
                    ? "Using original tank capacity (geometry unavailable: " + e.Message + ")"
                    : e.Message;
            }
        }

        void LoadResourceVolumes()
        {
            litersPerUnit.Clear();
            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("RESOURCE_DEFINITION"))
            {
                string name = node.GetValue("name");
                double volume;
                if (!string.IsNullOrEmpty(name) && double.TryParse(node.GetValue("volume"), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out volume) && volume > 0 && !double.IsInfinity(volume))
                    litersPerUnit[name] = volume;
            }
        }

        double ResourceVolume(string name)
        {
            double volume;
            if (litersPerUnit.TryGetValue(name, out volume)) return volume;
            switch (name)
            {
                case "LiquidFuel": case "Oxidizer": case "MonoPropellant": case "SolidFuel": case "Ore": return 5;
                default: return 1;
            }
        }

        double UsedVolume(Setup setup, Fuel exclude = null)
        {
            double used = 0;
            foreach (Fuel fuel in setup.Fuels)
            {
                if (fuel == exclude) continue;
                double units = Parse(fuel.Capacity);
                if (units < 0) throw new Exception("Negative resource capacity.");
                used += units * ResourceVolume(fuel.Name);
            }
            return used;
        }

        double SetupLimit(Setup setup)
        {
            return (EditB9 || RestrictedOutput) && setup != null && setup.OriginalCapacityLiters > 0
                ? setup.OriginalCapacityLiters : tankVolumeLiters;
        }

        double MaxUnits(Setup setup, Fuel fuel)
        {
            return Math.Max(0, SetupLimit(setup) - UsedVolume(setup, fuel)) / ResourceVolume(fuel.Name);
        }

        void EditCapacity(Setup setup, Fuel fuel)
        {
            string controlName = "FSC_Capacity_" + fuel.Name;
            bool focused = GUI.GetNameOfFocusedControl() == controlName;
            if (!focused || fuel.CapacityEditText == null)
                fuel.CapacityEditText = Parse(fuel.Capacity).ToString("F1", CultureInfo.InvariantCulture);
            GUI.SetNextControlName(controlName);
            string next = GUILayout.TextField(fuel.CapacityEditText, GUILayout.Width(110));
            if (next == fuel.CapacityEditText) return;
            fuel.CapacityEditText = next;
            double units;
            if (!double.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out units) ||
                double.IsNaN(units) || double.IsInfinity(units) || units < 0) return;
            double max = MaxUnits(setup, fuel);
            fuel.Capacity = Fmt(Math.Min(units, max));
            if (units > max)
            {
                fuel.CapacityEditText = max.ToString("F1", CultureInfo.InvariantCulture);
                SetStatus("Capacity limited to remaining tank space.", true);
            }
        }

        bool stock = true, pickingResources;
        Setup pickerSetup;
        bool pickingRatio;
        Setup ratioSetup;
        string ratioSearch = "";
        Vector2 ratioScroll;
        Rect ratioRect = new Rect(220, 140, 620, 520);
        RatioScanner.TankMixture selectedRatio;
        readonly HashSet<string> selectedResources = new HashSet<string>();
        string[] availableResources = new string[0];
        string resourceSearch = "";
        Vector2 pickerScroll;
        Rect pickerRect = new Rect(200, 120, 480, 520);
        string error="", preview="";
        bool statusIsWarning;
        Rect rect=new Rect(150,100,720,600);
        Vector2 scroll, setupScroll, previewScroll;
        internal const string ModId = "FuelSwitchConfigurator";
        private ToolbarControl toolbarControl;
        private const string SkinPreferenceKey = "FuelSwitchConfigurator.UseStockSkin";
        private bool useStockSkin;
        private bool drawWithStockSkin;

        void Start()
        {
            useStockSkin = PlayerPrefs.GetInt(SkinPreferenceKey, 1) != 0;
            drawWithStockSkin = useStockSkin;
            toolbarControl = gameObject.AddComponent<ToolbarControl>();
            toolbarControl.AddToAllToolbars(ShowWindow, HideWindow,
                ApplicationLauncher.AppScenes.VAB | ApplicationLauncher.AppScenes.SPH,
                ModId, "FuelSwitchConfiguratorButton",
                "FuelSwitchConfigurator/Textures/toolbar-38",
                "FuelSwitchConfigurator/Textures/toolbar-24",
                "Fuel Switch Configurator");
        }

        void ShowWindow()
        {
            visible = true;
        }

        bool clearRequested;
        bool resetFocus;

        void ClearConfiguration()
        {
            // Discard the editing session, not saved files or persistent preferences.
            clearRequested = false;
            resetFocus = true;
            part = null;
            imported = null;
            externalImport = false;
            configPartName = null;
            patchName = originalConfig = importPath = "";
            setups.Clear();
            tab = 0;
            originalResources.Clear();
            replacementProblems.Clear(); restrictedProblems.Clear(); conversionProblems.Clear();
            importProblem = volumeProblem = "";
            originalPartMass = originalPartCost = double.NaN;
            originalSetupCount = sourceIndex = 0;
            partVolumeLiters = tankVolumeLiters = 0;
            stock = b9 = fs = ifs = true;
            dropInConfig = ignoreUnsupported = replaceExisting = defaultChanged = verifiedCosmeticB9 = false;
            choosing = pickingResources = pickingRatio = false;
            pickerSetup = ratioSetup = null;
            selectedRatio = null;
            selectedResources.Clear();
            availableResources = new string[0];
            resourceSearch = ratioSearch = "";
            scroll = setupScroll = previewScroll = originalScroll = issueScroll = pickerScroll = ratioScroll = Vector2.zero;
            preview = "";
            previewSections.Clear();
            previewFormat = 0;
            SetStatus("", false);
            activePane = requestedPane = EditorPane.Part;
            undo.Clear(); redo.Clear();
            historyRestored = true; // Do not recreate an undo entry for Clear or Close.
            generatedThisEvent = false;
            // Preserve the existing selection-click release guard until the click is safe.
            RefreshEditorLock();
        }

        void HideWindow()
        {
            visible = false;
            ClearConfiguration();
        }

        void OnDestroy()
        {
            if (toolbarControl != null)
            {
                toolbarControl.OnDestroy();
                Destroy(toolbarControl);
                toolbarControl = null;
            }
            InputLockManager.RemoveControlLock(EditorLockId);
        }
        // Keep the editor locked for the entire click, including the release frame.
        // Raw Unity input remains available to the configurator while KSP is locked.
        void RefreshEditorLock()
        {
            bool lockEditor = consumeSelectionClick ||
                (visible && (choosing || pickingResources || pickingRatio));
            if (lockEditor)
                InputLockManager.SetControlLock(ControlTypes.EDITOR_LOCK, EditorLockId);
            else
                InputLockManager.RemoveControlLock(EditorLockId);
        }

        void Update()
        {
            if (consumeSelectionClick)
            {
                if (Input.GetMouseButton(0))
                    selectionReleaseFrame = -1;
                else if (selectionReleaseFrame < 0)
                    selectionReleaseFrame = Time.frameCount;
                else if (Time.frameCount > selectionReleaseFrame)
                    consumeSelectionClick = false;
            }
            RefreshEditorLock();
            if(visible && choosing && !pickingResources && !pickingRatio && Input.GetMouseButtonDown(0))
            {
                Vector2 p=new Vector2(Input.mousePosition.x,Screen.height-Input.mousePosition.y);
                if(!rect.Contains(p)&&Camera.main!=null)
                {
                    RaycastHit hit;
                    if(Physics.Raycast(Camera.main.ScreenPointToRay(Input.mousePosition),out hit))
                    {
                        Part selected=hit.collider.GetComponentInParent<Part>();
                        if (selected != null && selected.partInfo != null &&
                            EditorLogic.fetch != null && EditorLogic.fetch.ship != null &&
                            EditorLogic.fetch.ship.parts.Contains(selected))
                        {
                            consumeSelectionClick = true;
                            selectionReleaseFrame = -1;
                            Select(selected);
                        }
                    }
                }
            }
        }
        void Select(Part p)
        {
            part=p;
            undo.Clear(); redo.Clear(); defaultChanged = externalImport = false; originalConfig = ""; previewSections.Clear();
            choosing=false;
            pickingResources = false;
            pickingRatio = false;
            setups.Clear();
            tab=0;
            preview="";
            SetStatus("", false);
            configPartName=p.partInfo.name;
            imported=null;
            ignoreUnsupported = false;
            originalPartMass = p.partInfo.partPrefab != null ? p.partInfo.partPrefab.mass : p.mass;
            originalPartCost = p.partInfo.cost;
            originalSetupCount = 0;
            verifiedCosmeticB9 = false;
            replaceExisting=false;
            originalResources.Clear();
            importProblem="";
            replacementProblems.Clear();
            restrictedProblems.Clear();
            issueScroll = Vector2.zero;
            conversionProblems.Clear();
            try
            {
                ImportExisting();
            }
            catch(Exception e)
            {
                importProblem=e.Message;
                setups.Clear();
            }
            if(setups.Count==0)
            {
                var s=new Setup
                {
                    Name="Original"
                };
                foreach (PartResource r in p.Resources)
                    s.Fuels.Add(new Fuel(r.resourceName, Fmt(r.maxAmount), Fmt(r.maxAmount > 0 ? 100 * r.amount / r.maxAmount : 0)));
                foreach (var f in s.Fuels) originalResources.Add(f.Name);
                setups.Add(s);
            }
            patchName = DefaultPatchName(p);
            LoadResourceVolumes();
            CalculatePartVolume();
            // Imported capacities are authoritative for existing tank configurations.
            // A mesh estimate must not invalidate a configuration that already exists.
            if (imported != null)
            {
                foreach (Setup setup in setups) setup.OriginalCapacityLiters = UsedVolume(setup);
                tankVolumeLiters = Math.Max(tankVolumeLiters, setups.Max(x => x.OriginalCapacityLiters));
            }
            // Existing B9 capacities are authoritative at nominal (unadjusted) volume.
            if (imported != null && imported.GetValue("name") == "ModuleB9PartSwitch")
            {
                foreach (Setup setup in setups) setup.OriginalCapacityLiters = UsedVolume(setup);
                double nominalCapacity = setups.Max(x => x.OriginalCapacityLiters);
                if (nominalCapacity > 0) tankVolumeLiters = nominalCapacity;
                if (RestrictedEdit) stock = false;
            }
            if (RestrictedOutput)
            {
                stock = false;
                foreach (Setup setup in setups) setup.OriginalCapacityLiters = UsedVolume(setup);
            }
            // Keep the original capacities for volume estimation, but start new setups empty.
            if (imported == null)
                foreach (Setup setup in setups) setup.Fuels.Clear();
        }
        string DefaultPatchName(Part selected)
        {
            // The first GameData directory in the part URL identifies its source mod.
            string[] folders = (selected.partInfo.partUrl ?? "").Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
            int gameData = Array.FindIndex(folders, x => string.Equals(x, "GameData", StringComparison.OrdinalIgnoreCase));
            int index = gameData >= 0 ? gameData + 1 : 0;
            string modName = index < folders.Length ? folders[index] : "UnknownMod";
            string name = configPartName + "-" + modName + "-fuelSwitchPatch";
            return new string(name.Select(c => char.IsControl(c) || "<>:\"/\\|?*".IndexOf(c) >= 0 ? '_' : c).ToArray());
        }

        string GeneratedDirectory()
        {
            return Path.Combine(KSPUtil.ApplicationRootPath, "GameData/FuelSwitchConfigurator/Generated");
        }

        bool ExistingGeneratedPatch()
        {
            string dir = GeneratedDirectory();
            if (!Directory.Exists(dir)) return false;
            if (File.Exists(Path.Combine(dir, part.partInfo.name + ".cfg"))) return true;
            string target = "@PART[" + configPartName + "]:";
            return Directory.EnumerateFiles(dir, "*.cfg").Any(file =>
                File.ReadLines(file).Any(line => line.TrimStart().StartsWith(target, StringComparison.Ordinal)));
        }

        string PatchFileName()
        {
            string name = (patchName ?? "").Trim();
            if (name.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4);
            if (string.IsNullOrWhiteSpace(name) || name.EndsWith(".") || name.EndsWith(" ") ||
                name.Any(c => char.IsControl(c) || "<>:\"/\\|?*".IndexOf(c) >= 0))
                throw new Exception("Enter a valid patch filename without a directory path.");
            string stem = name.Split('.')[0].ToUpperInvariant();
            if (new[] { "CON", "PRN", "AUX", "NUL" }.Contains(stem) ||
                (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && stem[3] >= '1' && stem[3] <= '9'))
                throw new Exception("Reserved patch filename.");
            return name + ".cfg";
        }

        static bool IsSwitcher(string n)
        {
            return n=="ModuleB9PartSwitch"||n=="FSfuelSwitch"||n=="InterstellarFuelSwitch";
        }
        // Resolve tank types instead of assuming every B9 switcher manages fuel.
        // Unknown tank definitions are treated conservatively as potential fuel switches.
        static bool IsResourceSwitcher(ConfigNode module, ConfigNode[] tankDefs)
        {
            string name = module.GetValue("name");
            if (name != "ModuleB9PartSwitch") return IsSwitcher(name);
            foreach (var subtype in module.GetNodes("SUBTYPE"))
            {
                if (subtype.HasNode("RESOURCE")) return true;
                string tank = subtype.GetValue("tankType");
                if (string.IsNullOrWhiteSpace(tank)) continue;
                var definitions = tankDefs.Where(d => d.GetValue("name") == tank).ToArray();
                if (definitions.Length == 0 && tank == "Structural") continue;
                if (definitions.Length != 1 || definitions[0].HasNode("RESOURCE")) return true;
            }
            return false;
        }

        static double Number(ConfigNode n,string key,double fallback)
        {
            string v=n.GetValue(key);
            if(v==null)return fallback;
            double d;
            if(!double.TryParse(v,NumberStyles.Float,CultureInfo.InvariantCulture,out d)||double.IsNaN(d)||double.IsInfinity(d))throw new Exception("Invalid "+key+": "+v);
            return d;
        }
        static bool NonZero(ConfigNode n,string key)
        {
            return Number(n,key,0)!=0;
        }
        static string[] Split(string s,char c)
        {
            return (s??"").Split(c).Select(x=>x.Trim()).ToArray();
        }
        void ImportExisting()
        {
            // Read effective part definitions, not the currently selected fuel load.
            string path = Path.Combine(KSPUtil.ApplicationRootPath, "GameData/ModuleManager.ConfigCache");
            ConfigNode root = null;
            if (File.Exists(path))
            {
                try { root = ConfigNode.Load(path); }
                catch (Exception e) { Debug.LogWarning("[FuelSwitchConfigurator] Cache read failed: " + e.Message); }
            }
            var all = root == null ? new ConfigNode[0] : root.GetNodes("UrlConfig");
            var partNodes = root == null ? GameDatabase.Instance.GetConfigNodes("PART")
                : all.SelectMany(x => x.GetNodes("PART")).ToArray();
            var tankDefs = root == null ? GameDatabase.Instance.GetConfigNodes("B9_TANK_TYPE")
                : all.SelectMany(x => x.GetNodes("B9_TANK_TYPE")).ToArray();
            var parts = partNodes.Where(x => (x.GetValue("name") ?? "").Replace('_', '.') == part.partInfo.name.Replace('_', '.')).ToArray();
            if (parts.Length != 1)
            {
                if (part.Modules.Cast<PartModule>().Any(m => IsSwitcher(m.moduleName)))
                    throw new Exception("Cannot uniquely identify effective part definition.");
                return;
            }
            configPartName = parts[0].GetValue("name");
            originalPartMass = Number(parts[0], "mass", originalPartMass);
            originalPartCost = Number(parts[0], "cost", originalPartCost);
            var modules = parts[0].GetNodes("MODULE");
            if (ExistingGeneratedPatch()) RestrictReplacement("Existing generated patch must be removed before replacement and KSP restarted");
            var candidates = modules.Where(m => IsResourceSwitcher(m, tankDefs)).ToArray();
            originalConfig = OriginalFuelConfig(parts[0], candidates, tankDefs);
            verifiedCosmeticB9 = root != null &&
                modules.Any(m => m.GetValue("name") == "ModuleB9PartSwitch") &&
                !candidates.Any(m => m.GetValue("name") == "ModuleB9PartSwitch");
            if (modules.Any(m => m.GetValue("name") == "ModuleB9PartSwitch" && m.GetValue("moduleID") == "FSCFuel" && !candidates.Contains(m)))
                RestrictReplacement("Existing non-resource B9 module uses reserved FSCFuel moduleID.");
            if (candidates.Length == 0) return;
            if (candidates.Length > 1) RestrictReplacement("Multiple fuel switch modules; imported setups cannot safely replace independent modules");
            if (root == null) RestrictReplacement("ModuleManager cache unavailable; effective replacement cannot be verified");
            if (modules.Any(m => new[] { "FSmeshSwitch", "FStextureSwitch", "FStextureSwitch2", "InterstellarMeshSwitch", "InterstellarTextureSwitch", "InterstellarTextureSwitch2" }.Contains(m.GetValue("name"))))
                {
                if (candidates.Length == 1 && candidates[0].GetValue("name") == "ModuleB9PartSwitch")
                    RestrictConversion("Potential linked mesh or texture switch");
                else RestrictEditing("Potential linked mesh or texture switch");
            }
            b9 = fs = ifs = false;
            foreach (var candidate in candidates)
            {
                string type = candidate.GetValue("name");
                b9 |= type == "ModuleB9PartSwitch";
                fs |= type == "FSfuelSwitch";
                ifs |= type == "InterstellarFuelSwitch";
                try
                {
                    ImportModule(candidate, modules, tankDefs);
                }
                catch (Exception e)
                {
                    RestrictReplacement(type + ": " + e.Message);
                    Debug.LogWarning("[FuelSwitchConfigurator] Import failed: " + type + ": " + e.Message);
                }
            }
            if (setups.Count == 0) throw new Exception(replacementProblems.Count == 0 ? "No importable configurations." : string.Join("\n", replacementProblems.ToArray()));
            imported = candidates[0];
            sourceIndex = Array.IndexOf(modules.Where(m => m.GetValue("name") == imported.GetValue("name")).ToArray(), imported);
            foreach (var f in setups.SelectMany(x => x.Fuels)) originalResources.Add(f.Name);
            for (int i = 0; i < setups.Count; i++)
            {
                string n = setups[i].Name.Trim();
                if (!SafeSetupName(n) || setups.Take(i).Any(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase)))
                {
                    int number = i + 1;
                    do { n = "Tank" + number++; }
                    while (setups.Where((x, index) => index != i).Any(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase)));
                }
                setups[i].Name = n;
                setups[i].ImportedDisplayName = n;
                setups[i].OriginalResourceNames = setups[i].Fuels.Select(f => f.Name).ToArray();
            }
            originalSetupCount = setups.Count;
            LoadMassCost();
            SetStatus("Imported " + setups.Count + " configurations from " + candidates.Length + " fuel switch module(s).", false);
        }

        static string ImportLabel(string label, string fallback)
        {
            if (string.IsNullOrWhiteSpace(label)) label = fallback;
            if (label.StartsWith("#")) label = KSP.Localization.Localizer.Format(label);
            return label;
        }

        void ImportModule(ConfigNode imported, ConfigNode[] modules, ConfigNode[] tankDefs)
        {
            string name = imported.GetValue("name");
            if(name=="ModuleB9PartSwitch")
            {
                if(string.Equals(imported.GetValue("switchInFlight"),"true",StringComparison.OrdinalIgnoreCase))RestrictConversion("In-flight B9 switching requires manual conversion.");
                string id = imported.GetValue("moduleID");
                foreach (ConfigNode child in imported.nodes)
                    if (child.name != "SUBTYPE") RestrictEditing("B9 module " + id + ": unsupported node " + child.name);
                foreach (ConfigNode.Value value in imported.values)
                    if (!new[] { "name", "moduleID", "baseVolume", "switcherDescription", "switcherDescriptionPlural", "uiGroupName", "uiGroupDisplayName", "switchInFlight", "parentID", "affectDragCubes", "affectFARVoxels", "advancedTweakablesOnly", "currentSubtype" }.Contains(value.name))
                        RestrictEditing("B9 module " + id + ": unsupported setting " + value.name);
                if (!string.IsNullOrEmpty(id) && modules.Count(m => m.GetValue("name") == "ModuleB9PartSwitch" && m.GetValue("moduleID") == id) != 1)
                    RestrictReplacement("Duplicate B9 moduleID prevents safe editing.");
                var children = modules.Where(m => m.GetValue("name") == "ModuleB9PartSwitch" &&
                    !string.IsNullOrEmpty(id) && m.GetValue("parentID") == id).Select(m => m.GetValue("moduleID") ?? "(unnamed)").ToArray();
                if (children.Length > 0 || imported.HasValue("parentID"))
                    RestrictConversion("B9 fuel switcher " + id + " is linked to " +
                        string.Join(", ", children.Concat(imported.HasValue("parentID") ? new[] { imported.GetValue("parentID") } : new string[0]).ToArray()) +
                        " (linked volume adjustments are preserved in B9-only output).");
                int subtypeIndex = 0;
                foreach(var t in imported.GetNodes("SUBTYPE"))
                {
                    int index = subtypeIndex++;
                    string context = "B9 subtype " + (t.GetValue("name") ?? "(unnamed)") + ": ";
                    try
                    {
                        foreach (ConfigNode child in t.nodes)
                            RestrictEditing(context + "unsupported node " + child.name);
                        foreach (ConfigNode.Value value in t.values)
                            if (!new[] { "name", "title", "tankType", "volumeAdded", "volumeMultiplier", "descriptionSummary", "descriptionDetail", "primaryColor", "secondaryColor", "addedMass", "addedCost", "percentFilled", "resourcesTweakable", "upgradeRequired", "defaultSubtypePriority" }.Contains(value.name))
                                RestrictEditing(context + "unsupported setting " + value.name);
                        foreach (string key in new[] { "addedMass", "addedCost", "upgradeRequired", "resourcesTweakable" })
                            if (t.HasValue(key) && key != "addedMass" && key != "addedCost")
                                RestrictConversion(context + key + " cannot be preserved in another switcher.");
                        if (t.HasNode("RESOURCE")) throw new Exception("B9 subtype resource overrides require a dedicated importer.");
                        string tank=t.GetValue("tankType")??"Structural";
                        var defs=tankDefs.Where(x=>x.GetValue("name")==tank).ToArray();
                        var setup=new Setup
                        {
                            Name=ImportLabel(t.GetValue("title")??t.GetValue("name"), "Tank"),
                            OriginalSubtype = t,
                            OriginalIndex = index,
                            MetadataIndex = index,
                            B9Volume = Number(imported,"baseVolume",0)*Number(t,"volumeMultiplier",1)+Number(t,"volumeAdded",0)
                        };
                        if(tank!="Structural")
                        {
                            if(defs.Length!=1)throw new Exception("Missing or ambiguous B9 tank type: "+tank);
                            var d=defs[0];
                            setup.OriginalTank = d;
                            foreach (ConfigNode.Value value in d.values)
                                if (!new[] { "name", "tankMass", "tankCost" }.Contains(value.name))
                                    RestrictEditing("B9 tank " + tank + ": unsupported setting " + value.name);
                            foreach (ConfigNode child in d.nodes)
                                if (child.name != "RESOURCE") RestrictEditing("B9 tank " + tank + ": unsupported node " + child.name);
                            // Tank-type mass/cost coefficients are converted at nominal B9 volume.
                            double volume=setup.B9Volume;
                            if (!(volume > 0)) throw new Exception("B9 tank has no positive base volume.");
                            foreach(var r in d.GetNodes("RESOURCE"))
                            {
                                string resourceName = r.GetValue("name");
                                foreach (ConfigNode.Value value in r.values)
                                    if (!new[] { "name", "unitsPerVolume", "percentFilled" }.Contains(value.name))
                                        RestrictEditing("B9 tank " + tank + " resource " + resourceName + ": unsupported setting " + value.name);
                                foreach (ConfigNode child in r.nodes)
                                    RestrictEditing("B9 tank " + tank + " resource " + resourceName + ": unsupported node " + child.name);
                                double capacity = volume * Number(r, "unitsPerVolume", 0);
                                double fill = Number(r, "percentFilled", Number(t, "percentFilled", Number(d, "percentFilled", 100)));
                                if (string.IsNullOrEmpty(resourceName) || capacity <= 0 || double.IsInfinity(capacity) || fill < 0 || fill > 100)
                                    throw new Exception("Invalid B9 resource definition: " + resourceName);
                                setup.Fuels.Add(new Fuel(resourceName, Fmt(capacity), Fmt(fill)));
                            }
                        }
                        setups.Add(setup);
                    }
                    catch (Exception e) { RestrictReplacement(context + e.Message); }
                }
            }
            else
            {
                if (string.Equals(imported.GetValue("availableInFlight"), "true", StringComparison.OrdinalIgnoreCase))
                    RestrictEditing(name + ": in-flight switching must be preserved.");
                foreach (ConfigNode child in imported.nodes)
                    RestrictEditing(name + ": unsupported node " + child.name);
                foreach (ConfigNode.Value value in imported.values)
                    if (!new[] { "name", "resourceNames", "resourceAmounts", "tankSwitchNames", "tankGuiNames", "availableInEditor", "availableInFlight", "displayCurrentTankCost", "displayTankCost", "tankMass", "tankCost", "tankResourceMassDivider", "initialResourceAmounts", "basePartMass", "resourceMassDivider", "tankTechReq", "tankTechReqs" }.Contains(value.name))
                        RestrictEditing(name + ": unsupported setting " + value.name);
                foreach (string key in new[] { "resourceNames", "resourceAmounts", "initialResourceAmounts", "tankSwitchNames", "tankGuiNames" })
                    if (imported.GetValues(key).Length > 1) RestrictReplacement(name + ": repeated " + key + " fields cannot safely be patched.");
                var names=Split(imported.GetValue("resourceNames"),';');
                var amounts=Split(imported.GetValue("resourceAmounts"),';');
                var initial = imported.HasValue("initialResourceAmounts") ? Split(imported.GetValue("initialResourceAmounts"), ';') : null;
                if (initial != null && initial.Length != names.Length) RestrictReplacement(name + ": initial resource configuration counts do not match.");
                var labels=Split(imported.GetValue("tankSwitchNames")??imported.GetValue("tankGuiNames"),';');
                if(names.Length!=amounts.Length)RestrictReplacement(name + ": resource configuration counts do not match.");
                foreach(string key in new[]
                {
                    "tankResourceMassDivider","resourceMassDivider","tankTechReq","tankTechReqs"
                })if(imported.HasValue(key)&&Split(imported.GetValue(key),';').Any(v=>v!="0"&&v!="0.0"&&v!=""))RestrictEditing(name + ": unsupported fuel switch setting: " + key);
                for(int i=0;i<names.Length;i++)
                {
                    try
                    {
                        var setup=new Setup
                        {
                            Name=ImportLabel(labels.Length==names.Length?labels[i]:null, string.Join(" + ", Split(names[i], ','))),
                            OriginalIndex = i,
                            MetadataIndex = i
                        };
                        if (i >= amounts.Length || (initial != null && i >= initial.Length))
                            throw new Exception("Missing capacity or initial amount list.");
                        var rs=Split(names[i],',');
                        var vs=Split(amounts[i],',');
                        if(rs.Length!=vs.Length)throw new Exception("Resource and capacity counts do not match.");
                        for(int j=0;j<rs.Length;j++)
                        {
                            if(rs[j]=="Structural"||rs[j]==""&&vs[j]=="0")
                            {
                                RestrictReplacement(name + ": structural or empty resource slots cannot safely be edited in place.");
                                continue;
                            }
                            double capacity = Parse(vs[j]);
                            var fills = initial == null ? vs : Split(initial[i], ',');
                            if (fills.Length != rs.Length) throw new Exception("Initial resource counts do not match.");
                            double amount = Parse(fills[j]);
                            if (capacity <= 0 || amount < 0 || amount > capacity) throw new Exception("Invalid imported resource amounts.");
                            setup.Fuels.Add(new Fuel(rs[j], vs[j], Fmt((amount / capacity) * 100)));
                        }
                        setups.Add(setup);
                    }
                    catch (Exception e) { RestrictReplacement(name + " setup " + (i + 1) + ": " + e.Message); }
                }
            }
        }
        void OnGUI()
        {
            if(!visible)
            {
                RefreshEditorLock();
                return;
            }
            // Apply the same skin throughout a layout/repaint cycle and to both windows.
            if (Event.current.type == EventType.Layout)
                drawWithStockSkin = useStockSkin;
            if (clearRequested && Event.current.type == EventType.Layout)
                ClearConfiguration();
            EditState before = CaptureEdit();
            historyRestored = false;
            GUISkin previousSkin = GUI.skin;
            try
            {
                GUI.skin = drawWithStockSkin && HighLogic.Skin != null ? HighLogic.Skin : null;
                rect=ClickThruBlocker.GUILayoutWindow(GetInstanceID(),rect,Draw,"Fuel Switch Configurator",GUILayout.Width(720),GUILayout.Height(600));
                if (pickingResources)
                    GUI.BringWindowToFront(GetInstanceID() + 1);
                if (pickingResources)
                    pickerRect = ClickThruBlocker.GUILayoutWindow(GetInstanceID() + 1, pickerRect, DrawResourcePicker, "Select resources", GUILayout.Width(480), GUILayout.Height(520));
                if (pickingRatio)
                {
                    GUI.BringWindowToFront(GetInstanceID() + 2);
                    ratioRect = ClickThruBlocker.GUILayoutWindow(GetInstanceID() + 2,
                        ratioRect, DrawRatioPicker, "Apply tank ratio", GUILayout.Width(620), GUILayout.Height(520));
                }
            }
            finally
            {
                GUI.skin = previousSkin;
                if (before != null && !historyRestored && before.Fingerprint != CaptureEdit().Fingerprint)
                {
                    undo.Push(before); redo.Clear();
                    if (undo.Count > 100)
                    {
                        var recent = undo.Take(100).Reverse().ToArray(); undo.Clear(); foreach (var state in recent) undo.Push(state);
                    }
                    // Keep the preview if this event generated it; ordinary edits invalidate it.
                    if (!generatedThisEvent) { preview = ""; previewSections.Clear(); }
                }
                generatedThisEvent = false;
            }
            RefreshEditorLock();
        }
        void SetStatus(string message, bool warning)
        {
            error = message;
            statusIsWarning = warning;
        }

        static void DrawWarning(string message)
        {
            var style = new GUIStyle(GUI.skin.label);
            style.fontStyle = FontStyle.Bold;
            Color amber = new Color32(255, 191, 0, 255);
            style.normal.textColor = amber;
            style.hover.textColor = amber;
            style.active.textColor = amber;
            style.focused.textColor = amber;
            GUILayout.Label(message, style);
        }

        bool IsB9Warning(string message)
        {
            return message.IndexOf("B9", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        void DrawStatus()
        {
            if (string.IsNullOrEmpty(error)) return;
            if (statusIsWarning)
            {
                foreach (string line in error.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    if (b9 || !IsB9Warning(line)) DrawWarning(line);
                    else DrawWarning("Operation blocked: the existing switcher cannot safely be replaced with the selected output formats.");
            }
            else GUILayout.Label(error);
        }

        bool HasConfiguration { get { return part != null || externalImport; } }

        void Draw(int id)
        {
            bool oldEnabled = GUI.enabled;
            GUI.enabled = oldEnabled && !pickingResources && !pickingRatio;
            // Change the control tree only at Layout, not during the tab button's input event.
            if (Event.current.type == EventType.Layout)
            {
                if (resetFocus)
                {
                    GUI.FocusControl(null);
                    resetFocus = false;
                }
                if (!HasConfiguration) requestedPane = EditorPane.Part;
                if (activePane != requestedPane)
                {
                    activePane = requestedPane;
                    choosing = false;
                    RefreshEditorLock();
                    GUI.FocusControl(null);
                    if (activePane == EditorPane.Preview || activePane == EditorPane.Comparison)
                        Run(false);
                }
            }
            GUILayout.BeginHorizontal();
            for (int i = 0; i < PaneNames.Length; i++)
            {
                GUI.enabled = oldEnabled && !pickingResources && !pickingRatio && (i == 0 || HasConfiguration);
                if (GUILayout.Toggle((int)activePane == i, PaneNames[i], GUI.skin.button) && (int)activePane != i)
                {
                    requestedPane = (EditorPane)i;
                    choosing = false;
                    RefreshEditorLock();
                }
            }
            GUI.enabled = oldEnabled && !pickingResources && !pickingRatio;
            if (GUILayout.Button("Clear", GUILayout.Width(70)))
                clearRequested = true; // Apply on the next Layout to avoid changing the control tree mid-event.
            bool closeRequested = GUILayout.Button("Close", GUILayout.Width(70));
            GUILayout.EndHorizontal();
            if (activePane == EditorPane.Part || activePane == EditorPane.Switchers)
                DrawHistory(oldEnabled);
            switch (activePane)
            {
                case EditorPane.Part: DrawPartPane(oldEnabled); break;
                case EditorPane.Switchers: if (HasConfiguration) DrawSwitchersPane(oldEnabled); break;
                case EditorPane.Preview: if (HasConfiguration) DrawPreview(false); break;
                case EditorPane.Comparison: if (HasConfiguration) DrawPreview(true); break;
                case EditorPane.Generate: if (HasConfiguration) DrawGeneratePane(); break;
            }
            if (activePane != EditorPane.Preview && activePane != EditorPane.Comparison) DrawStatus();
            if (!pickingResources && !pickingRatio) GUI.DragWindow();
            GUI.enabled = oldEnabled;
            if (closeRequested)
            {
                HideWindow();
                if (toolbarControl != null) toolbarControl.SetFalse(false);
            }
        }

        void DrawHistory(bool oldEnabled)
        {
            // Import and history are available even when no craft part is selected.
            GUILayout.BeginHorizontal();
            GUI.enabled = oldEnabled && !pickingResources && !pickingRatio && undo.Count > 0;
            if (GUILayout.Button("Undo")) { redo.Push(CaptureEdit()); RestoreEdit(undo.Pop()); }
            GUI.enabled = oldEnabled && !pickingResources && !pickingRatio && redo.Count > 0;
            if (GUILayout.Button("Redo")) { undo.Push(CaptureEdit()); RestoreEdit(redo.Pop()); }
            GUI.enabled = oldEnabled && !pickingResources && !pickingRatio;
            GUILayout.EndHorizontal();
        }

        void DrawPartPane(bool oldEnabled)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(externalImport ? "External config (" + configPartName + ")" : part == null ? "No part selected" : part.partInfo.title + " (" + part.partInfo.name + ")");
            if (GUILayout.Button(choosing ? "Cancel part selection" : "Select part"))
            {
                choosing = !choosing;
                RefreshEditorLock();
            }
            GUILayout.EndHorizontal();
            bool selectedSkin = GUILayout.Toggle(useStockSkin, "Use stock KSP skin (off = alternate)");
            if (selectedSkin != useStockSkin)
            {
                useStockSkin = selectedSkin;
                PlayerPrefs.SetInt(SkinPreferenceKey, useStockSkin ? 1 : 0);
                PlayerPrefs.Save();
            }
            if (choosing) GUILayout.Label("Click a craft part to configure it without moving it.");
            DrawExternalImport();
            if (part != null || externalImport)
            {
                bool oldDropInConfig = dropInConfig;
                GUILayout.BeginHorizontal();

                GUI.enabled = oldEnabled && !pickingResources && !pickingRatio && !externalImport;
                dropInConfig = !GUILayout.Toggle(!dropInConfig, "");
                GUILayout.Label("Patch");
                GUILayout.Space(40);
                dropInConfig = GUILayout.Toggle(dropInConfig, "");
                GUILayout.Label("Drop-in config");
                GUI.enabled = oldEnabled && !pickingResources && !pickingRatio;
                if (externalImport) dropInConfig = true;

                if (dropInConfig != oldDropInConfig)
                {
                    preview = "";
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                bool ignore = GUILayout.Toggle(ignoreUnsupported, "Ignore unsupported settings");
                if (ignore != ignoreUnsupported)
                {
                    ignoreUnsupported = ignore;
                    replaceExisting = false;
                    preview = "";
                }
                if (ignoreUnsupported && imported != null)
                    DrawWarning("Unsupported imported settings may be discarded. Review linked modules and other dependencies manually.");
                if (dropInConfig)
                    GUILayout.Label("Drop-in blocks must replace the original fuel config; B9 tank definitions belong outside PART.");
                GUILayout.BeginHorizontal();
                GUILayout.Label(dropInConfig ? "Config name:" : "Patch name:", GUILayout.ExpandWidth(false));
                patchName = GUILayout.TextField(patchName);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                stock = GUILayout.Toggle(stock, "");
                GUILayout.Label("Normal resources (no switcher)");
                GUILayout.FlexibleSpace();
                b9 = GUILayout.Toggle(b9, "");

                GUILayout.Label("B9 Part Switch");
                GUILayout.FlexibleSpace();
                fs = GUILayout.Toggle(fs, "");
                GUILayout.Label("Firespitter");
                GUILayout.FlexibleSpace();
                ifs = GUILayout.Toggle(ifs, "");
                GUILayout.Label("Interstellar");
                GUILayout.FlexibleSpace();

                GUILayout.EndHorizontal();
                GUILayout.Label("All selected switchers can be generated, even if not installed.");
                GUILayout.Label("Priority: B9 > Firespitter > Interstellar > stock fallback (if enabled).");
                var issues = importProblem.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Concat(replacementProblems.Select(issue => "Export blocked: " + issue))
                    .Concat(restrictedProblems.Select(issue => ignoreUnsupported ? "Ignored: " + issue : issue)).Concat(conversionProblems.Select(issue => ignoreUnsupported ? "Ignored: " + issue : issue))
                    .Where(issue => b9 || !IsB9Warning(issue)).Distinct().ToArray();
                if (issues.Length > 0)
                {
                    GUILayout.Label("Import issues:");
                    issueScroll = GUILayout.BeginScrollView(issueScroll, GUILayout.Height(Math.Min(150, 28 * issues.Length + 8)));
                    foreach (string issue in issues) DrawWarning(issue);
                    GUILayout.EndScrollView();
                }
                if (defaultChanged && (fs || ifs) && imported != null) DrawWarning("Reordering list switchers may change saved craft setup indices. Back up craft and saves.");
                if (HasListMassCost && !ignoreUnsupported)
                    GUILayout.Label("Imported tank mass/cost: editable adjustments use the original mass/cost baseline.");
                if (RestrictedEdit)
                    GUILayout.Label("Restricted editing: existing names, capacities, fill and mass/cost values only. Setup and resource lists are locked.");
                DrawReplacementConfirmation();
            }
        }

        void DrawReplacementConfirmation()
        {
            if (!dropInConfig && imported != null && replacementProblems.Count == 0 && importProblem.Length == 0)
                replaceExisting = GUILayout.Toggle(replaceExisting, RestrictedOutput || EditB9 ? "Edit imported fuel switcher in place (required to save changes)" : "Replace imported fuel switcher (required to save changes)");
        }

        void DrawSwitchersPane(bool oldEnabled)
        {
            GUILayout.BeginHorizontal();
            GUI.enabled = oldEnabled && !pickingResources && !pickingRatio && !RestrictedEdit;
            if (GUILayout.Button("Add setup"))
            {
                int number = 1;
                while (setups.Any(x => string.Equals(x.Name, "Tank" + number, StringComparison.OrdinalIgnoreCase))) number++;
                setups.Add(new Setup { Name = "Tank" + number });
                tab = setups.Count - 1;
            }
            if (GUILayout.Button("Duplicate setup")) DuplicateSetup();
            GUI.enabled = oldEnabled && !pickingResources && !pickingRatio && setups.Count > 1 && !RestrictedEdit;
            if (GUILayout.Button("Remove setup"))
            {
                if (tab == 0) defaultChanged = true;
                setups.RemoveAt(tab);
                tab = Math.Max(0, tab - 1);
            }
            GUI.enabled = oldEnabled && !pickingResources && !pickingRatio;
            GUILayout.EndHorizontal();
            var current = setups[tab];
            double used = UsedVolume(current);
            GUILayout.Label(string.Format(CultureInfo.InvariantCulture,
                "Model bounds: {0:N1} L | Tank limit: {1:N1} L | Used: {2:N1} L | Free: {3:N1} L",
                partVolumeLiters, SetupLimit(current), used, Math.Max(0, SetupLimit(current) - used)));
            if (volumeProblem != "") DrawWarning(volumeProblem);
            if (used > SetupLimit(current)) DrawWarning("Setup exceeds capacity; reduce resource volumes before saving.");

            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width((rect.width - 32f) / 3f));
            GUILayout.Label("Setups (first = stock/list default)");
            GUILayout.BeginHorizontal();
            GUI.enabled = oldEnabled && !pickingResources && !pickingRatio && !RestrictedEdit && tab > 0;
            if (GUILayout.Button("Up")) MoveSetup(tab - 1);
            GUI.enabled = oldEnabled && !pickingResources && !pickingRatio && !RestrictedEdit && tab < setups.Count - 1;
            if (GUILayout.Button("Down")) MoveSetup(tab + 1);
            GUILayout.EndHorizontal();
            GUI.enabled = oldEnabled && !pickingResources && !pickingRatio && !RestrictedEdit;
            if (GUILayout.Button("Set as default")) MoveSetup(0);
            if (EditB9 && !defaultChanged) GUILayout.Label("B9: imported default priority retained.");
            GUI.enabled = oldEnabled && !pickingResources && !pickingRatio;
            setupScroll = GUILayout.BeginScrollView(setupScroll, GUILayout.Height(220));
            for (int i = 0; i < setups.Count; i++)
            {
                if (GUILayout.Toggle(tab == i, setups[i].Name, GUI.skin.button) && tab != i)
                {
                    tab = i;
                    scroll = Vector2.zero;
                    GUI.FocusControl(null);
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            current = setups[tab];
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            GUILayout.BeginHorizontal();
            GUILayout.Label("Setup name", GUILayout.Width(90));
            current.Name = GUILayout.TextField(current.Name);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Dry mass adjustment (t)"); current.MassAdjustment = GUILayout.TextField(current.MassAdjustment, GUILayout.Width(85));
            GUILayout.Label("Cost adjustment"); current.CostAdjustment = GUILayout.TextField(current.CostAdjustment, GUILayout.Width(85));
            GUILayout.EndHorizontal();
            if (current.OriginalTank != null) GUILayout.Label("B9 tank-type mass/cost coefficients are retained separately.");
            if (stock && (!string.IsNullOrWhiteSpace(current.MassAdjustment) || !string.IsNullOrWhiteSpace(current.CostAdjustment)))
                GUILayout.Label("Stock fallback uses resources only; switcher adjustments are not included.");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Fill all")) foreach (var f in current.Fuels) f.Fill = "100";
            if (GUILayout.Button("Empty all")) foreach (var f in current.Fuels) f.Fill = "0";
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Resource", GUILayout.ExpandWidth(true));
            GUILayout.Label("Volume (units)", GUILayout.Width(110));
            GUILayout.Label("Fill %", GUILayout.Width(65));
            GUILayout.Space(16);
            GUILayout.EndHorizontal();
            scroll = GUILayout.BeginScrollView(scroll, false, true, GUILayout.Height(190));
            foreach (var f in current.Fuels)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(f.Name, GUILayout.ExpandWidth(true));
                EditCapacity(current, f);
                f.Fill = GUILayout.TextField(f.Fill, GUILayout.Width(65));
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUI.enabled = oldEnabled && !pickingResources && !pickingRatio && !RestrictedEdit;
            if (GUILayout.Button(current.Fuels.Count == 0 ? "Add Resources" : "Change Resources"))
                OpenResourcePicker(current);
            GUI.enabled = oldEnabled && !pickingResources && !pickingRatio && !RestrictedEdit;
            if (GUILayout.Button("Apply tank ratio..."))
            {
                choosing = false;
                SetStatus("", false);
                ratioSetup = current;
                selectedRatio = null;
                ratioSearch = "";
                ratioScroll = Vector2.zero;
                pickingRatio = true;
                RefreshEditorLock();
            }
            GUI.enabled = oldEnabled && !pickingResources && !pickingRatio;
            if (!RatioScanner.IsReady) DrawWarning("Engine ratio scan unavailable or not yet complete.");
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        void DrawGeneratePane()
        {
            GUILayout.Label(dropInConfig ? "Drop-in files are saved outside GameData for manual integration." : "Saved patches apply after restarting KSP; current craft is not modified.");
            GUILayout.Label("Save and copy include all selected output formats, regardless of preview filter.");
            DrawReplacementConfirmation();
            if (GUILayout.Button(dropInConfig ? "Save drop-in config" : "Save ModuleManager patch")) Run(true);
            if (GUILayout.Button("Copy config to clipboard"))
            {
                Run(false);
                if (!string.IsNullOrWhiteSpace(preview))
                {
                    GUIUtility.systemCopyBuffer = preview;
                    SetStatus("Config copied to clipboard.", false);
                }
            }
        }

        void DrawExternalImport()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("CFG file path", GUILayout.Width(90)); importPath = GUILayout.TextField(importPath);
            if (GUILayout.Button("Import file")) ImportExternal(false);
            if (GUILayout.Button("Import clipboard")) ImportExternal(true);
            GUILayout.EndHorizontal();
            if (externalImport) GUILayout.Label("External configuration: drop-in output only. Select an installed part for patch output.");
        }
        void ImportExternal(bool clipboard)
        {
            string temp = null;
            try
            {
                string path = importPath.Trim().Trim('"');
                if (clipboard)
                {
                    temp = Path.GetTempFileName(); File.WriteAllText(temp, GUIUtility.systemCopyBuffer); path = temp;
                }
                ConfigNode root = ConfigNode.Load(path);
                if (root == null) throw new Exception("Cannot read configuration.");
                var parts = root.nodes.Cast<ConfigNode>().Where(n => n.name == "PART" || n.name.StartsWith("PART:NEEDS[", StringComparison.Ordinal)).ToArray();
                if (parts.Length > 1) throw new Exception("Import one PART at a time.");
                ConfigNode definition = parts.Length == 1 ? parts[0] : root;
                var modules = definition.nodes.Cast<ConfigNode>().Where(n => n.name == "MODULE" || n.name.StartsWith("MODULE:NEEDS[", StringComparison.Ordinal)).ToArray();
                var localTanks = root.nodes.Cast<ConfigNode>().Where(n => n.name == "B9_TANK_TYPE" || n.name.StartsWith("B9_TANK_TYPE:NEEDS[", StringComparison.Ordinal)).ToArray();
                var tanks = localTanks.Concat(GameDatabase.Instance.GetConfigNodes("B9_TANK_TYPE").Where(n => !localTanks.Any(t => t.GetValue("name") == n.GetValue("name")))).ToArray();
                var candidates = modules.Where(n => IsResourceSwitcher(n, tanks)).ToArray();
                if (candidates.Length > 1) throw new Exception("Provide a plain CFG with only one resource-switching MODULE.");
                if (root.nodes.Cast<ConfigNode>().Any(n => n.name.StartsWith("@", StringComparison.Ordinal) || n.name.StartsWith("%", StringComparison.Ordinal)))
                    throw new Exception("ModuleManager patch operations are not imported; provide a resolved PART or plain MODULE.");
                if (candidates.Length == 0 && !definition.HasNode("RESOURCE")) throw new Exception("No supported fuel module or stock resources found.");
                // Parse transactionally. External imports are independent of installed parts.
                var old = CaptureEdit();
                try
                {
                    setups.Clear(); replacementProblems.Clear(); restrictedProblems.Clear(); conversionProblems.Clear(); importProblem = "";
                    imported = candidates.FirstOrDefault();
                    sourceIndex = imported == null ? -1 : Array.IndexOf(modules.Where(n => n.GetValue("name") == imported.GetValue("name")).ToArray(), imported);
                    configPartName = parts.Length == 1 ? definition.GetValue("name") : (part != null ? part.partInfo.name : "ExternalTank");
                    if (!Safe(configPartName)) throw new Exception("Invalid or missing PART name.");
                    originalPartMass = Number(definition, "mass", part != null ? old.OriginalMass : double.NaN);
                    originalPartCost = Number(definition, "cost", part != null ? old.OriginalCost : double.NaN);
                    LoadResourceVolumes();
                    if (imported != null) ImportModule(imported, modules, tanks);
                    else
                    {
                        var setup = new Setup { Name = "Original" };
                        foreach (ConfigNode node in definition.GetNodes("RESOURCE"))
                        {
                            string resource = node.GetValue("name"); double cap = Number(node, "maxAmount", 0), amount = Number(node, "amount", cap);
                            if (!Safe(resource) || !(cap > 0) || amount < 0 || amount > cap) throw new Exception("Invalid stock resource: " + resource);
                            setup.Fuels.Add(new Fuel(resource, Fmt(cap), Fmt(100 * amount / cap)));
                        }
                        setups.Add(setup);
                    }
                    if (setups.Count == 0 || replacementProblems.Count > 0) throw new Exception(string.Join("; ", replacementProblems.ToArray()) + " No complete import available.");
                    var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < setups.Count; i++)
                    {
                        var x = setups[i]; string name = x.Name; int suffix = 1;
                        while (!SafeSetupName(name) || !usedNames.Add(name)) name = "Tank" + (i + 1) + "_" + suffix++;
                        x.Name = x.ImportedDisplayName = name; x.OriginalResourceNames = x.Fuels.Select(f => f.Name).ToArray();
                        x.OriginalCapacityLiters = UsedVolume(x);
                    }
                    originalSetupCount = setups.Count; LoadMassCost();
                    if (replacementProblems.Count > 0) throw new Exception(string.Join("; ", replacementProblems.ToArray()));
                    originalResources.Clear(); foreach (var f in setups.SelectMany(x => x.Fuels)) originalResources.Add(f.Name);
                    tankVolumeLiters = setups.Max(x => x.OriginalCapacityLiters); partVolumeLiters = 0;
                    volumeProblem = "External import: capacity inferred from the largest supplied setup (no model measurement).";
                    originalConfig = OriginalFuelConfig(definition, candidates, tanks);
                    tab = 0; defaultChanged = false; externalImport = true; dropInConfig = true; ignoreUnsupported = false;
                    verifiedCosmeticB9 = false; stock = imported == null; b9 = imported != null && imported.GetValue("name") == "ModuleB9PartSwitch";
                    fs = imported != null && imported.GetValue("name") == "FSfuelSwitch"; ifs = imported != null && imported.GetValue("name") == "InterstellarFuelSwitch";
                    patchName = configPartName + "-external-fuelSwitchPatch"; replaceExisting = false; choosing = false;
                    preview = ""; previewSections.Clear();
                    SetStatus("Imported " + setups.Count + " setups from external configuration.", false);
                }
                catch { RestoreEdit(old); throw; }
            }
            catch (Exception e) { SetStatus("Import failed: " + e.Message, true); }
            finally { if (temp != null) try { File.Delete(temp); } catch (IOException) { } }
        }
        // Capture the relevant original blocks at import time, independent of subsequent edits.
        static string OriginalFuelConfig(ConfigNode definition, ConfigNode[] candidates, ConfigNode[] tankDefs)
        {
            if (candidates.Length == 0)
                return string.Join("\n", definition.GetNodes("RESOURCE").Select(NodeText).ToArray());

            var blocks = new List<ConfigNode>(candidates);
            var referencedTanks = new HashSet<string>(StringComparer.Ordinal);
            foreach (ConfigNode module in candidates)
            {
                if (module.GetValue("name") != "ModuleB9PartSwitch") continue;
                foreach (ConfigNode subtype in module.GetNodes("SUBTYPE"))
                {
                    string tank = subtype.GetValue("tankType");
                    if (!string.IsNullOrEmpty(tank)) referencedTanks.Add(tank);
                }
            }
            blocks.AddRange(tankDefs.Where(t => referencedTanks.Contains(t.GetValue("name"))).Distinct());
            return string.Join("\n", blocks.Select(NodeText).ToArray());
        }

        static string NodeText(ConfigNode node)
        {
            var sb = new StringBuilder(); EmitNode(sb, node, ""); return sb.ToString();
        }
        void DrawPreview(bool comparison)
        {
            previewFormat = GUILayout.SelectionGrid(previewFormat, new[] { "All", "Stock", "B9", "Firespitter", "IFS" }, 5);
            if (GUILayout.Button("Refresh preview")) Run(false);
            DrawStatus();
            string shown = preview;
            if (previewFormat != 0 && !string.IsNullOrEmpty(preview) && !previewSections.TryGetValue(previewFormat, out shown)) shown = "No output for this format.";
            if (!comparison)
            {
                previewScroll = GUILayout.BeginScrollView(previewScroll, GUILayout.ExpandHeight(true));
                GUILayout.TextArea(shown ?? ""); GUILayout.EndScrollView(); return;
            }
            GUILayout.BeginHorizontal();
            DrawDiffPane("Original", originalConfig, shown, false, ref originalScroll);
            DrawDiffPane("Generated", shown, originalConfig, true, ref previewScroll);
            GUILayout.EndHorizontal();
            GUILayout.Label("Colored lines differ textually; this is not a simulated ModuleManager result.");
        }
        void DrawDiffPane(string title, string text, string other, bool added, ref Vector2 position)
        {
            var counts = (other ?? "").Split('\n').GroupBy(x => x.Trim()).ToDictionary(x => x.Key, x => x.Count());
            GUILayout.BeginVertical(GUILayout.Width((rect.width - 40) / 2)); GUILayout.Label(title);
            position = GUILayout.BeginScrollView(position, GUILayout.ExpandHeight(true));
            var style = new GUIStyle(GUI.skin.label) { wordWrap = false };
            foreach (string line in (text ?? "").Split('\n'))
            {
                string key = line.Trim(); int count; bool same = counts.TryGetValue(key, out count) && count > 0;
                if (same) counts[key] = count - 1;
                style.normal.textColor = same ? GUI.skin.label.normal.textColor : (added ? new Color(.45f, .85f, .45f) : new Color(1f, .65f, .25f));
                GUILayout.Label((same ? "  " : added ? "+ " : "- ") + line.TrimEnd('\r'), style);
            }
            GUILayout.EndScrollView(); GUILayout.EndVertical();
        }
        void DrawRatioPicker(int id)
        {
            GUILayout.Label("Select a mixture. Apply replaces the current setup's resources.");
            GUILayout.Label("All resources will be filled to 100% of their allocated capacity.");
            if (!RatioScanner.IsReady) DrawWarning("Engine ratio scan is not yet available.");
            else if (RatioScanner.Ratios.Count == 0) DrawWarning("No tank ratios found.");
            if (!(SetupLimit(ratioSetup) > 0)) DrawWarning("No usable tank volume is available: " + volumeProblem);
            ratioSearch = GUILayout.TextField(ratioSearch);
            ratioScroll = GUILayout.BeginScrollView(ratioScroll, GUILayout.Height(300));
            foreach (var mixture in RatioScanner.Ratios)
            {
                if (mixture.Label.IndexOf(ratioSearch, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (GUILayout.Toggle(selectedRatio == mixture, mixture.Label + " (" + mixture.Occurrences + ")"))
                    selectedRatio = mixture;
            }
            GUILayout.EndScrollView();
            if (selectedRatio != null)
            {
                double total = selectedRatio.Resources.Sum(r => r.FuelRatio * ResourceVolume(r.Name));
                foreach (var resource in selectedRatio.Resources)
                    GUILayout.Label(resource.Name + ": " + (SetupLimit(ratioSetup) * resource.FuelRatio / total).ToString("N1", CultureInfo.InvariantCulture) + " units");
            }
            DrawStatus();
            GUILayout.BeginHorizontal();
            bool old = GUI.enabled;
            GUI.enabled = old && selectedRatio != null && SetupLimit(ratioSetup) > 0;
            if (GUILayout.Button("Apply")) ApplyTankRatio();
            GUI.enabled = old;
            if (GUILayout.Button("Cancel")) pickingRatio = false;
            GUILayout.EndHorizontal();
            GUI.DragWindow();
        }

        void ApplyTankRatio()
        {
            if (RestrictedEdit || selectedRatio == null || !setups.Contains(ratioSetup) || !(SetupLimit(ratioSetup) > 0)) return;
            try
            {
                // Use the same volume definitions as the editor's capacity validator.
                double total = selectedRatio.Resources.Sum(r => r.FuelRatio * ResourceVolume(r.Name));
                if (!(total > 0) || double.IsInfinity(total)) throw new Exception("Invalid mixture volume.");
                var proposed = new Setup();
                foreach (var resource in selectedRatio.Resources)
                {
                    if (PartResourceLibrary.Instance.GetDefinition(resource.Name) == null)
                        throw new Exception("Unknown resource: " + resource.Name);
                    double units = SetupLimit(ratioSetup) * (resource.FuelRatio / total);
                    if (!(units > 0) || double.IsInfinity(units)) throw new Exception("Invalid resource capacity.");
                    proposed.Fuels.Add(new Fuel(resource.Name, Fmt(units), "100"));
                }
                if (UsedVolume(proposed) > SetupLimit(ratioSetup))
                {
                    double factor = SetupLimit(ratioSetup) / UsedVolume(proposed) * (1 - 1e-14);
                    foreach (var fuel in proposed.Fuels) fuel.Capacity = Fmt(Parse(fuel.Capacity) * factor);
                }
                if (UsedVolume(proposed) > SetupLimit(ratioSetup)) throw new Exception("Mixture exceeds tank capacity.");
                // Replace the entire resource list, regardless of previous allocation.
                ratioSetup.Fuels = proposed.Fuels;
                preview = "";
                pickingRatio = false;
                SetStatus("Applied tank ratio: " + selectedRatio.Label, false);
            }
            catch (Exception e) { SetStatus(e.Message, true); }
        }

        void OpenResourcePicker(Setup setup)
        {
            if (RestrictedEdit) return;
            pickerSetup = setup;
            selectedResources.Clear();
            foreach (var fuel in setup.Fuels) selectedResources.Add(fuel.Name);
            availableResources = PartResourceLibrary.Instance.resourceDefinitions
                .Cast<PartResourceDefinition>().Select(x => x.name)
                .Concat(selectedResources).Distinct().OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
            resourceSearch = "";
            pickerScroll = Vector2.zero;
            pickingResources = true;
        }

        void DrawResourcePicker(int id)
        {
            GUILayout.Label("Select desired resources, then click OK");
            DrawStatus();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Search", GUILayout.Width(60));
            resourceSearch = GUILayout.TextField(resourceSearch);
            GUILayout.EndHorizontal();
            pickerScroll = GUILayout.BeginScrollView(pickerScroll, GUILayout.Height(395));
            foreach (string name in availableResources)
            {
                if (name.IndexOf(resourceSearch, StringComparison.OrdinalIgnoreCase) < 0) continue;
                bool selected = GUILayout.Toggle(selectedResources.Contains(name), name);
                if (selected) selectedResources.Add(name);
                else selectedResources.Remove(name);
            }
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("OK") && !RestrictedEdit)
            {
                var proposed = new Setup();
                proposed.Fuels.AddRange(pickerSetup.Fuels.Where(x => selectedResources.Contains(x.Name)));
                string[] added = availableResources.Where(name => selectedResources.Contains(name) &&
                    !proposed.Fuels.Any(x => x.Name == name)).ToArray();
                double free = SetupLimit(pickerSetup) - UsedVolume(proposed);
                if (added.Length > 0 && !(free > 0))
                {
                    SetStatus("No free tank volume. Reduce capacities or deselect resources first.", true);
                }
                else
                {
                    foreach (string name in added)
                    {
                        double units = Math.Min(100, free / added.Length / ResourceVolume(name));
                        proposed.Fuels.Add(new Fuel(name, Fmt(units)));
                    }
                    pickerSetup.Fuels = proposed.Fuels;
                    pickingResources = false;
                    SetStatus("", false);
                }
            }
            if (GUILayout.Button("Cancel")) pickingResources = false;
            GUILayout.EndHorizontal();
            GUI.DragWindow();
        }

        static double Parse(string value)
        {
            double result;
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) ||
                double.IsNaN(result) || double.IsInfinity(result)) throw new Exception("Invalid number: " + value);
            return result;
        }

        static string Initial(Fuel fuel)
        {
            return Fmt(Parse(fuel.Capacity) * (Parse(fuel.Fill) / 100));
        }

        static string Fmt(double v)
        {
            return v.ToString("G17",CultureInfo.InvariantCulture);
        }
        static bool Safe(string s)
        {
            return !string.IsNullOrEmpty(s)&&s.All(c=>char.IsLetterOrDigit(c)||c=='_'||c=='-'||c=='.');
        }
        static bool SafeSetupName(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && name.All(c => char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-' || c == '.' || c == '/');
        }

        static string SetupId(string name)
        {
            // Escape underscores and spaces separately to avoid identifier collisions.
            return name.Replace("_", "_u").Replace(" ", "_s").Replace("/", "_f");
        }

        void Validate(bool save)
        {
            if (externalImport && !dropInConfig) throw new Exception("External imports are drop-in only; select the installed part again to generate a replacement patch.");
            if(importProblem!="")throw new Exception(importProblem);
            if (replacementProblems.Count > 0) throw new Exception(string.Join("\n", replacementProblems.ToArray()));
            if (RestrictedEdit && imported != null && (setups.Count != originalSetupCount ||
                setups.Where((setup, index) => setup.OriginalIndex != index || setup.OriginalResourceNames == null ||
                    !setup.OriginalResourceNames.SequenceEqual(setup.Fuels.Select(f => f.Name))).Any()))
                throw new Exception("Imported setup structure has changed. Re-select the part or enable Ignore unsupported settings.");
            if (RestrictedOutput)
            {
                string type = imported.GetValue("name");
                if (stock || b9 != (type == "ModuleB9PartSwitch") || fs != (type == "FSfuelSwitch") || ifs != (type == "InterstellarFuelSwitch"))
                    throw new Exception("Restricted editing requires selecting only the original fuel switcher.");
            }
            if (EditB9 && Number(imported, "baseVolume", 0) <= 0 && setups.Any(x => x.OriginalSubtype == null && x.Fuels.Count > 0))
                throw new Exception("Cannot add a subtype to a B9 module with no positive baseVolume.");
            if(save && !dropInConfig && imported!=null&&!replaceExisting)throw new Exception("Confirm replacement of the imported fuel switcher.");
            if(!externalImport && part != null && part.Modules.Cast<PartModule>().Any(m=>m.moduleName=="ModuleFuelTanks"))throw new Exception("Modular Fuel Tanks is not supported.");
            if(!externalImport && part != null && imported==null&&part.Modules.Cast<PartModule>().Any(m=>IsSwitcher(m.moduleName) && !(verifiedCosmeticB9 && m.moduleName == "ModuleB9PartSwitch")))throw new Exception("Existing switcher could not be safely imported.");
            if (stock && !b9 && !fs && !ifs && (HasAdjustment(true) || HasAdjustment(false))) throw new Exception("Stock-only output cannot represent switcher mass/cost adjustments. Clear adjustments or select a switcher.");
            if (!stock && !b9 && !fs && !ifs) throw new Exception("Select at least one output format.");
            if((!externalImport && (part == null || !Safe(part.partInfo.name))) || !Safe(configPartName))throw new Exception("Unsupported part name.");
            if (setups.Count == 0) throw new Exception("Add at least one setup.");
            if (!(tankVolumeLiters > 0)) throw new Exception("Cannot determine available part volume: " + volumeProblem);
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var s in setups)
            {
                s.Name = s.Name.Trim();
                if (!string.IsNullOrWhiteSpace(s.MassAdjustment)) Parse(s.MassAdjustment);
                if (!string.IsNullOrWhiteSpace(s.CostAdjustment)) Parse(s.CostAdjustment);
                if (!SafeSetupName(s.Name) || !names.Add(s.Name))
                    throw new Exception("Setup names must be nonempty and unique; use letters, numbers, spaces, underscores, hyphens or periods.");
                if(s.Fuels.Count==0&&(fs||ifs))throw new Exception("Empty configurations currently supported only by B9.");
                if (UsedVolume(s) > SetupLimit(s) + Math.Max(1e-9, SetupLimit(s) * 1e-10))
                    throw new Exception("Setup " + s.Name + " exceeds available tank volume.");
                var resources=new HashSet<string>();
                foreach(var f in s.Fuels)
                {
                    double v;
                    if(!Safe(f.Name)||PartResourceLibrary.Instance.GetDefinition(f.Name)==null||!resources.Add(f.Name))throw new Exception("Unknown or repeated resource: "+f.Name);
                    if(!double.TryParse(f.Capacity,NumberStyles.Float,CultureInfo.InvariantCulture,out v)||double.IsNaN(v)||double.IsInfinity(v)||v<=0)throw new Exception("Invalid capacity: "+f.Capacity);
                    double fill = Parse(f.Fill);
                    if (fill < 0 || fill > 100) throw new Exception("Fill percentage must be between 0 and 100: " + f.Name);
                    f.Capacity = Fmt(v);
                    f.Fill = Fmt(fill);
                }
            }
        }
        bool generatedThisEvent;
        void Run(bool save)
        {
            try
            {
                preview = "";
                previewScroll = Vector2.zero;
                Validate(save);
                preview=Generate();
                generatedThisEvent = true;
                if (string.IsNullOrWhiteSpace(preview)) throw new Exception("No patch was generated. Check the selected output formats.");
                SetStatus("Preview generated.", false);
                if(save)
                {
                    string dir = dropInConfig ? Path.Combine(KSPUtil.ApplicationRootPath, "FuelSwitchConfiguratorExports") : GeneratedDirectory();
                    Directory.CreateDirectory(dir);
                    string path = Path.Combine(dir, PatchFileName());
                    if (dropInConfig)
                    {
                        if (File.Exists(path)) throw new Exception("Drop-in export already exists. Choose another config name.");
                        File.WriteAllText(path, preview, new UTF8Encoding(false));
                        SetStatus("Saved drop-in config: " + path, false);
                        return;
                    }
                    if (File.Exists(path) && !File.ReadLines(path).Any(line => line.TrimStart().StartsWith("@PART[" + configPartName + "]:", StringComparison.Ordinal)))
                        throw new Exception("Patch filename is already used by another configuration.");
                    if (Directory.EnumerateFiles(dir, "*.cfg").Any(file =>
                        !string.Equals(file, path, StringComparison.OrdinalIgnoreCase) &&
                        File.ReadLines(file).Any(line => line.TrimStart().StartsWith("@PART[" + configPartName + "]:", StringComparison.Ordinal))))
                        throw new Exception("A patch for this part already exists under another name. Move or remove it before saving.");
                    File.WriteAllText(path,preview,new UTF8Encoding(false));
                    SetStatus("Saved: "+path, false);
                }
            }
            catch(Exception e)
            {
                if (!save) preview = "";
                SetStatus((save ? "Save failed: " : "Preview failed: ") + e.Message, true);
                Debug.LogWarning("[FuelSwitchConfigurator] " + error + "\n" + e);
            }
        }
        string Generate()
        {
            var sb=new StringBuilder();
            previewSections.Clear();
            string p=configPartName;
            string prefix="FSC_"+p.Replace('.','_').Replace('-','_');
            var resources=setups.SelectMany(s=>s.Fuels).Select(f=>f.Name).Concat(originalResources).Distinct().ToArray();
            if (dropInConfig)
                sb.AppendLine("// Drop-in configuration for " + p + "\n// Replace existing managed RESOURCE and fuel switch MODULE nodes in the original PART.\n// Keep unrelated modules. Place B9_TANK_TYPE definitions at file root, not inside PART.\n// These are insertion blocks, not a complete PART or a ModuleManager replacement patch.\n");
            if (ignoreUnsupported && imported != null)
                sb.AppendLine("// Ignore unsupported settings enabled: conversion may discard ancillary settings. Review all linked modules.");
            if (RestrictedOutput && !EditB9)
            {
                EmitRestrictedListSwitcher(sb, p);
                previewSections[imported.GetValue("name") == "FSfuelSwitch" ? 3 : 4] = sb.ToString();
                return sb.ToString();
            }
            string sectionHeader = sb.ToString();
            int sectionStart = sb.Length;
            if (EditB9)
            {
                EmitExistingB9(sb, p, prefix);
            }
            else if(b9)
            {
                foreach(var s in setups.Where(x=>x.Fuels.Count>0))
                {
                    sb.AppendLine("B9_TANK_TYPE:NEEDS[B9PartSwitch]\n{\n    name = "+prefix+"_"+SetupId(s.Name)+"\n    tankMass = 0\n    tankCost = 0");
                    foreach(var f in s.Fuels)sb.AppendLine("    RESOURCE\n    {\n        name = "+f.Name+"\n        unitsPerVolume = "+Fmt(Parse(f.Capacity) / tankVolumeLiters)+"\n        percentFilled = "+f.Fill+"\n    }");
                    sb.AppendLine("}\n");
                }
            }
            if(b9 && !EditB9)Emit(sb,"B9PartSwitch","ModuleB9PartSwitch",p,prefix,resources);
            if (b9) previewSections[2] = sectionHeader + sb.ToString(sectionStart, sb.Length - sectionStart);
            sectionStart = sb.Length;
            if(fs)Emit(sb,"Firespitter"+(b9?",!B9PartSwitch":""),"FSfuelSwitch",p,prefix,resources);
            if (fs) previewSections[3] = sectionHeader + sb.ToString(sectionStart, sb.Length - sectionStart);
            sectionStart = sb.Length;
            if(ifs)Emit(sb,"InterstellarFuelSwitch"+(b9?",!B9PartSwitch":"")+(fs?",!Firespitter":""),"InterstellarFuelSwitch",p,prefix,resources);
            if (ifs) previewSections[4] = sectionHeader + sb.ToString(sectionStart, sb.Length - sectionStart);
            sectionStart = sb.Length;
            if (stock)
            {
                var exclusions = new List<string>();
                if (b9) exclusions.Add("!B9PartSwitch");
                if (fs) exclusions.Add("!Firespitter");
                if (ifs) exclusions.Add("!InterstellarFuelSwitch");
                Emit(sb, string.Join(",", exclusions.ToArray()), null, p, prefix, resources);
                previewSections[1] = sectionHeader + sb.ToString(sectionStart, sb.Length - sectionStart);
            }
            return sb.ToString();
        }
        // Write a private tank definition per setup, retaining the original tank's
        // non-resource metadata. Do not alter shared B9_TANK_TYPE definitions.
        static void EmitNode(StringBuilder sb, ConfigNode node, string indent)
        {
            sb.AppendLine(indent + node.name);
            sb.AppendLine(indent + "{");
            foreach (ConfigNode.Value v in node.values)
                sb.AppendLine(indent + "    " + v.name + " = " + v.value);
            foreach (ConfigNode child in node.nodes) EmitNode(sb, child, indent + "    ");
            sb.AppendLine(indent + "}");
        }

        static void EmitRawSettings(StringBuilder sb, ConfigNode original, string indent,
            string[] editedValues, string[] editedNodes)
        {
            foreach (ConfigNode.Value v in original.values)
                if (!editedValues.Contains(v.name)) sb.AppendLine(indent + v.name + " = " + v.value);
            foreach (ConfigNode node in original.nodes)
                if (!editedNodes.Contains(node.name)) EmitNode(sb, node, indent);
        }

        // Re-emit imported ancillary data explicitly in the in-place patch.
        // Remove all occurrences before restoring them, so repeated values and
        // nested nodes do not accumulate on the existing module or subtype.
        static void EmitPreservedSettings(StringBuilder sb, ConfigNode original, string indent,
            string[] editedValues, string[] editedNodes)
        {
            foreach (var group in original.values.Cast<ConfigNode.Value>()
                .Where(v => !editedValues.Contains(v.name)).GroupBy(v => v.name))
            {
                if (!Safe(group.Key)) throw new Exception("Cannot safely write imported field: " + group.Key);
                sb.AppendLine(indent + "!" + group.Key + ",* = DELETE");
                foreach (ConfigNode.Value value in group)
                    sb.AppendLine(indent + value.name + " = " + value.value);
            }
            foreach (var group in original.nodes.Cast<ConfigNode>()
                .Where(n => !editedNodes.Contains(n.name)).GroupBy(n => n.name))
            {
                if (!Safe(group.Key)) throw new Exception("Cannot safely write imported node: " + group.Key);
                sb.AppendLine(indent + "!" + group.Key + ",* {}");
                foreach (ConfigNode node in group) EmitNode(sb, node, indent);
            }
        }

        void EmitExistingB9(StringBuilder sb, string p, string prefix)
        {
            string id = imported.GetValue("moduleID");
            string selector = !string.IsNullOrEmpty(id) && Safe(id)
                ? "MODULE[ModuleB9PartSwitch]:HAS[#moduleID[" + id + "]]"
                : "MODULE[ModuleB9PartSwitch]," + sourceIndex;
            string guard = !string.IsNullOrEmpty(id) && Safe(id)
                ? "MODULE[ModuleB9PartSwitch]:HAS[#moduleID[" + id + "]]," : "MODULE[ModuleB9PartSwitch],";
            var tankNames = new Dictionary<Setup, string>();
            foreach (Setup setup in setups)
            {
                string tankName = prefix + "_" + SetupId(setup.Name);
                tankNames[setup] = setup.Fuels.Count == 0 && setup.OriginalTank == null ? "Structural" : tankName;
                if (tankNames[setup] == "Structural") continue;
                double nominal = setup.OriginalSubtype == null ? Number(imported, "baseVolume", 0) : setup.B9Volume;
                if (!(nominal > 0)) throw new Exception("No positive nominal B9 volume for " + setup.Name);
                sb.AppendLine("B9_TANK_TYPE:NEEDS[B9PartSwitch]\n{\n    name = " + tankName);
                if (setup.OriginalTank != null)
                {
                    foreach (ConfigNode.Value v in setup.OriginalTank.values)
                        if (v.name != "name") sb.AppendLine("    " + v.name + " = " + v.value);
                    foreach (ConfigNode child in setup.OriginalTank.nodes)
                        if (child.name != "RESOURCE") EmitNode(sb, child, "    ");
                }
                else sb.AppendLine("    tankMass = 0\n    tankCost = 0");
                foreach (Fuel f in setup.Fuels)
                {
                    sb.AppendLine("    RESOURCE\n    {\n        name = " + f.Name + "\n        unitsPerVolume = " + Fmt(Parse(f.Capacity) / nominal) + "\n        percentFilled = " + f.Fill);
                    ConfigNode original = setup.OriginalTank == null ? null : setup.OriginalTank.GetNodes("RESOURCE").FirstOrDefault(x => x.GetValue("name") == f.Name);
                    if (original != null)
                    {
                        foreach (ConfigNode.Value v in original.values)
                            if (v.name != "name" && v.name != "unitsPerVolume" && v.name != "percentFilled") sb.AppendLine("        " + v.name + " = " + v.value);
                        foreach (ConfigNode child in original.nodes) EmitNode(sb, child, "        ");
                    }
                    sb.AppendLine("    }");
                }
                sb.AppendLine("}\n");
            }
            if (dropInConfig)
            {
                sb.AppendLine("// Insert the following module inside PART (replacing the original fuel module).\nMODULE:NEEDS[B9PartSwitch]\n{");
                EmitRawSettings(sb, imported, "    ", new string[0], new[] { "SUBTYPE" });
                EmitOrderedB9Subtypes(sb, tankNames, "    ");
                sb.AppendLine("}\n");
                return;
            }
            sb.AppendLine("@PART[" + p + "]:HAS[" + guard + "!MODULE[ModuleFuelTanks]]:NEEDS[B9PartSwitch]:FINAL\n{");
            foreach (string resource in originalResources.OrderBy(x => x, StringComparer.Ordinal))
                if (Safe(resource)) sb.AppendLine("    !RESOURCE[" + resource + "] {}");
            sb.AppendLine("    @" + selector + "\n    {");
            EmitPreservedSettings(sb, imported, "        ", new[] { "name" }, new[] { "SUBTYPE" });
            // Rebuild only the subtype list, preserving identities and all metadata.
            sb.AppendLine("        !SUBTYPE,* {}");
            EmitOrderedB9Subtypes(sb, tankNames, "        ");
            sb.AppendLine("    }\n}\n");
        }

        void EmitOrderedB9Subtypes(StringBuilder sb, Dictionary<Setup, string> tankNames, string indent)
        {
            var names = new HashSet<string>(imported.GetNodes("SUBTYPE").Select(x => x.GetValue("name")), StringComparer.OrdinalIgnoreCase);
            foreach (Setup setup in setups)
            {
                string inner = indent + "    ";
                sb.AppendLine(indent + "SUBTYPE\n" + indent + "{");
                if (setup.OriginalSubtype != null)
                    EmitRawSettings(sb, setup.OriginalSubtype, inner, new[] { "name", "title", "tankType", "percentFilled", "addedMass", "addedCost" }.Concat(defaultChanged || setup.OriginalIndex < 0 ? new[] { "defaultSubtypePriority" } : new string[0]).ToArray(), new string[0]);
                string name = setup.OriginalIndex >= 0 && setup.OriginalSubtype != null ? setup.OriginalSubtype.GetValue("name") : SetupId(setup.Name);
                if (setup.OriginalIndex < 0) while (!names.Add(name)) name += "_new";
                sb.AppendLine(inner + "name = " + name);
                string title = setup.OriginalSubtype != null && setup.Name == setup.ImportedDisplayName ? setup.OriginalSubtype.GetValue("title") : setup.Name;
                if (!string.IsNullOrEmpty(title)) sb.AppendLine(inner + "title = " + title);
                sb.AppendLine(inner + "tankType = " + tankNames[setup]);
                EmitB9MassCost(sb, setup, inner);
                if (defaultChanged) sb.AppendLine(inner + "defaultSubtypePriority = " + (setup == setups[0] ? "1" : "0"));
                sb.AppendLine(indent + "}");
            }
        }
        void EmitRestrictedListSwitcher(StringBuilder sb, string p)
        {
            string type = imported.GetValue("name");
            string labels = type == "FSfuelSwitch" ? "tankGuiNames" : "tankSwitchNames";
            if (imported.HasValue("tankSwitchNames")) labels = "tankSwitchNames";
            else if (imported.HasValue("tankGuiNames")) labels = "tankGuiNames";
            if (dropInConfig)
            {
                sb.AppendLine("// Insert inside PART, replacing the original fuel module.\nMODULE:NEEDS[" + (type == "FSfuelSwitch" ? "Firespitter" : "InterstellarFuelSwitch") + "]\n{");
                EmitRawSettings(sb, imported, "    ", new[] { "resourceAmounts", "initialResourceAmounts", labels, "tankMass", "tankCost", "basePartMass" }, new string[0]);
                EmitListMassCost(sb, type, "    ");
                sb.AppendLine("    resourceAmounts = " + string.Join(";", setups.Select(x => string.Join(",", x.Fuels.Select(f => f.Capacity).ToArray())).ToArray()));
                sb.AppendLine("    initialResourceAmounts = " + string.Join(";", setups.Select(x => string.Join(",", x.Fuels.Select(Initial).ToArray())).ToArray()));
                string[] rawLabels = Split(imported.GetValue(labels), ';');
                sb.AppendLine("    " + labels + " = " + string.Join(";", setups.Select(x => x.Name == x.ImportedDisplayName && rawLabels.Length == setups.Count ? rawLabels[x.OriginalIndex] : x.Name).ToArray()));
                sb.AppendLine("}\n");
                return;
            }
            sb.AppendLine("@PART[" + p + "]:HAS[MODULE[" + type + "],!MODULE[ModuleFuelTanks]]:NEEDS[" + (type == "FSfuelSwitch" ? "Firespitter" : "InterstellarFuelSwitch") + "]:FINAL\n{");
            sb.AppendLine("    @MODULE[" + type + "]," + sourceIndex + "\n    {");
            EmitPreservedSettings(sb, imported, "        ",
                setups.Any(x => x.Name != x.ImportedDisplayName)
                    ? new[] { "name", "resourceAmounts", "initialResourceAmounts", labels, "tankMass", "tankCost", "basePartMass" }
                    : new[] { "name", "resourceAmounts", "initialResourceAmounts", "tankMass", "tankCost", "basePartMass" }, new string[0]);
            EmitListMassCost(sb, type, "        ", "%");
            sb.AppendLine("        %resourceAmounts = " + string.Join(";", setups.Select(x => string.Join(",", x.Fuels.Select(f => f.Capacity).ToArray())).ToArray()));
            sb.AppendLine("        %initialResourceAmounts = " + string.Join(";", setups.Select(x => string.Join(",", x.Fuels.Select(Initial).ToArray())).ToArray()));
            if (setups.Any(x => x.Name != x.ImportedDisplayName))
            {
                string[] originalLabels = Split(imported.GetValue(labels), ';');
                sb.AppendLine("        %" + labels + " = " + string.Join(";", setups.Select(x => x.Name == x.ImportedDisplayName && originalLabels.Length == setups.Count ? originalLabels[x.OriginalIndex] : x.Name).ToArray()));
            }
            sb.AppendLine("    }\n}\n");
        }

        // Imported list fields are indexed by original setup, not by display order/name.
        double? ImportedListNumber(Setup setup, string field)
        {
            if (!HasListMassCost || setup.OriginalIndex < 0 || !imported.HasValue(field)) return null;
            if (imported.GetValues(field).Length != 1) throw new Exception("Repeated imported " + field + " cannot be converted safely.");
            string[] values = Split(imported.GetValue(field), ';');
            if (values.Length != originalSetupCount && values.Length != 1)
                throw new Exception("Imported " + field + " count does not match the original setups.");
            string value = values[values.Length == 1 ? 0 : setup.OriginalIndex];
            return Parse(value);
        }

        double ConversionBaseMass()
        {
            double value = imported == null ? originalPartMass : Number(imported, "basePartMass", originalPartMass);
            if (double.IsNaN(value) || double.IsInfinity(value)) throw new Exception("Original part mass is unavailable.");
            return value;
        }

        void LoadMassCost()
        {
            foreach (var setup in setups)
            {
                try
                {
                    if (setup.OriginalSubtype != null)
                    {
                        if (setup.OriginalSubtype.HasValue("addedMass")) setup.MassAdjustment = Fmt(Number(setup.OriginalSubtype, "addedMass", 0));
                        if (setup.OriginalSubtype.HasValue("addedCost")) setup.CostAdjustment = Fmt(Number(setup.OriginalSubtype, "addedCost", 0));
                    }
                    else
                    {
                        double? m = ImportedListNumber(setup, "tankMass"), c = ImportedListNumber(setup, "tankCost");
                        if (m.HasValue) setup.MassAdjustment = Fmt(m.Value - ConversionBaseMass());
                        if (c.HasValue)
                        {
                            if (double.IsNaN(originalPartCost)) throw new Exception("Original cost unavailable.");
                            setup.CostAdjustment = Fmt(c.Value - originalPartCost);
                        }
                    }
                }
                catch (Exception e) { RestrictReplacement("Mass/cost for " + setup.Name + ": " + e.Message); }
            }
        }
        void EmitB9MassCost(StringBuilder sb, Setup setup, string indent)
        {
            if (!string.IsNullOrWhiteSpace(setup.MassAdjustment)) sb.AppendLine(indent + "addedMass = " + Fmt(Parse(setup.MassAdjustment)));
            if (!string.IsNullOrWhiteSpace(setup.CostAdjustment)) sb.AppendLine(indent + "addedCost = " + Fmt(Parse(setup.CostAdjustment)));
        }
        double ListAdjustment(Setup x, bool mass)
        {
            string v = mass ? x.MassAdjustment : x.CostAdjustment;
            double delta = string.IsNullOrWhiteSpace(v) ? 0 : Parse(v);
            // B9 tank types also contribute per-volume mass/cost.
            if (x.OriginalTank != null)
                delta += Number(x.OriginalTank, mass ? "tankMass" : "tankCost", 0) * x.B9Volume;
            double baseline = mass ? ConversionBaseMass() : originalPartCost;
            if (double.IsNaN(baseline) || double.IsInfinity(baseline)) throw new Exception("Original part mass/cost unavailable.");
            return baseline + delta;
        }
        bool HasAdjustment(bool mass)
        {
            return setups.Any(x => !string.IsNullOrWhiteSpace(mass ? x.MassAdjustment : x.CostAdjustment) ||
                (x.OriginalTank != null && Number(x.OriginalTank, mass ? "tankMass" : "tankCost", 0) != 0));
        }
        void EmitListMassCost(StringBuilder sb, string module, string indent, string op = "")
        {
            if (HasAdjustment(true)) sb.AppendLine(indent + op + "tankMass = " + string.Join(";", setups.Select(x => Fmt(ListAdjustment(x, true))).ToArray()));
            else if (op != "" && imported.HasValue("tankMass")) sb.AppendLine(indent + "!tankMass = DELETE");
            if (HasAdjustment(false)) sb.AppendLine(indent + op + "tankCost = " + string.Join(";", setups.Select(x => Fmt(ListAdjustment(x, false))).ToArray()));
            else if (op != "" && imported.HasValue("tankCost")) sb.AppendLine(indent + "!tankCost = DELETE");
            if (imported != null && imported.HasValue("basePartMass")) sb.AppendLine(indent + op + "basePartMass = " + Fmt(ConversionBaseMass()));
        }

        void Emit(StringBuilder sb, string needs, string module, string p, string prefix, string[] resources)
        {
            string condition = string.IsNullOrEmpty(needs) ? "" : ":NEEDS[" + needs + "]";
            string indent = dropInConfig ? "" : "    ";
            if (!dropInConfig)
            {
                string guard = imported == null
                    ? (verifiedCosmeticB9 ? "!MODULE[ModuleB9PartSwitch]:HAS[#moduleID[FSCFuel]]," : "!MODULE[ModuleB9PartSwitch],") + "!MODULE[FSfuelSwitch],!MODULE[InterstellarFuelSwitch],"
                    : "MODULE[" + imported.GetValue("name") + "],";
                sb.AppendLine("@PART[" + p + "]:HAS[" + guard + "!MODULE[ModuleFuelTanks]]" + condition + ":FINAL\n{");
                if (imported != null) sb.AppendLine("    !MODULE[" + imported.GetValue("name") + "]," + sourceIndex + " {}");
                foreach (string r in resources) sb.AppendLine("    !RESOURCE[" + r + "] {}");
            }
            else sb.AppendLine("// Insert the following " + (module ?? "stock RESOURCE") + " block(s) inside PART.");
            if (module == null)
            {
                sb.AppendLine(indent + "// Setup: " + setups[0].Name);
                foreach (var f in setups[0].Fuels)
                {
                    sb.AppendLine(indent + "RESOURCE" + (dropInConfig ? condition : ""));
                    sb.AppendLine(indent + "{");
                    sb.AppendLine(indent + "    name = " + f.Name + "\n" + indent + "    amount = " + Initial(f) + "\n" + indent + "    maxAmount = " + f.Capacity);
                    sb.AppendLine(indent + "}");
                }
            }
            else
            {
                sb.AppendLine(indent + "MODULE" + (dropInConfig ? condition : "") + "\n" + indent + "{");
                string inner = indent + "    ";
                sb.AppendLine(inner + "name = " + module);
                if (module == "ModuleB9PartSwitch")
                {
                    string moduleId = imported != null && imported.GetValue("name") == module && !string.IsNullOrEmpty(imported.GetValue("moduleID")) ? imported.GetValue("moduleID") : "FSCFuel";
                    sb.AppendLine(inner + "moduleID = " + moduleId + "\n" + inner + "switcherDescription = Fuel type\n" + inner + "baseVolume = " + Fmt(tankVolumeLiters) + "\n" + inner + "switchInFlight = false");
                    foreach (var setup in setups)
                    {
                        sb.AppendLine(inner + "SUBTYPE\n" + inner + "{");
                        sb.AppendLine(inner + "    name = " + SetupId(setup.Name) + "\n" + inner + "    title = " + setup.Name + "\n" + inner + "    tankType = " + (setup.Fuels.Count == 0 ? "Structural" : prefix + "_" + SetupId(setup.Name)));
                        // A list switcher stores initial amounts per resource. The importer
                        // converts these to percentages; use the edited values on export.
                        // A subtype-wide percentage is valid only for a uniform mixture.
                        if (imported != null &&
                            (imported.GetValue("name") == "FSfuelSwitch" || imported.GetValue("name") == "InterstellarFuelSwitch") &&
                            setup.Fuels.Count > 0)
                        {
                            double fill = Parse(setup.Fuels[0].Fill);
                            if (setup.Fuels.All(f => Parse(f.Fill) == fill))
                                sb.AppendLine(inner + "    percentFilled = " + Fmt(fill));
                        }
                        EmitB9MassCost(sb, setup, inner + "    ");
                        sb.AppendLine(inner + "    defaultSubtypePriority = " + (setup == setups[0] ? "1" : "0"));
                        sb.AppendLine(inner + "}");
                    }
                }
                else
                {
                    sb.AppendLine(inner + (module == "FSfuelSwitch" ? "tankGuiNames" : "tankSwitchNames") + " = " + string.Join(";", setups.Select(x => x.Name).ToArray()));
                    sb.AppendLine(inner + "resourceNames = " + string.Join(";", setups.Select(x => string.Join(",", x.Fuels.Select(f => f.Name).ToArray())).ToArray()));
                    sb.AppendLine(inner + "resourceAmounts = " + string.Join(";", setups.Select(x => string.Join(",", x.Fuels.Select(f => f.Capacity).ToArray())).ToArray()));
                    sb.AppendLine(inner + "initialResourceAmounts = " + string.Join(";", setups.Select(x => string.Join(",", x.Fuels.Select(Initial).ToArray())).ToArray()));
                    EmitListMassCost(sb, module, inner);
                    bool sameList = imported != null && imported.GetValue("name") == module && !ignoreUnsupported;
                    if (sameList)
                    {
                        foreach (string field in new[] { "displayCurrentTankCost", "displayTankCost" })
                            foreach (string value in imported.GetValues(field)) sb.AppendLine(inner + field + " = " + value);
                        foreach (string field in new[] { "tankResourceMassDivider", "resourceMassDivider", "tankTechReq", "tankTechReqs" })
                        {
                            if (!imported.HasValue(field)) continue;
                            string[] values = Split(imported.GetValue(field), ';');
                            if (values.Length == 1) sb.AppendLine(inner + field + " = " + values[0]);
                            else if (values.Length == originalSetupCount)
                                sb.AppendLine(inner + field + " = " + string.Join(";", setups.Select(x => x.MetadataIndex >= 0 ? values[x.MetadataIndex] : "0").ToArray()));
                            else throw new Exception("Unsupported list length for " + field);
                        }
                    }
                    sb.AppendLine(inner + "availableInEditor = " + (sameList && imported.HasValue("availableInEditor") ? imported.GetValue("availableInEditor") : "true"));
                    sb.AppendLine(inner + "availableInFlight = " + (sameList && imported.HasValue("availableInFlight") ? imported.GetValue("availableInFlight") : "false"));
                }
                sb.AppendLine(indent + "}");
            }
            if (!dropInConfig) sb.AppendLine("}");
            sb.AppendLine();
        }
    }
}
