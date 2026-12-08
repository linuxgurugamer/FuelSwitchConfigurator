using KSP.UI.Screens;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ToolbarControl_NS;
using UnityEngine;
using RatioScanner = EngineRatioScanner.EngineRatioScanner;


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

    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public partial class EditorWindow : MonoBehaviour
    {
        // Components are created lazily per Unity editor instance. They share this editor's
        // live state, not a second copy of it; only EditorWindow receives Unity messages.
        EditorUi ui;
        EditorUi Ui { get { return ui ?? (ui = new EditorUi(this)); } }
        ConfigEmitter emitter;
        ConfigEmitter Emitter { get { return emitter ?? (emitter = new ConfigEmitter(this)); } }
        VolumeMath volume;
        VolumeMath Volume { get { return volume ?? (volume = new VolumeMath(this)); } }
        PresetManager presetManager;
        PresetManager Presets { get { return presetManager ?? (presetManager = new PresetManager(this)); } }

        void OnGUI() { Ui.OnGUI(); }

        class Fuel
        {
            public string Name, Capacity, Fill;
            public string CapacityEditText;
            public Fuel(string n, string c, string fill = "100")
            {
                Name = n;
                Capacity = c;
                Fill = fill;
            }
        }
        class Setup
        {
            public string Name = "Tank";
            public string ImportedDisplayName;
            public string MassAdjustment = "", CostAdjustment = "";
            public List<Fuel> Fuels = new List<Fuel>();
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
            public string PatchName, Fingerprint, ConfigPartName, OriginalConfigText, ImportProblem, VolumeProblem;
            public bool External, VerifiedCosmetic;
            public ConfigNode Imported;
            public string GeneratedPath, GeneratedOriginal;
            public string[] ReplacementProblems, RestrictedProblems, ConversionProblems, OriginalResources;
            public int SourceIndex, OriginalSetupCount;
            public double OriginalMass, OriginalCost, ModelVolume, TankVolume;
            public double Utilization = 0.8, ManualVolume, OriginalVolumeCap;
            public bool LockRatios;
        }
        readonly Stack<EditState> undo = new Stack<EditState>(), redo = new Stack<EditState>();
        bool historyRestored, defaultChanged, externalImport;
        string originalConfig = "", importPath = "";
        enum EditorPane { Part, Switchers, Preview, Comparison, Generate, Presets }
        EditorPane activePane = EditorPane.Part, requestedPane = EditorPane.Part;
        static readonly string[] PaneNames = { "Part", "Switchers", "Preview", "Comparison", "Generate", "Presets" };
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
            var state = new EditState
            {
                Setups = setups.Select(CloneSetup).ToList(),
                Tab = tab,
                Stock = stock,
                B9 = b9,
                FS = fs,
                IFS = ifs,
                DropIn = dropInConfig,
                Ignore = ignoreUnsupported,
                Replace = replaceExisting,
                DefaultChanged = defaultChanged,
                PatchName = patchName,
                GeneratedPath = loadedGeneratedPath,
                GeneratedOriginal = loadedGeneratedOriginal,
                External = externalImport,
                VerifiedCosmetic = verifiedCosmeticB9,
                Imported = imported,
                ConfigPartName = configPartName,
                OriginalConfigText = originalConfig,
                ImportProblem = importProblem,
                VolumeProblem = volumeProblem,
                ReplacementProblems = replacementProblems.ToArray(),
                RestrictedProblems = restrictedProblems.ToArray(),
                ConversionProblems = conversionProblems.ToArray(),
                OriginalResources = originalResources.ToArray(),
                SourceIndex = sourceIndex,
                OriginalSetupCount = originalSetupCount,
                OriginalMass = originalPartMass,
                OriginalCost = originalPartCost,
                ModelVolume = partVolumeLiters,
                TankVolume = tankVolumeLiters,
                Utilization = utilization,
                ManualVolume = manualVolume,
                OriginalVolumeCap = originalVolumeCap,
                LockRatios = lockRatios
            };
            var key = new StringBuilder();
            Action<string> add = v => { v = v ?? ""; key.Append(v.Length).Append(':').Append(v); };
            add(stock + ":" + b9 + ":" + fs + ":" + ifs + ":" + dropInConfig + ":" + ignoreUnsupported + ":" + replaceExisting + ":" + defaultChanged);
            add(Fmt(utilization));
            add(Fmt(manualVolume));
            add(Fmt(originalVolumeCap));
            add(lockRatios.ToString());
            add(patchName);
            add(loadedGeneratedPath);
            add(configPartName);
            add(externalImport.ToString());
            add(originalConfig);
            foreach (var x in setups)
            {
                add("setup");
                add(x.Name);
                add(x.OriginalIndex.ToString());
                add(x.MetadataIndex.ToString());
                add(x.MassAdjustment);
                add(x.CostAdjustment);
                foreach (var f in x.Fuels)
                {
                    add("fuel");
                    add(f.Name);
                    add(f.Capacity);
                    add(f.Fill);
                }
            }
            state.Fingerprint = key.ToString();
            return state;
        }
        void RestoreEdit(EditState state)
        {
            setups.Clear();
            setups.AddRange(state.Setups.Select(CloneSetup));
            tab = Math.Max(0, Math.Min(state.Tab, setups.Count - 1));
            stock = state.Stock; b9 = state.B9;
            fs = state.FS;
            ifs = state.IFS;
            dropInConfig = state.DropIn;
            ignoreUnsupported = state.Ignore;
            replaceExisting = state.Replace;
            defaultChanged = state.DefaultChanged;
            patchName = state.PatchName;
            loadedGeneratedPath = state.GeneratedPath;
            loadedGeneratedOriginal = state.GeneratedOriginal;
            externalImport = state.External;
            verifiedCosmeticB9 = state.VerifiedCosmetic;
            imported = state.Imported;
            configPartName = state.ConfigPartName;
            originalConfig = state.OriginalConfigText;
            importProblem = state.ImportProblem;
            volumeProblem = state.VolumeProblem;
            replacementProblems.Clear();
            replacementProblems.AddRange(state.ReplacementProblems);
            restrictedProblems.Clear();
            restrictedProblems.AddRange(state.RestrictedProblems);
            conversionProblems.Clear();
            conversionProblems.AddRange(state.ConversionProblems);
            originalResources.Clear();
            foreach (string resource in state.OriginalResources)
                originalResources.Add(resource);
            sourceIndex = state.SourceIndex;
            originalSetupCount = state.OriginalSetupCount;
            originalPartMass = state.OriginalMass;
            originalPartCost = state.OriginalCost;
            partVolumeLiters = state.ModelVolume;
            tankVolumeLiters = state.TankVolume;
            utilization = state.Utilization;
            manualVolume = state.ManualVolume;
            originalVolumeCap = state.OriginalVolumeCap;
            lockRatios = state.LockRatios;
            ResetVolumeInputs();
            pickingRatio = pickingResources = false;
            pickerSetup = ratioSetup = null;
            selectedRatio = null;
            GUI.FocusControl(null);
            historyRestored = true;
            preview = "";
            previewSections.Clear();
        }
        void MoveSetup(int destination)
        {
            if (RestrictedEdit || destination < 0 || destination >= setups.Count) return;
            var selected = setups[tab]; setups.RemoveAt(tab); setups.Insert(destination, selected); tab = destination;
            defaultChanged = true;
        }
        void DuplicateSetup()
        {
            var x = CloneSetup(setups[tab]);
            string stem = x.Name + " Copy";
            x.Name = stem;
            int i = 2;
            while (setups.Any(y => string.Equals(y.Name, x.Name, StringComparison.OrdinalIgnoreCase))) x.Name = stem + " " + i++;
            x.OriginalIndex = -1;
            setups.Insert(tab + 1, x);
            tab++;
        }
        readonly List<Setup> setups = new List<Setup>();
        ConfigNode imported;
        bool verifiedCosmeticB9;
        string importProblem = "";
        readonly List<string> replacementProblems = new List<string>();
        readonly List<string> restrictedProblems = new List<string>();
        Vector2 issueScroll;
        bool dropInConfig;
        bool ignoreUnsupported;
        double originalPartMass = double.NaN, originalPartCost = double.NaN;
        int originalSetupCount;
        bool HasListMassCost
        {
            get
            {
                return imported != null && imported.GetValue("name") != "ModuleB9PartSwitch" &&
                (imported.HasValue("tankMass") || imported.HasValue("tankCost") || imported.HasValue("basePartMass"));
            }
        }
        bool CanConvertListToB9
        {
            get
            {
                return HasListMassCost && b9 && !stock && !fs && !ifs &&
                restrictedProblems.Count == 0 && conversionProblems.Count == 0 && replacementProblems.Count == 0 && importProblem.Length == 0;
            }
        }
        bool RestrictedEdit
        {
            get
            {
                return !ignoreUnsupported && (restrictedProblems.Count > 0 || conversionProblems.Count > 0 || replacementProblems.Count > 0 || importProblem.Length > 0);
            }
        }
        bool RestrictedOutput
        {
            get
            {
                return imported != null && RestrictedEdit && !CanConvertListToB9;
            }
        }
        void RestrictEditing(string reason)
        {
            if (!restrictedProblems.Contains(reason)) restrictedProblems.Add(reason);
        }
        readonly List<string> conversionProblems = new List<string>();
        bool EditB9
        {
            get
            {
                return imported != null && imported.GetValue("name") == "ModuleB9PartSwitch" && b9;
            }
        }
        void RestrictConversion(string reason)
        {
            if (!conversionProblems.Contains(reason))
                conversionProblems.Add(reason);
        }
        void RestrictReplacement(string reason)
        {
            if (!replacementProblems.Contains(reason))
                replacementProblems.Add(reason);
        }
        readonly HashSet<string> originalResources = new HashSet<string>();
        int sourceIndex;
        string configPartName;
        string patchName = "";
        bool replaceExisting;
        Part part;
        bool visible, b9 = true, fs = true, ifs = true, choosing;
        int tab;
        bool consumeSelectionClick;
        int selectionReleaseFrame = -1;
        const string EditorLockId = "FuelSwitchConfigurator";
        double partVolumeLiters, tankVolumeLiters;
        string volumeProblem = "";
        const double DefaultUtilization = 0.8;
        double utilization = DefaultUtilization, manualVolume, originalVolumeCap;
        bool lockRatios;
        bool fillSliders, displayLiters;
        int copySourceIndex;
        bool? requestedFillSliders, requestedDisplayLiters;
        Setup pendingCopySource, pendingCopyTarget;
        const string FillSlidersPreferenceKey = "FuelSwitchConfigurator.FillSliders";
        const string DisplayLitersPreferenceKey = "FuelSwitchConfigurator.DisplayLiters";
        string utilizationText = "80", manualVolumeText = "", multiplierText = "1";

        void ResetVolumeInputs()
        {
            utilizationText = Fmt(utilization * 100);
            manualVolumeText = manualVolume > 0 ? Fmt(manualVolume) : "";
            multiplierText = "1";
        }

        void ResetVolumeOptions()
        {
            utilization = DefaultUtilization;
            manualVolume = originalVolumeCap = 0;
            lockRatios = false;
            ResetVolumeInputs();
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
        string error = "", preview = "";
        bool statusIsWarning;
        Rect rect = new Rect(150, 100, 720, 600);
        Vector2 scroll, setupScroll, previewScroll;
        internal const string ModId = "FuelSwitchConfigurator";
        private ToolbarControl toolbarControl;
        private const string SkinPreferenceKey = "FuelSwitchConfigurator.UseStockSkin";
        private bool useStockSkin;
        private bool drawWithStockSkin;

        void Start()
        {
            useStockSkin = PlayerPrefs.GetInt(SkinPreferenceKey, 1) != 0;
            fillSliders = PlayerPrefs.GetInt(FillSlidersPreferenceKey, 0) != 0;
            displayLiters = PlayerPrefs.GetInt(DisplayLitersPreferenceKey, 0) != 0;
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
            Presets.CancelPending();
            pendingOverwrite = null;
            overwriteDecision = 0;
            showOverwrite = false;
            ResetGeneratedBrowser();
            loadedGeneratedPath = loadedGeneratedOriginal = null;
            resetFocus = true;
            part = null;
            imported = null;
            externalImport = false;
            configPartName = null;
            patchName = originalConfig = importPath = "";
            setups.Clear();
            tab = 0;
            copySourceIndex = 0;
            pendingCopySource = pendingCopyTarget = null;
            originalResources.Clear();
            replacementProblems.Clear();
            restrictedProblems.Clear();
            conversionProblems.Clear();
            importProblem = volumeProblem = "";
            originalPartMass = originalPartCost = double.NaN;
            originalSetupCount = sourceIndex = 0;
            partVolumeLiters = tankVolumeLiters = 0;
            ResetVolumeOptions();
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
            undo.Clear();
            redo.Clear();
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
                (visible && (choosing || pickingResources || pickingRatio || generatedBrowser || openGeneratedBrowser || pendingOverwrite != null));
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
            if (visible && choosing && pendingOverwrite == null && !generatedBrowser && !openGeneratedBrowser && !pickingResources && !pickingRatio && Input.GetMouseButtonDown(0))
            {
                Vector2 p = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
                if (!rect.Contains(p) && Camera.main != null)
                {
                    RaycastHit hit;
                    if (Physics.Raycast(Camera.main.ScreenPointToRay(Input.mousePosition), out hit))
                    {
                        Part selected = hit.collider.GetComponentInParent<Part>();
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
            part = p;
            ResetVolumeOptions();
            loadedGeneratedPath = loadedGeneratedOriginal = null;
            undo.Clear(); redo.Clear();
            defaultChanged = externalImport = false;
            originalConfig = "";
            previewSections.Clear();
            choosing = false;
            pickingResources = false;
            pickingRatio = false;
            setups.Clear();
            tab = 0;
            preview = "";
            SetStatus("", false);
            configPartName = p.partInfo.name;
            imported = null;
            ignoreUnsupported = false;
            originalPartMass = p.partInfo.partPrefab != null ? p.partInfo.partPrefab.mass : p.mass;
            originalPartCost = p.partInfo.cost;
            originalSetupCount = 0;
            verifiedCosmeticB9 = false;
            replaceExisting = false;
            originalResources.Clear();
            importProblem = "";
            replacementProblems.Clear();
            restrictedProblems.Clear();
            issueScroll = Vector2.zero;
            conversionProblems.Clear();
            try
            {
                ImportExisting();
            }
            catch (Exception e)
            {
                importProblem = e.Message;
                setups.Clear();
            }
            if (setups.Count == 0)
            {
                var s = new Setup
                {
                    Name = "Original"
                };
                foreach (PartResource r in p.Resources)
                    s.Fuels.Add(new Fuel(r.resourceName, Fmt(r.maxAmount), Fmt(r.maxAmount > 0 ? 100 * r.amount / r.maxAmount : 0)));
                foreach (var f in s.Fuels)
                    originalResources.Add(f.Name);
                setups.Add(s);
            }
            patchName = DefaultPatchName(p);
            Volume.LoadResourceVolumes();
            Volume.CalculatePartVolume();
            // Imported capacities are authoritative for existing tank configurations.
            // A mesh estimate must not invalidate a configuration that already exists.
            if (imported != null)
            {
                foreach (Setup setup in setups) setup.OriginalCapacityLiters = Volume.UsedVolume(setup);
                tankVolumeLiters = Math.Max(tankVolumeLiters, setups.Max(x => x.OriginalCapacityLiters));
            }
            // Existing B9 capacities are authoritative at nominal (unadjusted) volume.
            if (imported != null && imported.GetValue("name") == "ModuleB9PartSwitch")
            {
                foreach (Setup setup in setups) setup.OriginalCapacityLiters = Volume.UsedVolume(setup);
                double nominalCapacity = setups.Max(x => x.OriginalCapacityLiters);
                if (nominalCapacity > 0) tankVolumeLiters = nominalCapacity;
                if (RestrictedEdit) stock = false;
            }
            if (RestrictedOutput)
            {
                stock = false;
                foreach (Setup setup in setups) setup.OriginalCapacityLiters = Volume.UsedVolume(setup);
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

        const int MaxGeneratedBytes = 16 * 1024 * 1024;
        bool generatedBrowser, openGeneratedBrowser, closeGeneratedBrowser;
        bool refreshGeneratedRequested, deleteGeneratedRequested, generatedHasSnapshot;
        bool browseExports, requestedBrowseExports, generatedEditing;
        string pendingPreviewFile;
        Rect generatedRect = new Rect(220, 130, 850, 620);
        Vector2 generatedListScroll, generatedTextScroll;
        string[] generatedFiles = new string[0];
        string generatedSelected,
            generatedLoaded,
            generatedOriginal,
            generatedText = "",
            generatedInitialText = "";
        string generatedMessage = "", pendingVisualLoad, pendingDelete;
        bool generatedWarning;
        string loadedGeneratedPath, loadedGeneratedOriginal;
        bool GeneratedDirty
        {
            get
            {
                return generatedLoaded != null && generatedText != generatedInitialText;
            }
        }

        void BrowserStatus(string message, bool warning = false)
        {
            generatedMessage = message;
            generatedWarning = warning;
            if (warning) Debug.LogWarning("[FuelSwitchConfigurator] " + message);
        }
        void ResetGeneratedBrowser()
        {
            generatedBrowser = openGeneratedBrowser = closeGeneratedBrowser = false;
            refreshGeneratedRequested = deleteGeneratedRequested = generatedHasSnapshot = false;
            generatedSelected = generatedLoaded = generatedOriginal = pendingVisualLoad = pendingDelete = null;
            generatedText = generatedInitialText = generatedMessage = "";
            generatedFiles = new string[0];
            generatedWarning = false;
            browseExports = requestedBrowseExports = generatedEditing = false;
            pendingPreviewFile = null;
            generatedListScroll = generatedTextScroll = Vector2.zero;
        }
        void RefreshGeneratedFiles()
        {
            try
            {
                string dir = BrowserDirectory();
                generatedFiles = Directory.Exists(dir)
                    ? Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly)
                        .Where(p => string.Equals(Path.GetExtension(p), ".cfg", StringComparison.OrdinalIgnoreCase))
                        .Select(p => Path.GetFullPath(p)).OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase).ToArray()
                    : new string[0];
                if (!generatedFiles.Contains(generatedSelected)) generatedSelected = null;
                ClearBrowserPreview();
                pendingDelete = null;
                BrowserStatus(generatedFiles.Length + " configuration file(s).");
                if (generatedSelected != null) PreviewGeneratedFile();
            }
            catch (Exception e)
            {
                generatedFiles = new string[0];
                generatedSelected = null;
                ClearBrowserPreview();
                BrowserStatus("Cannot list configurations: " + e.Message, true);
            }
        }
        string SafeGeneratedFile(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new IOException("Select a configuration first.");
            string dir = Path.GetFullPath(GeneratedDirectory()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string exports = Path.GetFullPath(ExportsDirectory()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string full = Path.GetFullPath(path);
            string parent = Path.GetDirectoryName(full);
            if ((!string.Equals(parent, dir, StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(parent, exports, StringComparison.OrdinalIgnoreCase)) ||
                !string.Equals(Path.GetExtension(full), ".cfg", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Only CFG files directly in Generated or FuelSwitchConfiguratorExports may be edited or deleted.");
            if (!File.Exists(full)) throw new IOException("Configuration no longer exists. Refresh the list.");
            if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked configuration files are not supported.");
            return full;
        }
        string ReadGeneratedFile(string path)
        {
            string full = SafeGeneratedFile(path);
            if (new FileInfo(full).Length > MaxGeneratedBytes) throw new IOException("Configuration exceeds the 16 MB editor limit.");
            return File.ReadAllText(full);
        }
        void ClearBrowserPreview()
        {
            generatedLoaded = generatedOriginal = null;
            generatedText = generatedInitialText = "";
            generatedHasSnapshot = generatedEditing = false;
            generatedTextScroll = Vector2.zero;
        }
        void PreviewGeneratedFile()
        {
            ClearBrowserPreview();
            LoadGeneratedText();
        }
        void LoadGeneratedText()
        {
            try
            {
                string full = SafeGeneratedFile(generatedSelected);
                string text = ReadGeneratedFile(full), state;
                string payload = SnapshotSerializer.SavedPayload(text, out state);
                generatedLoaded = full;
                generatedOriginal = text;
                generatedText = generatedInitialText = payload;
                generatedHasSnapshot = state != null && !browseExports;
                generatedTextScroll = Vector2.zero;
                pendingDelete = null;
                BrowserStatus(browseExports ? "Drop-in configuration preview." : state == null ? "Preview ready. Legacy patches have no visual editor snapshot." : "Preview ready. Load for editing or open the fuel setup editor.");
            }
            catch (Exception e) { ClearBrowserPreview(); BrowserStatus("Load failed: " + e.Message, true); }
        }
        void ReplaceGeneratedFile(string path, string expected, string contents)
        {
            string full = SafeGeneratedFile(path);
            if (ReadGeneratedFile(full) != expected) throw new IOException("File changed on disk. Reload it before saving.");
            // Write beside the original, then replace it atomically. Never delete
            // the old CFG if writing the replacement fails.
            string temp = Path.Combine(Path.GetDirectoryName(full), ".fsc-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                if (Encoding.UTF8.GetByteCount(contents) > MaxGeneratedBytes) throw new IOException("Configuration exceeds the 16 MB editor limit.");
                File.WriteAllText(temp, contents, new UTF8Encoding(false));
                if (ReadGeneratedFile(full) != expected) throw new IOException("File changed on disk. Reload it before saving.");
                File.Replace(temp, full, null);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        Action pendingOverwrite;
        string overwritePath;
        int overwriteDecision;
        bool showOverwrite;
        Rect overwriteRect;

        void RequestOverwrite(string path, Action write)
        {
            overwritePath = Path.GetFullPath(path);
            pendingOverwrite = write;
            overwriteDecision = 0;
            overwriteRect = new Rect((Screen.width - 500) / 2f, (Screen.height - 160) / 2f, 500, 160);
            RefreshEditorLock();
        }

        void ProcessOverwrite()
        {
            if (pendingOverwrite != null && overwriteDecision != 0)
            {
                Action write = pendingOverwrite;
                bool confirmed = overwriteDecision == 1;
                pendingOverwrite = null;
                overwriteDecision = 0;
                if (confirmed)
                {
                    try { write(); }
                    catch (Exception e)
                    {
                        if (generatedBrowser) BrowserStatus("Save failed: " + e.Message, true);
                        else SetStatus("Save failed: " + e.Message, true);
                        Debug.LogWarning("[FuelSwitchConfigurator] " + e);
                    }
                }
                else if (generatedBrowser) BrowserStatus("Overwrite cancelled; file unchanged.");
                else SetStatus("Overwrite cancelled; file unchanged.", false);
                GUI.FocusControl(null);
                consumeSelectionClick = true;
                selectionReleaseFrame = -1;
            }
            showOverwrite = pendingOverwrite != null;
        }

        void SaveNewOrConfirm(string path, string contents, Action completed)
        {
            if (File.Exists(path))
            {
                string expected = ReadGeneratedFile(path);
                RequestOverwrite(path, () =>
                {
                    ReplaceGeneratedFile(path, expected, contents);
                    completed();
                });
            }
            else
            {
                // CreateNew refuses to overwrite a file created after the existence check.
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    writer.Write(contents);
                completed();
            }
        }

        void SaveGeneratedText()
        {
            try
            {
                if (!GeneratedDirty) return;
                if (string.IsNullOrWhiteSpace(generatedText)) throw new IOException("The configuration is empty. Use Delete to remove it.");
                string path = generatedLoaded, expected = generatedOriginal, contents = generatedText;
                RequestOverwrite(path, () =>
                {
                    ReplaceGeneratedFile(path, expected, contents);
                    generatedOriginal = generatedInitialText = contents;
                    generatedHasSnapshot = false;
                    BrowserStatus(browseExports ? "Saved drop-in CFG text. Integrate it manually into the part configuration." : "Saved CFG text. Visual editor snapshot removed; restart KSP to apply changes.");
                });
            }
            catch (Exception e) { BrowserStatus("Save failed: " + e.Message, true); }
        }
        void DeleteGeneratedFile()
        {
            try
            {
                string full = SafeGeneratedFile(pendingDelete);
                if (full != generatedSelected) throw new IOException("Selection changed. Confirm deletion again.");
                if (full == generatedLoaded && ReadGeneratedFile(full) != generatedOriginal)
                    throw new IOException("File changed on disk. Reload it before deleting.");
                File.Delete(full);
                if (full == generatedLoaded)
                {
                    generatedLoaded = generatedOriginal = null;
                    generatedHasSnapshot = false;
                    generatedText = generatedInitialText = "";
                }
                RefreshGeneratedFiles();
                BrowserStatus("Deleted " + Path.GetFileName(full) + (browseExports ? "." : ". Restart KSP to remove its effects."));
            }
            catch (Exception e) { BrowserStatus("Delete failed: " + e.Message, true); }
            finally { pendingDelete = null; }
        }
        void OpenGeneratedInEditor(string path)
        {
            EditState old = CaptureEdit();
            Part previousPart = part;
            string oldPreview = preview;
            var oldVolumes = Volume.CaptureResourceVolumes();
            var oldSections = new Dictionary<int, string>(previewSections);
            try
            {
                string full = SafeGeneratedFile(path), text = ReadGeneratedFile(full), encoded;
                string payload = SnapshotSerializer.SavedPayload(text, out encoded);
                if (encoded == null || text != generatedOriginal) throw new IOException("Snapshot missing or file changed. Reload it for text editing.");
                EditState state = SnapshotSerializer.DecodeSnapshot(encoded);
                state.GeneratedPath = full;
                state.GeneratedOriginal = text;
                state.PatchName = Path.GetFileNameWithoutExtension(full);
                part = null;
                RestoreEdit(state);
                Volume.LoadResourceVolumes();
                Validate(false);
                // Reject stale or incompatible metadata instead of silently
                // regenerating a different patch from it.
                string regenerated = Emitter.Generate();
                if (regenerated.Replace("\r\n", "\n") != payload.Replace("\r\n", "\n"))
                    throw new IOException("Snapshot does not reproduce this patch. Use text editing instead.");
                preview = regenerated;
                choosing = false;
                undo.Clear();
                redo.Clear();
                activePane = requestedPane = EditorPane.Switchers;
                ResetGeneratedBrowser();
                historyRestored = true;
                consumeSelectionClick = true;
                selectionReleaseFrame = -1;
                SetStatus("Loaded saved configuration. Review changes before saving; restart KSP to apply them.", false);
            }
            catch (Exception e)
            {
                part = previousPart;
                RestoreEdit(old);
                preview = oldPreview;
                Volume.RestoreResourceVolumes(oldVolumes);
                foreach (var entry in oldSections) previewSections[entry.Key] = entry.Value;
                BrowserStatus("Visual load failed: " + e.Message, true);
            }
        }
        void ProcessGeneratedBrowser()
        {
            if (openGeneratedBrowser)
            {
                openGeneratedBrowser = false;
                generatedBrowser = true;
                choosing = false;
                RefreshGeneratedFiles();
                GUI.FocusControl(null);
            }
            if (browseExports != requestedBrowseExports && !GeneratedDirty)
            {
                browseExports = requestedBrowseExports;
                generatedSelected = pendingPreviewFile = pendingDelete = null;
                generatedListScroll = Vector2.zero;
                ClearBrowserPreview();
                RefreshGeneratedFiles();
                GUI.FocusControl(null);
            }
            if (pendingPreviewFile != null)
            {
                string path = pendingPreviewFile;
                pendingPreviewFile = null;
                if (!GeneratedDirty && generatedFiles.Contains(path))
                {
                    generatedSelected = path;
                    pendingDelete = null;
                    PreviewGeneratedFile();
                    GUI.FocusControl(null);
                }
            }
            if (refreshGeneratedRequested)
            {
                refreshGeneratedRequested = false;
                RefreshGeneratedFiles();
            }
            if (deleteGeneratedRequested)
            {
                deleteGeneratedRequested = false;
                if (!GeneratedDirty && pendingDelete != null) DeleteGeneratedFile();
            }
            if (pendingVisualLoad != null)
            {
                string path = pendingVisualLoad;
                pendingVisualLoad = null;
                OpenGeneratedInEditor(path);
            }
            if (closeGeneratedBrowser)
            {
                ResetGeneratedBrowser();
                GUI.FocusControl(null);
                consumeSelectionClick = true;
                selectionReleaseFrame = -1;
            }
        }

        string GeneratedDirectory()
        {
            return Path.Combine(KSPUtil.ApplicationRootPath, "GameData/FuelSwitchConfigurator/Generated");
        }

        string ExportsDirectory()
        {
            return Path.Combine(KSPUtil.ApplicationRootPath, "FuelSwitchConfiguratorExports");
        }
        string BrowserDirectory()
        {
            return browseExports ? ExportsDirectory() : GeneratedDirectory();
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
            return n == "ModuleB9PartSwitch" || n == "FSfuelSwitch" || n == "InterstellarFuelSwitch";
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

        static double Number(ConfigNode n, string key, double fallback)
        {
            string v = n.GetValue(key);
            if (v == null)
                return fallback;
            double d;
            if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) || double.IsNaN(d) || double.IsInfinity(d)) throw new Exception("Invalid " + key + ": " + v);
            return d;
        }
        static bool NonZero(ConfigNode n, string key)
        {
            return Number(n, key, 0) != 0;
        }
        static string[] Split(string s, char c)
        {
            return (s ?? "").Split(c).Select(x => x.Trim()).ToArray();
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
            originalConfig = ConfigEmitter.OriginalFuelConfig(parts[0], candidates, tankDefs);
            verifiedCosmeticB9 = root != null &&
                modules.Any(m => m.GetValue("name") == "ModuleB9PartSwitch") &&
                !candidates.Any(m => m.GetValue("name") == "ModuleB9PartSwitch");
            if (modules.Any(m => m.GetValue("name") == "ModuleB9PartSwitch" && m.GetValue("moduleID") == "FSCFuel" && !candidates.Contains(m)))
                RestrictReplacement("Existing non-resource B9 module uses reserved FSCFuel moduleID.");
            if (candidates.Length == 0)
                return;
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
            if (name == "ModuleB9PartSwitch")
            {
                if (string.Equals(imported.GetValue("switchInFlight"), "true", StringComparison.OrdinalIgnoreCase)) RestrictConversion("In-flight B9 switching requires manual conversion.");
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
                foreach (var t in imported.GetNodes("SUBTYPE"))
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
                        string tank = t.GetValue("tankType") ?? "Structural";
                        var defs = tankDefs.Where(x => x.GetValue("name") == tank).ToArray();
                        var setup = new Setup
                        {
                            Name = ImportLabel(t.GetValue("title") ?? t.GetValue("name"), "Tank"),
                            OriginalSubtype = t,
                            OriginalIndex = index,
                            MetadataIndex = index,
                            B9Volume = Number(imported, "baseVolume", 0) * Number(t, "volumeMultiplier", 1) + Number(t, "volumeAdded", 0)
                        };
                        if (tank != "Structural")
                        {
                            if (defs.Length != 1) throw new Exception("Missing or ambiguous B9 tank type: " + tank);
                            var d = defs[0];
                            setup.OriginalTank = d;
                            foreach (ConfigNode.Value value in d.values)
                                if (!new[] { "name", "tankMass", "tankCost" }.Contains(value.name))
                                    RestrictEditing("B9 tank " + tank + ": unsupported setting " + value.name);
                            foreach (ConfigNode child in d.nodes)
                                if (child.name != "RESOURCE") RestrictEditing("B9 tank " + tank + ": unsupported node " + child.name);
                            // Tank-type mass/cost coefficients are converted at nominal B9 volume.
                            double volume = setup.B9Volume;
                            if (!(volume > 0)) throw new Exception("B9 tank has no positive base volume.");
                            foreach (var r in d.GetNodes("RESOURCE"))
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
                var names = Split(imported.GetValue("resourceNames"), ';');
                var amounts = Split(imported.GetValue("resourceAmounts"), ';');
                var initial = imported.HasValue("initialResourceAmounts") ? Split(imported.GetValue("initialResourceAmounts"), ';') : null;
                if (initial != null && initial.Length != names.Length) RestrictReplacement(name + ": initial resource configuration counts do not match.");
                var labels = Split(imported.GetValue("tankSwitchNames") ?? imported.GetValue("tankGuiNames"), ';');
                if (names.Length != amounts.Length) RestrictReplacement(name + ": resource configuration counts do not match.");
                foreach (string key in new[]
                {
                    "tankResourceMassDivider","resourceMassDivider","tankTechReq","tankTechReqs"
                }) if (imported.HasValue(key) && Split(imported.GetValue(key), ';').Any(v => v != "0" && v != "0.0" && v != "")) RestrictEditing(name + ": unsupported fuel switch setting: " + key);
                for (int i = 0; i < names.Length; i++)
                {
                    try
                    {
                        var setup = new Setup
                        {
                            Name = ImportLabel(labels.Length == names.Length ? labels[i] : null, string.Join(" + ", Split(names[i], ','))),
                            OriginalIndex = i,
                            MetadataIndex = i
                        };
                        if (i >= amounts.Length || (initial != null && i >= initial.Length))
                            throw new Exception("Missing capacity or initial amount list.");
                        var rs = Split(names[i], ',');
                        var vs = Split(amounts[i], ',');
                        if (rs.Length != vs.Length) throw new Exception("Resource and capacity counts do not match.");
                        for (int j = 0; j < rs.Length; j++)
                        {
                            if (rs[j] == "Structural" || rs[j] == "" && vs[j] == "0")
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
        void SetStatus(string message, bool warning)
        {
            error = message;
            statusIsWarning = warning;
        }

        bool HasConfiguration { get { return part != null || externalImport || loadedGeneratedPath != null; } }

        void CopySetupResources(Setup source, Setup target)
        {
            try
            {
                if (source == target) return;
                // Restricted imports may change values, never the resource identities/order.
                if (RestrictedEdit && !target.Fuels.Select(f => f.Name).SequenceEqual(source.Fuels.Select(f => f.Name)))
                    throw new Exception("Restricted editing requires identical resource names and order.");
                var proposed = new Setup();
                foreach (var fuel in source.Fuels)
                {
                    double capacity = Parse(fuel.Capacity), fill = Parse(fuel.Fill);
                    if (capacity <= 0 || fill < 0 || fill > 100 || PartResourceLibrary.Instance.GetDefinition(fuel.Name) == null)
                        throw new Exception("Invalid source resource: " + fuel.Name);
                    proposed.Fuels.Add(new Fuel(fuel.Name, fuel.Capacity, fuel.Fill));
                }
                double limit = Volume.SetupLimit(target);
                if (proposed.Fuels.Count > 0 && (!(limit > 0) || Volume.UsedVolume(proposed) > limit + Math.Max(1e-9, limit * 1e-10)))
                    throw new Exception("Source resources exceed the destination tank capacity.");
                // Commit atomically; retain the target's name, mass/cost, original tank and subtype metadata.
                target.Fuels = proposed.Fuels;
                GUI.FocusControl(null);
                SetStatus("Resources copied from " + source.Name + ".", false);
            }
            catch (Exception e) { SetStatus(e.Message, true); }
        }

        // Presets are portable resource ratios, not snapshots of part-specific switcher metadata.
        [Serializable] class PresetFuel { public string name; public double weight, fill; }
        [Serializable] class PresetSetup { public string name; public PresetFuel[] fuels; }
        [Serializable] class FuelPreset { public string name, category; public bool group; public PresetSetup[] setups; }
        [Serializable] class PresetDocument { public int version; public FuelPreset[] presets; }
        static bool PositiveFinite(double x) { return x > 0 && !double.IsInfinity(x) && !double.IsNaN(x); }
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
                    Volume.LoadResourceVolumes();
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
                        x.OriginalCapacityLiters = Volume.UsedVolume(x);
                    }
                    originalSetupCount = setups.Count; LoadMassCost();
                    if (replacementProblems.Count > 0) throw new Exception(string.Join("; ", replacementProblems.ToArray()));
                    originalResources.Clear(); foreach (var f in setups.SelectMany(x => x.Fuels)) originalResources.Add(f.Name);
                    ResetVolumeOptions();
                    tankVolumeLiters = setups.Max(x => x.OriginalCapacityLiters); partVolumeLiters = 0;
                    volumeProblem = "External import: capacity inferred from the largest supplied setup (no model measurement).";
                    originalConfig = ConfigEmitter.OriginalFuelConfig(definition, candidates, tanks);
                    loadedGeneratedPath = loadedGeneratedOriginal = null;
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
        void ApplyTankRatio()
        {
            if (RestrictedEdit || selectedRatio == null || !setups.Contains(ratioSetup) || !(Volume.SetupLimit(ratioSetup) > 0)) return;
            try
            {
                // Replace the entire resource list, regardless of previous allocation.
                ratioSetup.Fuels = Volume.BuildRatioResources(selectedRatio, ratioSetup);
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

        static double Parse(string value)
        {
            double result;
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) ||
                double.IsNaN(result) || double.IsInfinity(result)) throw new Exception("Invalid number: " + value);
            return result;
        }

        static string Fmt(double v)
        {
            return v.ToString("G17", CultureInfo.InvariantCulture);
        }
        static bool Safe(string s)
        {
            return !string.IsNullOrEmpty(s) && s.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.');
        }
        static bool SafeSetupName(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && name.All(c => char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-' || c == '.' || c == '/');
        }

        void Validate(bool save)
        {
            if (externalImport && !dropInConfig) throw new Exception("External imports are drop-in only; select the installed part again to generate a replacement patch.");
            if (importProblem != "") throw new Exception(importProblem);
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
            if (save && !dropInConfig && imported != null && !replaceExisting) throw new Exception("Confirm replacement of the imported fuel switcher.");
            if (!externalImport && part != null && part.Modules.Cast<PartModule>().Any(m => m.moduleName == "ModuleFuelTanks")) throw new Exception("Modular Fuel Tanks is not supported.");
            if (!externalImport && part != null && imported == null && part.Modules.Cast<PartModule>().Any(m => IsSwitcher(m.moduleName) && !(verifiedCosmeticB9 && m.moduleName == "ModuleB9PartSwitch"))) throw new Exception("Existing switcher could not be safely imported.");
            if (stock && !b9 && !fs && !ifs && (HasAdjustment(true) || HasAdjustment(false))) throw new Exception("Stock-only output cannot represent switcher mass/cost adjustments. Clear adjustments or select a switcher.");
            if (!stock && !b9 && !fs && !ifs) throw new Exception("Select at least one output format.");
            if ((!externalImport && loadedGeneratedPath == null && (part == null || !Safe(part.partInfo.name))) || !Safe(configPartName)) throw new Exception("Unsupported part name.");
            if (setups.Count == 0) throw new Exception("Add at least one setup.");
            if (!(Volume.EffectiveTankVolume > 0)) throw new Exception("Cannot determine available part volume: " + volumeProblem);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in setups)
            {
                s.Name = s.Name.Trim();
                if (!string.IsNullOrWhiteSpace(s.MassAdjustment)) Parse(s.MassAdjustment);
                if (!string.IsNullOrWhiteSpace(s.CostAdjustment)) Parse(s.CostAdjustment);
                if (!SafeSetupName(s.Name) || !names.Add(s.Name))
                    throw new Exception("Setup names must be nonempty and unique; use letters, numbers, spaces, underscores, hyphens or periods.");
                if (s.Fuels.Count == 0 && (fs || ifs)) throw new Exception("Empty configurations currently supported only by B9.");
                if (Volume.UsedVolume(s) > Volume.SetupLimit(s) + Math.Max(1e-9, Volume.SetupLimit(s) * 1e-10))
                    throw new Exception("Setup " + s.Name + " exceeds available tank volume.");
                var resources = new HashSet<string>();
                foreach (var f in s.Fuels)
                {
                    double v;
                    if (!Safe(f.Name) || PartResourceLibrary.Instance.GetDefinition(f.Name) == null || !resources.Add(f.Name)) throw new Exception("Unknown or repeated resource: " + f.Name);
                    if (!double.TryParse(f.Capacity, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || double.IsNaN(v) || double.IsInfinity(v) || v <= 0) throw new Exception("Invalid capacity: " + f.Capacity);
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
                preview = Emitter.Generate();
                generatedThisEvent = true;
                if (string.IsNullOrWhiteSpace(preview)) throw new Exception("No patch was generated. Check the selected output formats.");
                SetStatus("Preview generated.", false);
                if (save)
                {
                    string dir = dropInConfig ? ExportsDirectory() : GeneratedDirectory();
                    Directory.CreateDirectory(dir);
                    string path = Path.Combine(dir, PatchFileName());
                    if (dropInConfig)
                    {
                        SaveNewOrConfirm(path, preview, () => SetStatus("Saved drop-in config: " + path, false));
                        return;
                    }
                    if (loadedGeneratedPath != null)
                    {
                        if (!string.Equals(Path.GetFullPath(path), loadedGeneratedPath, StringComparison.OrdinalIgnoreCase))
                            throw new IOException("A loaded patch must be saved under its original filename.");
                        string contents = SnapshotSerializer.BuildSavedPatch(preview, CaptureEdit());
                        RequestOverwrite(path, () =>
                        {
                            ReplaceGeneratedFile(loadedGeneratedPath, loadedGeneratedOriginal, contents);
                            loadedGeneratedOriginal = contents;
                            foreach (EditState state in undo.Concat(redo))
                                if (state.GeneratedPath == loadedGeneratedPath) state.GeneratedOriginal = contents;
                            SetStatus("Saved: " + path + ". Restart KSP to apply changes.", false);
                        });
                        return;
                    }
                    if (File.Exists(path) && !File.ReadLines(path).Any(line => line.TrimStart().StartsWith("@PART[" + configPartName + "]:", StringComparison.Ordinal)))
                        throw new Exception("Patch filename is already used by another configuration.");
                    if (Directory.EnumerateFiles(dir, "*.cfg").Any(file =>
                        !string.Equals(file, path, StringComparison.OrdinalIgnoreCase) &&
                        File.ReadLines(file).Any(line => line.TrimStart().StartsWith("@PART[" + configPartName + "]:", StringComparison.Ordinal))))
                        throw new Exception("A patch for this part already exists under another name. Move or remove it before saving.");
                    SaveNewOrConfirm(path, SnapshotSerializer.BuildSavedPatch(preview, CaptureEdit()), () => SetStatus("Saved: " + path, false));
                }
            }
            catch (Exception e)
            {
                if (!save) preview = "";
                SetStatus((save ? "Save failed: " : "Preview failed: ") + e.Message, true);
                Debug.LogWarning("[FuelSwitchConfigurator] " + error + "\n" + e);
            }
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
    }
}
