using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using ClickThroughFix;
using RatioScanner = EngineRatioScanner.EngineRatioScanner;

namespace FuelSwitchConfigurator
{
    public partial class EditorWindow
    {
        // IMGUI rendering and input handling. The host owns the Unity lifecycle and session state.
        sealed class EditorUi
        {
            readonly EditorWindow editor;
            public EditorUi(EditorWindow editor) { this.editor = editor; }

            string DisplayCapacity(Fuel fuel, double units)
            {
                return (units * (editor.displayLiters ? editor.Volume.ResourceVolume(fuel.Name) : 1.0)).ToString("F1", CultureInfo.InvariantCulture);
            }

            void EditCapacity(Setup setup, Fuel fuel)
            {
                string controlName = "FSC_Capacity_" + fuel.Name;
                bool focused = GUI.GetNameOfFocusedControl() == controlName;
                if (!focused || fuel.CapacityEditText == null)
                    fuel.CapacityEditText = DisplayCapacity(fuel, Parse(fuel.Capacity));
                GUI.SetNextControlName(controlName);
                string next = GUILayout.TextField(fuel.CapacityEditText, GUILayout.Width(110));
                if (next == fuel.CapacityEditText) return;
                fuel.CapacityEditText = next;
                double units;
                if (!double.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out units) ||
                    double.IsNaN(units) || double.IsInfinity(units) || units < 0) return;
                // Convert only at the UI boundary; the model and generators always use resource units.
                if (editor.displayLiters) units /= editor.Volume.ResourceVolume(fuel.Name);
                if (double.IsInfinity(units) || double.IsNaN(units)) return;
                if (editor.lockRatios && setup.Fuels.Count > 1)
                {
                    double previous = Parse(fuel.Capacity);
                    if (units <= 0 || previous <= 0) { editor.SetStatus("Locked capacities must be positive; unlock ratios to edit a zero capacity.", true); return; }
                    if (editor.Volume.ScaleCapacities(setup, units / previous, true))
                        fuel.CapacityEditText = Math.Abs(Parse(fuel.Capacity) - units) <= Math.Max(1e-10, units * 1e-10) ? next : DisplayCapacity(fuel, Parse(fuel.Capacity));
                    return;
                }
                double max = editor.Volume.MaxUnits(setup, fuel);
                fuel.Capacity = Fmt(Math.Min(units, max));
                if (units > max)
                {
                    fuel.CapacityEditText = DisplayCapacity(fuel, max);
                    editor.SetStatus("Capacity limited to remaining tank space.", true);
                }
            }

            void DrawVolumeOptions(Setup setup)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Volume utilization (%)");
                editor.utilizationText = GUILayout.TextField(editor.utilizationText, GUILayout.Width(65));
                if (GUILayout.Button("Apply", GUILayout.Width(65)))
                {
                    try
                    {
                        double percent = Parse(editor.utilizationText);
                        if (!(percent > 0) || percent > 100) throw new Exception("Utilization must be greater than 0 and at most 100%.");
                        editor.utilization = percent / 100;
                        editor.SetStatus("Volume utilization updated.", false);
                    }
                    catch (Exception e) 
                    { 
                        editor.SetStatus(e.Message, true); 
                    }
                }
                GUILayout.FlexibleSpace();
                GUILayout.Label("Manual limit (L)");
                editor.manualVolumeText = GUILayout.TextField(editor.manualVolumeText, GUILayout.Width(95));
                if (GUILayout.Button("Apply", GUILayout.Width(65)))
                {
                    try
                    {
                        double value = Parse(editor.manualVolumeText);
                        if (!(value > 0)) throw new Exception("Manual tank volume must be positive.");
                        editor.manualVolume = value;
                        editor.SetStatus("Manual tank limit applied to all setups.", false);
                    }
                    catch (Exception e) 
                    { 
                        editor.SetStatus(e.Message, true); 
                    }
                }
                if (GUILayout.Button("Auto", GUILayout.Width(55))) 
                {
                    editor.manualVolume = 0; 
                    editor.manualVolumeText = ""; 
                }
                GUILayout.EndHorizontal();
                GUILayout.Label(editor.manualVolume > 0 ? "Manual tank limit active (all setups)." :
                    editor.imported != null || editor.partVolumeLiters <= 0 ? "Original/imported capacity retained; utilization applies only to estimated volumes." :
                    "Automatic limit uses mesh utilization and original capacity cap, if available.");
                GUILayout.BeginHorizontal();
                editor.lockRatios = GUILayout.Toggle(editor.lockRatios, "Lock resource ratios");
                if (GUILayout.Button("Fill available volume"))
                {
                    double used = editor.Volume.UsedVolume(setup);
                    if (used > 0) editor.Volume.ScaleCapacities(setup, editor.Volume.SetupLimit(setup) / used, true);
                    else editor.SetStatus("Add positive resource capacities before scaling.", true);
                }
                GUILayout.Label("Multiplier"); 
                editor.multiplierText = GUILayout.TextField(editor.multiplierText, GUILayout.Width(65));
                if (GUILayout.Button("Multiply"))
                {
                    try { editor.Volume.ScaleCapacities(setup, Parse(editor.multiplierText), false); }
                    catch (Exception e) 
                    { 
                        editor.SetStatus(e.Message, true);
                    }
                }
                GUILayout.EndHorizontal();
            }

            void DrawMassSummary(Setup setup)
            {
                double resourceMass = 0, resourceCost = 0;
                bool massKnown = true, costKnown = true;
                foreach (Fuel fuel in setup.Fuels)
                {
                    double amount;
                    if (!double.TryParse(fuel.Fill, NumberStyles.Float, CultureInfo.InvariantCulture, out amount) ||
                        double.IsNaN(amount) || double.IsInfinity(amount) || amount < 0 || amount > 100)
                    { 
                        massKnown = costKnown = false;
                        break; 
                    }
                    double capacity;
                    if (!double.TryParse(fuel.Capacity, NumberStyles.Float, CultureInfo.InvariantCulture, out capacity) ||
                        !PositiveFinite(capacity))
                    { 
                        massKnown = costKnown = false; 
                        break;
                    }
                    amount = capacity * (amount / 100);
                    var definition = PartResourceLibrary.Instance.GetDefinition(fuel.Name);
                    if (definition == null) 
                    { 
                        massKnown = costKnown = false; 
                        continue; 
                    }
                    resourceMass += amount * definition.density;
                    resourceCost += amount * definition.unitCost;
                }
                double dry = double.NaN;
                string dryProblem = null;
                try
                {
                    dry = editor.stock && !editor.b9 && !editor.fs && !editor.ifs ? editor.originalPartMass : editor.ListAdjustment(setup, true);
                    if (double.IsNaN(dry) || double.IsInfinity(dry))
                        dryProblem = "Original part mass is unavailable or the calculated dry mass is not finite.";
                }
                catch (Exception e) { dryProblem = e.Message; }
                string dryText = double.IsNaN(dry) || double.IsInfinity(dry) ? "N/A" : dry.ToString("N3", CultureInfo.InvariantCulture) + " t";
                string wetText = !massKnown || double.IsNaN(dry) || double.IsInfinity(dry) ? "N/A" : (dry + resourceMass).ToString("N3", CultureInfo.InvariantCulture) + " t";
                GUILayout.Label("Nominal dry mass: " + dryText + " | Wet mass (current fill): " + wetText +
                    " | Resource cost: " + (costKnown ? resourceCost.ToString("N2", CultureInfo.InvariantCulture) : "N/A"));
                if (dryProblem != null) DrawWarning("Dry and wet mass unavailable: " + dryProblem);
            }

            void DrawOverwrite(int id)
            {
                GUILayout.Label("This configuration already exists:");
                GUILayout.Label(editor.overwritePath, new GUIStyle(GUI.skin.label) { wordWrap = true });
                GUILayout.Label("Overwrite the existing file?");
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Overwrite")) editor.overwriteDecision = 1;
                if (GUILayout.Button("Cancel")) editor.overwriteDecision = -1;
                GUILayout.EndHorizontal();
                GUI.DragWindow();
            }

            void DrawGeneratedBrowser(int id)
            {
                bool enabled = GUI.enabled;
                GUILayout.BeginHorizontal();
                GUI.enabled = enabled && !editor.GeneratedDirty;
                if (GUILayout.Toggle(!editor.browseExports, "Generated patches", GUI.skin.button) && editor.browseExports)
                    editor.requestedBrowseExports = false;
                if (GUILayout.Toggle(editor.browseExports, "Drop-in exports", GUI.skin.button) && !editor.browseExports)
                    editor.requestedBrowseExports = true;
                GUI.enabled = enabled;
                GUILayout.EndHorizontal();
                GUILayout.Label(editor.browseExports ? "FuelSwitchConfiguratorExports (KSP root)" : "GameData/FuelSwitchConfigurator/Generated");
                GUILayout.BeginHorizontal();
                GUI.enabled = enabled && !editor.GeneratedDirty;
                if (GUILayout.Button("Refresh")) editor.refreshGeneratedRequested = true;
                GUI.enabled = enabled;
                if (GUILayout.Button("Close"))
                {
                    if (editor.GeneratedDirty) editor.BrowserStatus("Save or discard unsaved CFG edits before closing.", true);
                    else editor.closeGeneratedBrowser = true;
                }
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUILayout.BeginVertical(GUILayout.Width(260));
                GUILayout.Label("Saved configurations");
                editor.generatedListScroll = GUILayout.BeginScrollView(editor.generatedListScroll, GUILayout.Height(415));
                if (editor.generatedFiles.Length == 0) GUILayout.Label("No CFG files found.");
                foreach (string file in editor.generatedFiles)
                {
                    GUI.enabled = enabled && !editor.GeneratedDirty;
                    if (GUILayout.Toggle(file == editor.generatedSelected, Path.GetFileName(file), GUI.skin.button) && file != editor.generatedSelected)
                    { editor.pendingPreviewFile = file; editor.pendingDelete = null; }
                }
                GUI.enabled = enabled;
                GUILayout.EndScrollView();
                GUI.enabled = enabled && editor.generatedSelected != null && !editor.GeneratedDirty;
                if (GUILayout.Button("Load for editing"))
                {
                    editor.LoadGeneratedText();
                    editor.generatedEditing = editor.generatedLoaded != null && editor.generatedLoaded == editor.generatedSelected;
                }
                if (GUILayout.Button("Delete config")) editor.pendingDelete = editor.generatedSelected;
                GUI.enabled = enabled;
                GUILayout.EndVertical();
                GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                GUILayout.Label(editor.generatedLoaded == null ? "Select a configuration to preview." : (editor.generatedEditing ? "Editing: " : "Preview: ") + Path.GetFileName(editor.generatedLoaded));
                GUI.enabled = enabled;
                editor.generatedTextScroll = GUILayout.BeginScrollView(editor.generatedTextScroll, GUILayout.Height(375));
                GUI.enabled = enabled && editor.generatedEditing && editor.generatedLoaded != null;
                string editedText = GUILayout.TextArea(editor.generatedText, GUILayout.ExpandHeight(true), GUILayout.ExpandWidth(true));
                if (editor.generatedEditing && editor.generatedLoaded != null) 
                    editor.generatedText = editedText;
                GUI.enabled = enabled;
                GUILayout.EndScrollView();
                GUILayout.BeginHorizontal();
                GUI.enabled = enabled && editor.GeneratedDirty;
                if (GUILayout.Button("Save CFG")) editor.SaveGeneratedText();
                if (GUILayout.Button("Discard edits")) 
                { 
                    editor.generatedText = editor.generatedInitialText; 
                    editor.BrowserStatus("Unsaved CFG edits discarded.");
                }
                GUI.enabled = enabled && editor.generatedLoaded != null;
                if (GUILayout.Button("Copy CFG")) GUIUtility.systemCopyBuffer = editor.generatedText;
                GUILayout.EndHorizontal();
                GUI.enabled = enabled && editor.generatedLoaded != null && !editor.GeneratedDirty && editor.generatedHasSnapshot;
                if (GUILayout.Button("Open in setup editor")) editor.pendingVisualLoad = editor.generatedLoaded;
                GUI.enabled = enabled;
                GUILayout.Label(editor.browseExports ? "Drop-in files require manual integration into the part configuration." : "Review raw text edits before saving. Opening the setup editor replaces the current editing session.");
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
                // Keep this control row present on all IMGUI events.
                GUILayout.BeginHorizontal();
                GUILayout.Label(editor.pendingDelete == null ? "Deletion requires confirmation." : "Permanently delete " + Path.GetFileName(editor.pendingDelete) + "?");
                GUI.enabled = enabled && editor.pendingDelete != null && !editor.GeneratedDirty;
                if (GUILayout.Button("Confirm delete")) 
                    editor.deleteGeneratedRequested = true;
                if (GUILayout.Button("Cancel delete")) 
                { 
                    editor.pendingDelete = null; 
                    editor.deleteGeneratedRequested = false; 
                }
                GUI.enabled = enabled;
                GUILayout.EndHorizontal();
                if (editor.generatedWarning) 
                    DrawWarning(editor.generatedMessage); 
                else 
                    GUILayout.Label(editor.generatedMessage);
                GUI.DragWindow();
                GUI.enabled = enabled;
            }

            public void OnGUI()
            {
                if(!editor.visible)
                {
                    editor.RefreshEditorLock();
                    return;
                }
                // Apply the same skin throughout a layout/repaint cycle and to both windows.
                if (Event.current.type == EventType.Layout)
                    editor.drawWithStockSkin = editor.useStockSkin;
                if (editor.clearRequested && Event.current.type == EventType.Layout)
                    editor.ClearConfiguration();
                if (Event.current.type == EventType.Layout) editor.ProcessGeneratedBrowser();
                if (Event.current.type == EventType.Layout) editor.ProcessOverwrite();
                EditState before = editor.CaptureEdit();
                editor.historyRestored = false;
                GUISkin previousSkin = GUI.skin;
                try
                {
                    GUI.skin = editor.drawWithStockSkin && HighLogic.Skin != null ? HighLogic.Skin : null;
                    bool previousEnabled = GUI.enabled;
                    try
                    {
                        GUI.enabled = previousEnabled && !editor.generatedBrowser && !editor.showOverwrite;
                        editor.rect=ClickThruBlocker.GUILayoutWindow(editor.GetInstanceID(),editor.rect,Draw,"Fuel Switch Configurator",GUILayout.Width(720),GUILayout.Height(600));
                    }
                    finally { GUI.enabled = previousEnabled; }
                    if (editor.generatedBrowser)
                    {
                        GUI.BringWindowToFront(editor.GetInstanceID() + 3);
                        GUI.enabled = previousEnabled && !editor.showOverwrite;
                        editor.generatedRect = ClickThruBlocker.GUILayoutWindow(editor.GetInstanceID() + 3, editor.generatedRect, DrawGeneratedBrowser, "Generated configurations", GUILayout.Width(850), GUILayout.Height(620));
                        GUI.enabled = previousEnabled;
                    }
                    if (editor.pickingResources)
                        GUI.BringWindowToFront(editor.GetInstanceID() + 1);
                    if (editor.pickingResources)
                        editor.pickerRect = ClickThruBlocker.GUILayoutWindow(editor.GetInstanceID() + 1, editor.pickerRect, DrawResourcePicker, "Select resources", GUILayout.Width(480), GUILayout.Height(520));
                    if (editor.pickingRatio)
                    {
                        GUI.BringWindowToFront(editor.GetInstanceID() + 2);
                        editor.ratioRect = ClickThruBlocker.GUILayoutWindow(editor.GetInstanceID() + 2,
                            editor.ratioRect, DrawRatioPicker, "Apply tank ratio", GUILayout.Width(620), GUILayout.Height(520));
                    }
                    if (editor.showOverwrite)
                    {
                        GUI.BringWindowToFront(editor.GetInstanceID() + 4);
                        editor.overwriteRect = ClickThruBlocker.GUILayoutWindow(editor.GetInstanceID() + 4, editor.overwriteRect,
                            DrawOverwrite, "Confirm overwrite", GUILayout.Width(500), GUILayout.MinHeight(160));
                    }
                }
                finally
                {
                    GUI.skin = previousSkin;
                    if (before != null && !editor.historyRestored && before.Fingerprint != editor.CaptureEdit().Fingerprint)
                    {
                        editor.undo.Push(before); 
                        editor.redo.Clear();
                        if (editor.undo.Count > 100)
                        {
                            var recent = editor.undo.Take(100).Reverse().ToArray();
                            editor.undo.Clear(); 
                            foreach (var state in recent)
                                editor.undo.Push(state);
                        }
                        // Keep the preview if this event generated it; ordinary edits invalidate it.
                        if (!editor.generatedThisEvent) 
                        { 
                            editor.preview = ""; 
                            editor.previewSections.Clear(); 
                        }
                    }
                    editor.generatedThisEvent = false;
                }
                editor.RefreshEditorLock();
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
                if (string.IsNullOrEmpty(editor.error)) return;
                if (editor.statusIsWarning)
                {
                    foreach (string line in editor.error.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        if (editor.b9 || !IsB9Warning(line)) DrawWarning(line);
                        else DrawWarning("Operation blocked: the existing switcher cannot safely be replaced with the selected output formats.");
                }
                else GUILayout.Label(editor.error);
            }

            void Draw(int id)
            {
                bool oldEnabled = GUI.enabled;
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                // Change the control tree only at Layout, not during the tab button's input event.
                if (Event.current.type == EventType.Layout)
                {
                    ApplyResourceDisplayOptions();
                    if (editor.pendingCopySource != null)
                    {
                        if (editor.setups.Contains(editor.pendingCopySource) && editor.setups.Contains(editor.pendingCopyTarget))
                            editor.CopySetupResources(editor.pendingCopySource, editor.pendingCopyTarget);
                        editor.pendingCopySource = editor.pendingCopyTarget = null;
                    }
                    if (editor.resetFocus)
                    {
                        GUI.FocusControl(null);
                        editor.resetFocus = false;
                    }
                    if (!editor.HasConfiguration && editor.requestedPane != EditorPane.Presets) editor.requestedPane = EditorPane.Part;
                    editor.Presets.ProcessPending();
                    if (editor.activePane != editor.requestedPane)
                    {
                        editor.activePane = editor.requestedPane;
                        if (editor.activePane == EditorPane.Presets && !editor.Presets.presetsLoaded) editor.Presets.RunPresetAction(() => { editor.Volume.LoadResourceVolumes(); editor.Presets.ReloadPresets(); });
                        editor.choosing = false;
                        editor.RefreshEditorLock();
                        GUI.FocusControl(null);
                        if (editor.activePane == EditorPane.Preview || editor.activePane == EditorPane.Comparison)
                            editor.Run(false);
                    }
                }
                GUILayout.BeginHorizontal();
                for (int i = 0; i < PaneNames.Length; i++)
                {
                    GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && ((i == 0 || editor.HasConfiguration) || i == (int)EditorPane.Presets);
                    if (GUILayout.Toggle((int)editor.activePane == i, PaneNames[i], GUI.skin.button) && (int)editor.activePane != i)
                    {
                        editor.requestedPane = (EditorPane)i;
                        editor.choosing = false;
                        editor.RefreshEditorLock();
                    }
                    if (i == 0)
                    {
                        GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                        // The config browser is a top-bar tab available without a selected part.
                        if (GUILayout.Toggle(editor.generatedBrowser || editor.openGeneratedBrowser, "Load...", GUI.skin.button) && !editor.generatedBrowser && !editor.openGeneratedBrowser)
                        {
                            editor.choosing = false; 
                            editor.openGeneratedBrowser = true; 
                            editor.RefreshEditorLock();
                        }
                    }
                }
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                if (GUILayout.Button("Clear", GUILayout.Width(70)))
                    editor.clearRequested = true; // Apply on the next Layout to avoid changing the control tree mid-event.
                bool closeRequested = GUILayout.Button("Close", GUILayout.Width(70));
                GUILayout.EndHorizontal();
                if (editor.activePane == EditorPane.Part || editor.activePane == EditorPane.Switchers || editor.activePane == EditorPane.Presets)
                    DrawHistory(oldEnabled);
                switch (editor.activePane)
                {
                    case EditorPane.Part: 
                        DrawPartPane(oldEnabled); 
                        break;
                    case EditorPane.Switchers:
                        if (editor.HasConfiguration) 
                            DrawSwitchersPane(oldEnabled); 
                        break;
                    case EditorPane.Preview:
                        if (editor.HasConfiguration) 
                            DrawPreview(false); 
                        break;
                    case EditorPane.Comparison: 
                        if (editor.HasConfiguration) 
                            DrawPreview(true); 
                        break;
                    case EditorPane.Generate:
                        if (editor.HasConfiguration)
                            DrawGeneratePane(); 
                        break;
                    case EditorPane.Presets:
                        DrawPresetsPane(); 
                        break;
                }
                if (editor.activePane != EditorPane.Preview && editor.activePane != EditorPane.Comparison) DrawStatus();
                if (!editor.pickingResources && !editor.pickingRatio) GUI.DragWindow();
                GUI.enabled = oldEnabled;
                if (closeRequested)
                {
                    editor.HideWindow();
                    if (editor.toolbarControl != null) editor.toolbarControl.SetFalse(false);
                }
            }

            void DrawHistory(bool oldEnabled)
            {
                // Import and history are available even when no craft part is selected.
                GUILayout.BeginHorizontal();
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && editor.undo.Count > 0;
                if (GUILayout.Button("Undo")) 
                { 
                    editor.redo.Push(editor.CaptureEdit()); 
                    editor.RestoreEdit(editor.undo.Pop());
                }
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && editor.redo.Count > 0;
                if (GUILayout.Button("Redo")) 
                {
                    editor.undo.Push(editor.CaptureEdit()); 
                    editor.RestoreEdit(editor.redo.Pop());
                }
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                GUILayout.EndHorizontal();
            }

            void DrawPartPane(bool oldEnabled)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(editor.loadedGeneratedPath != null ? "Saved config (" + editor.configPartName + ")" : editor.externalImport ? "External config (" + editor.configPartName + ")" : editor.part == null ? "No part selected" : editor.part.partInfo.title + " (" + editor.part.partInfo.name + ")");
                if (GUILayout.Button(editor.choosing ? "Cancel part selection" : "Select part"))
                {
                    editor.choosing = !editor.choosing;
                    editor.RefreshEditorLock();
                }
                GUILayout.EndHorizontal();
                bool selectedSkin = GUILayout.Toggle(editor.useStockSkin, "Use stock KSP skin (off = alternate)");
                if (selectedSkin != editor.useStockSkin)
                {
                    editor.useStockSkin = selectedSkin;
                    PlayerPrefs.SetInt(SkinPreferenceKey, editor.useStockSkin ? 1 : 0);
                    PlayerPrefs.Save();
                }
                if (editor.choosing) GUILayout.Label("Click a craft part to configure it without moving it.");
                DrawExternalImport();
                if (editor.part != null || editor.externalImport || editor.loadedGeneratedPath != null)
                {
                    bool oldDropInConfig = editor.dropInConfig;
                    GUILayout.BeginHorizontal();

                    GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && !editor.externalImport && editor.loadedGeneratedPath == null;
                    editor.dropInConfig = !GUILayout.Toggle(!editor.dropInConfig, "");
                    GUILayout.Label("Patch");
                    GUILayout.Space(40);
                    editor.dropInConfig = GUILayout.Toggle(editor.dropInConfig, "");
                    GUILayout.Label("Drop-in config");
                    GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                    if (editor.externalImport) editor.dropInConfig = true;
                    if (editor.loadedGeneratedPath != null) editor.dropInConfig = false;

                    if (editor.dropInConfig != oldDropInConfig)
                    {
                        editor.preview = "";
                    }
                    GUILayout.FlexibleSpace();
                    GUILayout.EndHorizontal();
                    bool ignore = GUILayout.Toggle(editor.ignoreUnsupported, "Ignore unsupported settings");
                    if (ignore != editor.ignoreUnsupported)
                    {
                        editor.ignoreUnsupported = ignore;
                        editor.replaceExisting = false;
                        editor.preview = "";
                    }
                    if (editor.ignoreUnsupported && editor.imported != null)
                        DrawWarning("Unsupported imported settings may be discarded. Review linked modules and other dependencies manually.");
                    if (editor.dropInConfig)
                        GUILayout.Label("Drop-in blocks must replace the original fuel config; B9 tank definitions belong outside PART.");
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(editor.dropInConfig ? "Config name:" : "Patch name:", GUILayout.ExpandWidth(false));
                    GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && (editor.loadedGeneratedPath == null || editor.dropInConfig);
                    editor.patchName = GUILayout.TextField(editor.patchName);
                    GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                    editor.stock = GUILayout.Toggle(editor.stock, "");
                    GUILayout.Label("Normal resources (no switcher)");
                    GUILayout.FlexibleSpace();
                    editor.b9 = GUILayout.Toggle(editor.b9, "");

                    GUILayout.Label("B9 Part Switch");
                    GUILayout.FlexibleSpace();
                    editor.fs = GUILayout.Toggle(editor.fs, "");
                    GUILayout.Label("Firespitter");
                    GUILayout.FlexibleSpace();
                    editor.ifs = GUILayout.Toggle(editor.ifs, "");
                    GUILayout.Label("Interstellar");
                    GUILayout.FlexibleSpace();

                    GUILayout.EndHorizontal();
                    GUILayout.Label("All selected switchers can be generated, even if not installed.");
                    GUILayout.Label("Priority: B9 > Firespitter > Interstellar > stock fallback (if enabled).");
                    var issues = editor.importProblem.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .Concat(editor.replacementProblems.Select(issue => "Export blocked: " + issue))
                        .Concat(editor.restrictedProblems.Select(issue => editor.ignoreUnsupported ? "Ignored: " + issue : issue)).Concat(editor.conversionProblems.Select(issue => editor.ignoreUnsupported ? "Ignored: " + issue : issue))
                        .Where(issue => editor.b9 || !IsB9Warning(issue)).Distinct().ToArray();
                    if (issues.Length > 0)
                    {
                        GUILayout.Label("Import issues:");
                        editor.issueScroll = GUILayout.BeginScrollView(editor.issueScroll, GUILayout.Height(Math.Min(150, 28 * issues.Length + 8)));
                        foreach (string issue in issues) DrawWarning(issue);
                        GUILayout.EndScrollView();
                    }
                    if (editor.defaultChanged && (editor.fs || editor.ifs) && editor.imported != null) DrawWarning("Reordering list switchers may change saved craft setup indices. Back up craft and saves.");
                    if (editor.HasListMassCost && !editor.ignoreUnsupported)
                        GUILayout.Label("Imported tank mass/cost: editable adjustments use the original mass/cost baseline.");
                    if (editor.RestrictedEdit)
                        GUILayout.Label("Restricted editing: existing names, capacities, fill and mass/cost values only. Setup and resource lists are locked.");
                    DrawReplacementConfirmation();
                }
            }

            void DrawReplacementConfirmation()
            {
                if (!editor.dropInConfig && editor.imported != null && editor.replacementProblems.Count == 0 && editor.importProblem.Length == 0)
                    editor.replaceExisting = GUILayout.Toggle(editor.replaceExisting, editor.RestrictedOutput || editor.EditB9 ? "Edit imported fuel switcher in place (required to save changes)" : "Replace imported fuel switcher (required to save changes)");
            }

            void DrawResourceDisplayOptions()
            {
                GUILayout.BeginHorizontal();
                bool sliders = GUILayout.Toggle(editor.fillSliders, "Fill sliders");
                GUILayout.FlexibleSpace();
                GUILayout.Label("Capacity:");
                bool liters = GUILayout.SelectionGrid(
                    editor.displayLiters ? 1 : 0,
                    new[] { "Units", "Liters" },
                    2,
                    GUI.skin.button, GUILayout.Width(140)
                    ) == 1;
                GUILayout.EndHorizontal();
                if (sliders != editor.fillSliders) editor.requestedFillSliders = sliders;
                if (liters != editor.displayLiters) editor.requestedDisplayLiters = liters;
            }

            void ApplyResourceDisplayOptions()
            {
                bool sliders = editor.requestedFillSliders ?? editor.fillSliders;
                bool liters = editor.requestedDisplayLiters ?? editor.displayLiters;
                editor.requestedFillSliders = editor.requestedDisplayLiters = null;
                if (liters != editor.displayLiters)
                {
                    GUI.FocusControl(null);
                    foreach (var setup in editor.setups)
                        foreach (var fuel in setup.Fuels) fuel.CapacityEditText = null;
                }
                if (sliders != editor.fillSliders || liters != editor.displayLiters)
                {
                    editor.fillSliders = sliders;
                    editor.displayLiters = liters;
                    PlayerPrefs.SetInt(FillSlidersPreferenceKey, editor.fillSliders ? 1 : 0);
                    PlayerPrefs.SetInt(DisplayLitersPreferenceKey, editor.displayLiters ? 1 : 0);
                    PlayerPrefs.Save();
                }
            }

            void EditFill(Fuel fuel)
            {
                if (!editor.fillSliders)
                {
                    fuel.Fill = GUILayout.TextField(fuel.Fill, GUILayout.Width(65));
                    return;
                }
                double value;
                bool valid = double.TryParse(fuel.Fill, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                    && !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0 && value <= 100;
                float before = valid ? (float)value : 0f;
                float next = GUILayout.HorizontalSlider(before, 0f, 100f, GUILayout.Width(65));
                // Never round or rewrite an imported value merely by displaying a slider.
                if (next != before) fuel.Fill = Fmt(Math.Round((double)next, 1));
                GUILayout.Label(valid || next != before ? (next != before ? Parse(fuel.Fill) : value).ToString("F1", CultureInfo.InvariantCulture) : "Invalid", GUILayout.Width(45));
            }

            void DrawCopyResources(Setup target)
            {
                var sources = editor.setups.Where(x => x != target).ToArray();
                bool enabled = GUI.enabled;
                GUILayout.BeginHorizontal();
                GUILayout.Label("Copy from:");
                GUI.enabled = enabled && sources.Length > 0;
                if (sources.Length > 0) editor.copySourceIndex = Math.Max(0, Math.Min(editor.copySourceIndex, sources.Length - 1));
                if (GUILayout.Button("<", GUILayout.Width(24)) && sources.Length > 0)
                    editor.copySourceIndex = (editor.copySourceIndex + sources.Length - 1) % sources.Length;
                GUILayout.Label(sources.Length == 0 ? "No other setup" : sources[editor.copySourceIndex].Name, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(">", GUILayout.Width(24)) && sources.Length > 0)
                    editor.copySourceIndex = (editor.copySourceIndex + 1) % sources.Length;
                if (GUILayout.Button("Copy resources") && sources.Length > 0)
                {
                    editor.pendingCopySource = sources[editor.copySourceIndex];
                    editor.pendingCopyTarget = target;
                }
                GUI.enabled = enabled;
                GUILayout.EndHorizontal();
            }

            void DrawPresetsPane()
            {
                var library = editor.Presets;
                bool enabled = GUI.enabled;
                GUILayout.BeginHorizontal();
                GUILayout.Label("Name", GUILayout.Width(50));
                library.presetName = GUILayout.TextField(library.presetName, 200);
                GUILayout.Label("Category", GUILayout.Width(65)); 
                library.presetCategory = GUILayout.TextField(library.presetCategory, 100);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUI.enabled = enabled && library.presetsLoaded && editor.HasConfiguration && editor.setups.Count > 0;
                if (GUILayout.Button("Save setup as preset")) 
                    library.QueuePreset(() => library.SaveSetupPreset(false));
                if (GUILayout.Button("Save all setups as group")) 
                    library.QueuePreset(() => library.SaveSetupPreset(true));
                GUI.enabled = enabled;
                if (GUILayout.Button(library.showPresetRatios ? "Hide engine ratios" : "Engine ratios...")) library.QueuePreset(() => library.showPresetRatios = !library.showPresetRatios);
                GUILayout.EndHorizontal();
                if (library.showPresetRatios)
                {
                    if (!RatioScanner.IsReady) DrawWarning("Engine ratio scan not ready.");
                    library.presetRatioSearch = GUILayout.TextField(library.presetRatioSearch);
                    library.presetRatioScroll = GUILayout.BeginScrollView(library.presetRatioScroll, GUILayout.Height(110));
                    foreach (var r in RatioScanner.Ratios)
                        if (r.Label.IndexOf(library.presetRatioSearch, StringComparison.OrdinalIgnoreCase) >= 0 && GUILayout.Toggle(library.presetRatio == r, r.Label)) library.QueuePreset(() => library.presetRatio = r);
                    GUILayout.EndScrollView();
                    GUI.enabled = enabled && library.presetsLoaded && RatioScanner.IsReady && library.presetRatio != null;
                    if (GUILayout.Button("Save engine ratio as preset")) library.QueuePreset(library.SaveRatioPreset);
                    GUI.enabled = enabled;
                }
                GUILayout.BeginHorizontal();
                GUILayout.Label("Filter name/category:"); 
                library.presetFilter = GUILayout.TextField(library.presetFilter);
                if (GUILayout.Button("Reload library", GUILayout.Width(120))) 
                    library.QueuePreset(() => 
                    { 
                        editor.Volume.LoadResourceVolumes(); 
                        library.ReloadPresets(); 
                    });
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUILayout.BeginVertical(GUILayout.Width((editor.rect.width - 32f) / 3f));
                library.presetListScroll = GUILayout.BeginScrollView(library.presetListScroll, GUILayout.Height(190));
                foreach (var p in library.presets.OrderBy(x => x.category).ThenBy(x => x.name))
                    if ((p.category + " " + p.name).IndexOf(library.presetFilter, StringComparison.OrdinalIgnoreCase) >= 0 &&
                        GUILayout.Toggle(library.selectedPreset == p, p.category + " / " + p.name + (p.group ? " [Group]" : ""), GUI.skin.button) && library.selectedPreset != p)
                        library.QueuePreset(() => library.selectedPreset = p);
                GUILayout.EndScrollView();
                GUILayout.EndVertical();
                GUILayout.BeginVertical();
                library.presetDetailScroll = GUILayout.BeginScrollView(library.presetDetailScroll, GUILayout.Height(190));
                if (library.selectedPreset == null) 
                    GUILayout.Label("Select a preset.");
                else foreach (var s in library.selectedPreset.setups)
                {
                    GUILayout.Label(s.name);
                    double total = s.fuels.Sum(f => f.weight * editor.Volume.ResourceVolume(f.name));
                    foreach (var f in s.fuels)
                        GUILayout.Label(f.name + ": " + (100 * f.weight * editor.Volume.ResourceVolume(f.name) / total).ToString("F1", CultureInfo.InvariantCulture) + "% volume; fill " + f.fill.ToString("F1", CultureInfo.InvariantCulture) + "%" + (PartResourceLibrary.Instance.GetDefinition(f.name) == null ? " (missing)" : ""));
                }
                GUILayout.EndScrollView();
                GUILayout.EndVertical(); GUILayout.EndHorizontal();
                if (editor.HasConfiguration && editor.setups.Count > 0)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("Target setup: " + editor.setups[editor.tab].Name);
                    GUI.enabled = enabled && editor.tab > 0;
                    if (GUILayout.Button("<", GUILayout.Width(35)))
                        library.QueuePreset(() => editor.tab--);
                    GUI.enabled = enabled && editor.tab < editor.setups.Count - 1;
                    if (GUILayout.Button(">", GUILayout.Width(35))) 
                        library.QueuePreset(() => editor.tab++);
                    GUILayout.EndHorizontal();
                }
                GUILayout.BeginHorizontal();
                GUI.enabled = enabled && editor.HasConfiguration && editor.setups.Count > 0 && library.selectedPreset != null && !library.selectedPreset.group;
                if (GUILayout.Button("Apply preset")) library.QueuePreset(() => library.ApplySelectedPreset(false));
                GUI.enabled = enabled && editor.HasConfiguration && editor.setups.Count > 0 && library.selectedPreset != null && !editor.RestrictedEdit;
                if (GUILayout.Button("Add preset/group as setups")) library.QueuePreset(() => library.ApplySelectedPreset(true));
                GUI.enabled = enabled;
                GUILayout.EndHorizontal();
                GUILayout.Label("Presets scale to available volume; part-specific mass/cost and switcher metadata are not copied.");
                GUILayout.BeginHorizontal(); GUILayout.Label("Share file:"); library.presetFile = GUILayout.TextField(library.presetFile, 128); GUILayout.EndHorizontal();
                GUILayout.Label("Files: KSP/FuelSwitchConfiguratorPresets/");
                GUILayout.BeginHorizontal();
                GUI.enabled = enabled && library.presetsLoaded;
                if (GUILayout.Button("Import file")) library.QueuePreset(() => library.AddPresets(PresetManager.DecodePresets(PresetManager.ReadPresetFile(library.PresetSharePath()))));
                if (GUILayout.Button("Import clipboard")) library.QueuePreset(() => library.AddPresets(PresetManager.DecodePresets(GUIUtility.systemCopyBuffer)));
                GUI.enabled = enabled && library.presetsLoaded && library.presets.Count > 0;
                if (GUILayout.Button("Export all")) library.QueuePreset(() => library.ExportPresets(true));
                GUI.enabled = enabled && library.presetsLoaded && library.selectedPreset != null;
                if (GUILayout.Button("Export selected")) library.QueuePreset(() => library.ExportPresets(false));
                if (GUILayout.Button("Copy preset")) library.QueuePreset(() => { GUIUtility.systemCopyBuffer = PresetManager.EncodePresets(new[] { library.selectedPreset }); editor.SetStatus("Preset copied.", false); });
                GUI.enabled = enabled;
                GUILayout.EndHorizontal();
            }

            void DrawSwitchersPane(bool oldEnabled)
            {
                GUILayout.BeginHorizontal();
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && !editor.RestrictedEdit;
                if (GUILayout.Button("Add setup"))
                {
                    int number = 1;
                    while (editor.setups.Any(x => string.Equals(x.Name, "Tank" + number, StringComparison.OrdinalIgnoreCase))) number++;
                    editor.setups.Add(new Setup { Name = "Tank" + number });
                    editor.tab = editor.setups.Count - 1;
                }
                if (GUILayout.Button("Duplicate setup")) 
                    editor.DuplicateSetup();
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && editor.setups.Count > 1 && !editor.RestrictedEdit;
                if (GUILayout.Button("Remove setup"))
                {
                    if (editor.tab == 0) 
                        editor.defaultChanged = true;
                    editor.setups.RemoveAt(editor.tab);
                    editor.tab = Math.Max(0, editor.tab - 1);
                }
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                GUILayout.EndHorizontal();
                var current = editor.setups[editor.tab];
                DrawVolumeOptions(current);
                double used = editor.Volume.UsedVolume(current);
                GUILayout.Label(string.Format(CultureInfo.InvariantCulture,
                    "Model bounds: {0:N1} L | Tank limit: {1:N1} L | Used: {2:N1} L | Free: {3:N1} L",
                    editor.partVolumeLiters, editor.Volume.SetupLimit(current), used, Math.Max(0, editor.Volume.SetupLimit(current) - used)));
                if (editor.volumeProblem != "" && editor.manualVolume <= 0) DrawWarning(editor.volumeProblem);
                if (used > editor.Volume.SetupLimit(current)) DrawWarning("Setup exceeds capacity; reduce resource volumes before saving.");

                GUILayout.BeginHorizontal();
                GUILayout.BeginVertical(GUILayout.Width((editor.rect.width - 32f) / 3f));
                GUILayout.Label("Setups (first = stock/list default)");
                GUILayout.BeginHorizontal();
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && !editor.RestrictedEdit && editor.tab > 0;
                if (GUILayout.Button("Up")) 
                    editor.MoveSetup(editor.tab - 1);
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && !editor.RestrictedEdit && editor.tab < editor.setups.Count - 1;
                if (GUILayout.Button("Down"))
                    editor.MoveSetup(editor.tab + 1);
                GUILayout.EndHorizontal();
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && !editor.RestrictedEdit;
                if (GUILayout.Button("Set as default"))
                    editor.MoveSetup(0);
                if (editor.EditB9 && !editor.defaultChanged)
                    GUILayout.Label("B9: imported default priority retained.");
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                editor.setupScroll = GUILayout.BeginScrollView(editor.setupScroll, GUILayout.Height(220));
                for (int i = 0; i < editor.setups.Count; i++)
                {
                    if (GUILayout.Toggle(editor.tab == i, editor.setups[i].Name, GUI.skin.button) && editor.tab != i)
                    {
                        editor.tab = i;
                        editor.scroll = Vector2.zero;
                        GUI.FocusControl(null);
                    }
                }
                GUILayout.EndScrollView();
                GUILayout.EndVertical();

                current = editor.setups[editor.tab];
                GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                GUILayout.BeginHorizontal();
                GUILayout.Label("Setup name", GUILayout.Width(90));
                current.Name = GUILayout.TextField(current.Name);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUILayout.Label("Dry mass adjustment (t)"); 
                current.MassAdjustment = GUILayout.TextField(current.MassAdjustment, GUILayout.Width(85));
                GUILayout.Label("Cost adjustment"); current.CostAdjustment = GUILayout.TextField(current.CostAdjustment, GUILayout.Width(85));
                GUILayout.EndHorizontal();
                DrawMassSummary(current);
                if (current.OriginalTank != null) 
                    GUILayout.Label("B9 tank-type mass/cost coefficients are retained separately.");
                if (editor.stock && (!string.IsNullOrWhiteSpace(current.MassAdjustment) || !string.IsNullOrWhiteSpace(current.CostAdjustment)))
                    GUILayout.Label("Stock fallback uses resources only; switcher adjustments are not included.");
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Fill all"))
                    foreach (var f in current.Fuels) f.Fill = "100";
                if (GUILayout.Button("Empty all")) 
                    foreach (var f in current.Fuels) f.Fill = "0";
                GUILayout.EndHorizontal();
                DrawResourceDisplayOptions();
                DrawCopyResources(current);
                GUILayout.BeginHorizontal();
                GUILayout.Label("Resource", GUILayout.ExpandWidth(true));
                GUILayout.Label(editor.displayLiters ? "Volume (L)" : "Volume (units)", GUILayout.Width(110));
                GUILayout.Label("Fill %", GUILayout.Width(editor.fillSliders ? 114 : 65));
                GUILayout.Space(16);
                GUILayout.EndHorizontal();
                editor.scroll = GUILayout.BeginScrollView(editor.scroll, false, true, GUILayout.Height(190));
                foreach (var f in current.Fuels)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(f.Name, GUILayout.ExpandWidth(true));
                    EditCapacity(current, f);
                    EditFill(f);
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndScrollView();
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && !editor.RestrictedEdit;
                if (GUILayout.Button(current.Fuels.Count == 0 ? "Add Resources" : "Change Resources"))
                    editor.OpenResourcePicker(current);
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && !editor.RestrictedEdit;
                if (GUILayout.Button("Apply tank ratio..."))
                {
                    editor.choosing = false;
                    editor.SetStatus("", false);
                    editor.ratioSetup = current;
                    editor.selectedRatio = null;
                    editor.ratioSearch = "";
                    editor.ratioScroll = Vector2.zero;
                    editor.pickingRatio = true;
                    editor.RefreshEditorLock();
                }
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                if (!RatioScanner.IsReady) DrawWarning("Engine ratio scan unavailable or not yet complete.");
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
            }

            void DrawGeneratePane()
            {
                GUILayout.Label(editor.dropInConfig ? "Drop-in files are saved outside GameData for manual integration." : "Saved patches apply after restarting KSP; current craft is not modified.");
                GUILayout.Label("Save and copy include all selected output formats, regardless of preview filter.");
                DrawReplacementConfirmation();
                if (GUILayout.Button(editor.dropInConfig ? "Save drop-in config" : "Save ModuleManager patch")) editor.Run(true);
                if (GUILayout.Button("Copy config to clipboard"))
                {
                    editor.Run(false);
                    if (!string.IsNullOrWhiteSpace(editor.preview))
                    {
                        GUIUtility.systemCopyBuffer = editor.preview;
                        editor.SetStatus("Config copied to clipboard.", false);
                    }
                }
            }

            void DrawExternalImport()
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("CFG file path", GUILayout.Width(90)); 
                editor.importPath = GUILayout.TextField(editor.importPath);
                if (GUILayout.Button("Import file")) 
                    editor.ImportExternal(false);
                if (GUILayout.Button("Import clipboard")) 
                    editor.ImportExternal(true);
                GUILayout.EndHorizontal();
                if (editor.externalImport)
                    GUILayout.Label("External configuration: drop-in output only. Select an installed part for patch output.");
                if (editor.loadedGeneratedPath != null) 
                    GUILayout.Label("Editing saved patch. Check that its original part and module layout are still valid before saving.");
            }
            void DrawPreview(bool comparison)
            {
                editor.previewFormat = GUILayout.SelectionGrid(editor.previewFormat, new[] { "All", "Stock", "B9", "Firespitter", "IFS" }, 5);
                if (GUILayout.Button("Refresh preview")) 
                    editor.Run(false);
                DrawStatus();
                string shown = editor.preview;
                if (editor.previewFormat != 0 && !string.IsNullOrEmpty(editor.preview) && !editor.previewSections.TryGetValue(editor.previewFormat, out shown)) shown = "No output for this format.";
                if (!comparison)
                {
                    editor.previewScroll = GUILayout.BeginScrollView(editor.previewScroll, GUILayout.ExpandHeight(true));
                    GUILayout.TextArea(shown ?? "");
                    GUILayout.EndScrollView(); 
                    return;
                }
                GUILayout.BeginHorizontal();
                DrawDiffPane("Original", editor.originalConfig, shown, false, ref editor.originalScroll);
                DrawDiffPane("Generated", shown, editor.originalConfig, true, ref editor.previewScroll);
                GUILayout.EndHorizontal();
                GUILayout.Label("Colored lines differ textually; this is not a simulated ModuleManager result.");
            }
            void DrawDiffPane(string title, string text, string other, bool added, ref Vector2 position)
            {
                var counts = (other ?? "").Split('\n').GroupBy(x => x.Trim()).ToDictionary(x => x.Key, x => x.Count());
                GUILayout.BeginVertical(GUILayout.Width((editor.rect.width - 40) / 2));
                GUILayout.Label(title);
                position = GUILayout.BeginScrollView(position, GUILayout.ExpandHeight(true));
                var style = new GUIStyle(GUI.skin.label) { wordWrap = false };
                foreach (string line in (text ?? "").Split('\n'))
                {
                    string key = line.Trim(); int count; bool same = counts.TryGetValue(key, out count) && count > 0;
                    if (same) counts[key] = count - 1;
                    style.normal.textColor = same ? GUI.skin.label.normal.textColor : (added ? new Color(.45f, .85f, .45f) : new Color(1f, .65f, .25f));
                    GUILayout.Label((same ? "  " : added ? "+ " : "- ") + line.TrimEnd('\r'), style);
                }
                GUILayout.EndScrollView(); 
                GUILayout.EndVertical();
            }
            void DrawRatioPicker(int id)
            {
                GUILayout.Label("Select a mixture. Apply replaces the current setup's resources.");
                GUILayout.Label("All resources will be filled to 100% of their allocated capacity.");
                if (!RatioScanner.IsReady) DrawWarning("Engine ratio scan is not yet available.");
                else if (RatioScanner.Ratios.Count == 0) DrawWarning("No tank ratios found.");
                if (!(editor.Volume.SetupLimit(editor.ratioSetup) > 0)) DrawWarning("No usable tank volume is available: " + editor.volumeProblem);
                editor.ratioSearch = GUILayout.TextField(editor.ratioSearch);
                editor.ratioScroll = GUILayout.BeginScrollView(editor.ratioScroll, GUILayout.Height(300));
                foreach (var mixture in RatioScanner.Ratios)
                {
                    if (mixture.Label.IndexOf(editor.ratioSearch, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (GUILayout.Toggle(editor.selectedRatio == mixture, mixture.Label + " (" + mixture.Occurrences + ")"))
                        editor.selectedRatio = mixture;
                }
                GUILayout.EndScrollView();
                if (editor.selectedRatio != null)
                {
                    double total = editor.Volume.MixtureVolume(editor.selectedRatio);
                    foreach (var resource in editor.selectedRatio.Resources)
                        GUILayout.Label(resource.Name + ": " + (editor.Volume.SetupLimit(editor.ratioSetup) * resource.FuelRatio / total *
                            (editor.displayLiters ? editor.Volume.ResourceVolume(resource.Name) : 1.0)).ToString("N1", CultureInfo.InvariantCulture) + (editor.displayLiters ? " L" : " units"));
                }
                DrawStatus();
                GUILayout.BeginHorizontal();
                bool old = GUI.enabled;
                GUI.enabled = old && editor.selectedRatio != null && editor.Volume.SetupLimit(editor.ratioSetup) > 0;
                if (GUILayout.Button("Apply")) editor.ApplyTankRatio();
                GUI.enabled = old;
                if (GUILayout.Button("Cancel")) editor.pickingRatio = false;
                GUILayout.EndHorizontal();
                GUI.DragWindow();
            }

            void DrawResourcePicker(int id)
            {
                GUILayout.Label("Select desired resources, then click OK");
                DrawStatus();
                GUILayout.BeginHorizontal();
                GUILayout.Label("Search", GUILayout.Width(60));
                editor.resourceSearch = GUILayout.TextField(editor.resourceSearch);
                GUILayout.EndHorizontal();
                editor.pickerScroll = GUILayout.BeginScrollView(editor.pickerScroll, GUILayout.Height(395));
                foreach (string name in editor.availableResources)
                {
                    if (name.IndexOf(editor.resourceSearch, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    bool selected = GUILayout.Toggle(editor.selectedResources.Contains(name), name);
                    if (selected) editor.selectedResources.Add(name);
                    else editor.selectedResources.Remove(name);
                }
                GUILayout.EndScrollView();
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("OK") && !editor.RestrictedEdit)
                {
                    List<Fuel> resources;
                    if (!editor.Volume.TryAllocateResources(editor.pickerSetup, editor.selectedResources, editor.availableResources, out resources))
                    {
                        editor.SetStatus("No free tank volume. Reduce capacities or deselect resources first.", true);
                    }
                    else
                    {
                        editor.pickerSetup.Fuels = resources;
                        editor.pickingResources = false;
                        editor.SetStatus("", false);
                    }
                }
                if (GUILayout.Button("Cancel")) 
                    editor.pickingResources = false;
                GUILayout.EndHorizontal();
                GUI.DragWindow();
            }

        }
    }
}
