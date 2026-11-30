/*
 * Change Log:
 * - 2026-01-25: Add null-safe anchor lookup for language row and early exits when UI elements are missing.
 */
//using System.Linq;
//using UITools;

using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using NGPT;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using static GalacticScale.GS2;
using Path = System.IO.Path;

namespace GalacticScale
{
    public static class SettingsUI
    {
        public static int MainTabIndex = 5;
        private static RectTransform tabLine;
        private static RectTransform galacticButton;
        public static RectTransform details;
        private static RectTransform GSSettingsPanel;
        private static GSUIPanel SettingsPanel;
        public static RectTransform comboTemplate;

        //private static readonly List<RectTransform> optionRects = new List<RectTransform>();
        public static readonly List<RectTransform> GeneratorCanvases = new();

        public static readonly List<List<GSUI>> generatorPluginOptions = new();

        // public static GameObject themeselector;
        private static float anchorX;
        private static float anchorY;
        public static int GeneratorIndex;

        private static readonly GSOptions options = new();

        public static UnityEvent OptionsUIPostfix = new();

        public static void CreateGalacticScaleSettingsPage(UIOptionWindow __instance, UIButton[] _tabButtons, Text[] _tabTexts)
        {
            var tabLineObj = GameObject.Find("Top Windows/Option Window/tab-line");
            if (tabLineObj == null)
            {
                Warn("GS settings UI: tab-line not found, aborting page creation.");
                return;
            }

            tabLine = tabLineObj.GetComponent<RectTransform>();

            //Add Tab Button
            var tabButtonTemplateObj = GameObject.Find("Option Window/tab-line/tab-button-5");
            if (tabButtonTemplateObj == null)
            {
                Warn("GS settings UI: tab-button-5 not found, aborting page creation.");
                return;
            }

            var tabParent = tabButtonTemplateObj.GetComponent<RectTransform>().parent;
            MainTabIndex = tabParent.childCount - 1;
            var tabButtonTemplate = tabParent.GetChild(tabParent.childCount - 1).GetComponent<RectTransform>();
            galacticButton = Object.Instantiate(tabButtonTemplate, tabLine, false);
            galacticButton.name = "tab-button-gs";
            galacticButton.anchoredPosition = new Vector2(galacticButton.anchoredPosition.x + 160, galacticButton.anchoredPosition.y);
            Object.Destroy(galacticButton.GetComponentInChildren<Localizer>());
            galacticButton.GetComponent<Button>().onClick.RemoveAllListeners();
            galacticButton.GetComponentInChildren<Text>().text = "Galactic Scale".Translate();
            galacticButton.GetComponent<Button>().onClick.AddListener(GalacticScaleTabClick);


            var detailsTemplateObj = GameObject.Find("Option Window/details/content-5");
            var detailsParentObj = GameObject.Find("Option Window/details");
            if (detailsTemplateObj == null || detailsParentObj == null)
            {
                Warn("GS settings UI: details template or parent not found, aborting page creation.");
                return;
            }

            var detailsTemplate = detailsTemplateObj.GetComponent<RectTransform>();
            details = Object.Instantiate(detailsTemplate, detailsParentObj.GetComponent<RectTransform>(), false);


            details.gameObject.SetActive(true);
            details.gameObject.name = "content-gs";

            // __instance.tabTweeners.AddItem(details.GetComponent<Tweener>());  
            var tabTweeners = __instance.tabTweeners;
            __instance.tabTweeners = tabTweeners.AddToArray(details.GetComponent<Tweener>());

            // _tabButtons.AddItem(galacticButton.GetComponent<UIButton>());
            var newTabButtons = __instance.tabButtons.AddToArray(galacticButton.GetComponent<UIButton>());
            __instance.tabButtons = newTabButtons;

            // _tabTexts.AddItem(galacticButton.GetComponentInChildren<Text>());
            var newTabTexts = __instance.tabTexts.AddToArray(galacticButton.GetComponentInChildren<Text>());
            __instance.tabTexts = newTabTexts;

            //DSP expects the same number of tabButtons and revertButtons. Otherwise will throw an IndexOutOfRange exception on exit.
            //See UIOptionWindow._OnRegEvent()
            var revertButtons = __instance.revertButtons;
            var revertButtonTransform = details.Find("revert-button");
            if (revertButtonTransform == null)
            {
                Warn("GS settings UI: revert-button not found, aborting page creation.");
                return;
            }

            var revertButton = revertButtonTransform.GetComponent<RectTransform>();
            revertButton.gameObject.SetActive(false); // Revert function not implemented, so hide for now.
            var newRevertButtons = revertButtons.AddToArray(revertButton.GetComponent<UIButton>());
            __instance.revertButtons = newRevertButtons;

            RectTransform languageCombo = null;
            if (__instance != null && __instance.languageComp != null)
            {
                languageCombo = __instance.languageComp.transform as RectTransform;
            }

            if (languageCombo == null)
            {
                languageCombo = details.Find("language")?.GetComponent<RectTransform>();
            }

            if (languageCombo == null)
            {
                Warn("GS settings UI: language row not found, aborting page creation.");
                return;
            }

            anchorX = languageCombo.anchoredPosition.x;
            anchorY = languageCombo.anchoredPosition.y;

            //Remove everything except for the placeholder revert button
            foreach (RectTransform child in details)
            {
                if (child != revertButton)
                {
                    Object.Destroy(child.gameObject);
                }
            }

            ImportCustomGeneratorOptions();
            CreateOptionsUI();
            CreateGeneratorTabs();
            // LoadPreferences();
            OptionsUIPostfix.Invoke();
        }

        private static void ImportCustomGeneratorOptions()
        {
            Config.Generate(0);
            for (var i = 0; i < GS2.Generators.Count; i++)
            {
                var pluginOptions = new List<GSUI>();
                //GS2.Log("IMPORT CUSTOM GENERATOR OPTIONS : " + GS2.generators[i].Name);
                if (GS2.Generators[i] is iConfigurableGenerator gen)
                    //GS2.Log(gen.Name + " is configurable"); 
                    for (var j = 0; j < gen.Options.Count; j++)
                        // (GSUI o in gen.Options) {
                        if (!(gen.Options[j] is GSUI))
                        {
                            Error($"Non UI Element Found in UI Element List for generator {gen.Name}");
                        }
                        else
                        {
                            var o = gen.Options[j];
                            //GS2.Warn(o.Label);
                            pluginOptions.Add(o);
                        }

                generatorPluginOptions.Add(pluginOptions);
            }
        }

        public static void CreateGeneratorTabs()
        {
            // Log("CreateGeneratorOptionsPostFix");

            var generatorNames = GS2.Generators.ConvertAll(iGen => { return iGen.Name; });
            // LogJson(generatorNames);
            for (var i = 0; i < generatorNames.Count; i++)
            {
                // Log($"Testing {i} {generatorNames[i]}. Is it {ActiveGenerator.Name}?");
                // if (generatorNames[i] == ActiveGenerator.Name)
                    // Log($"Testing {i} {generatorNames[i]}. Is it {Config.GeneratorID}?");
                if (generatorNames[i] == GetGeneratorByID(Config.GeneratorID).Name)
                {
                    // Log("Yes it is");
                    GeneratorIndex = i;
                    ActiveGenerator = GetGeneratorByID(Config.GeneratorID);
                }
            }
            // Log("Got this far");
        }

        private static void CreateOptionsUI()
        {
            var gsuipath = Path.Combine(Path.GetDirectoryName(Assembly.GetAssembly(typeof(GS2)).Location), "GSUI.dll");
            if (!File.Exists(gsuipath))
            {
                ShowMessage("Missing GSUI.DLL".Translate(), "Error".Translate(), "Ok".Translate());
                return;
            }

            Assembly.LoadFrom(gsuipath);
            var gsp = Bundle.LoadAsset<GameObject>("assets/gssettingspanel.prefab");
            GSSettingsPanel = Object.Instantiate(gsp, details, false).GetComponent<RectTransform>();
            GSSettingsPanel.gameObject.AddComponent<GSUILanguageWatcher>();
            GSSettingsPanel.GetComponent<ScrollRect>().scrollSensitivity = 10;
            var sp = Bundle.LoadAsset<GameObject>("SettingsPanel");

            SettingsPanel = GSSettingsPanel.GetComponentInChildren<GSUIPanel>();
            FixTemplateColors(SettingsPanel?.templates);
            FixTemplateColors(sp?.GetComponentInChildren<GSUIPanel>(true)?.templates);
            options.AddRange(Config.Options);

            // Add UI Elements for Plugins
            for (var i = 0; i < Plugins.Count; i++)
            {
                Warn($"Loading Plugin #{i} {Plugins[i].Name}");
                var plugin = Plugins[i];
                var group = GSUI.Group(plugin.Name, plugin.Options, plugin.Description, true, true, o =>
                {
                    plugin.Enabled = o;
                    // var x = plugin.Export();
                    //Warn(plugin.Enabled.ToString());
                });
                UnityAction postfix = () =>
                {
                    //Warn($"Setting {plugin.Enabled}");
                    group.Set(plugin.Enabled);
                    plugin.Enabled = plugin.Enabled;
                };
                OptionsUIPostfix.AddListener(postfix);
                options.Add(GSUI.Spacer());
                options.Add(group);
                options.Add(GSUI.Spacer());
            }


            var currentGenIndex = GetCurrentGeneratorIndex();
            var scrollContentRect = SettingsPanel.transform.parent.GetComponent<RectTransform>();
            for (var i = 0; i < generatorPluginOptions.Count; i++)
            {
                //for each canvas
                var canvas = Object.Instantiate(sp, scrollContentRect, false).GetComponent<RectTransform>();

                
                GeneratorCanvases.Add(canvas);
                canvas.name = "generatorCanvas-" + GS2.Generators[i].Name;
                canvas.anchoredPosition = new Vector2(500, anchorY);
                if (currentGenIndex == i)
                {
                    // GS2.Log($"Setting canvas {i} active {canvas.name} currentGenindes:{currentGenIndex}");
                    canvas.gameObject.SetActive(true);
                    Canvas.ForceUpdateCanvases();
                }
                else
                {
                    canvas.gameObject.SetActive(false);
                }
                Canvas.ForceUpdateCanvases();
                // GS2.Log($"Creating Generator Plugin UIElements for {i}");
                AddGeneratorPluginUIElements(canvas, i, GS2.Generators[i].Name);
            }

            // Warn("Creating Main Settings");
            for (var i = 0; i < options.Count; i++) // Main Settings
                // GS2.Warn($"Creating {options[i].Label}");
                CreateUIElement(options[i], SettingsPanel.contents);
        }

        private static void ProcessListContents(GSUIList parentList, GSUI group)
        {
            var config = (GSUIGroupConfig)group.Data;
            foreach (var option in config.options) CreateUIElement(option, parentList);
        }


        /// Iterate through all the plugins that have elements to add to the UI, add them,// then add their postfixes to the event listener
        private static void AddGeneratorPluginUIElements(RectTransform canvas, int genIndex, string name = "-")
        {
            // GS2.Log("AddGeneratorPluginUIElements: " + GS2.Generators[genIndex].Name);
            var generatorPluginOption = generatorPluginOptions[genIndex];
            // GS2.Log(GS2.Generators[genIndex].Name + " option count = " + generatorPluginOption.Count);
            var list = canvas.GetComponentInChildren<GSUIPanel>().contents;
            CreateUIElement(GSUI.Header(name),list);
            for (var i = 0; i < generatorPluginOption.Count; i++)
            {
                var option = generatorPluginOption[i];
                CreateUIElement(option, list);
            }
        }

        private static void CreateUIElement(GSUI option, GSUIList list)
        {
            switch (option.Type)
            {
                case "Group":
                    if (option.callback == null)
                    {
                        // GS2.Log($"Adding normal list {option.Label}");
                        var newlist = list.AddList();
                        option.RectTransform = newlist.GetComponent<RectTransform>();
                        newlist.Initialize(option);
                        ProcessListContents(newlist, option);
                    }
                    else
                    {
                        // GS2.Log($"Adding toggle list {option.Label}");
                        var newlist = list.AddToggleList();
                        option.RectTransform = newlist.GetComponent<RectTransform>();
                        newlist.Initialize(option);
                        ProcessListContents(newlist, option);
                    }

                    break;
                case "Combobox":
                    var dropdown = list.AddDropdown();
                    option.RectTransform = dropdown.GetComponent<RectTransform>();
                    dropdown.initialize(option);
                    break;
                case "Selector":
                    var selector = list.AddSelector();
                    option.RectTransform = selector.GetComponent<RectTransform>();
                    selector.initialize(option);
                    break;
                case "Input":
                    var input = list.AddInput();
                    option.RectTransform = input.GetComponent<RectTransform>();
                    input.initialize(option);
                    break;
                case "Button":
                    var button = list.AddButton();
                    option.RectTransform = button.GetComponent<RectTransform>();
                    button.initialize(option);
                    break;
                case "Checkbox":
                    var toggle = list.AddToggle();
                    option.RectTransform = toggle.GetComponent<RectTransform>();
                    toggle.initialize(option);
                    break;
                case "Slider":
                    var slider = list.AddSlider();
                    option.RectTransform = slider.GetComponent<RectTransform>();
                    slider.initialize(option);
                    break;
                case "RangeSlider":
                    var rslider = list.AddRangeSlider();
                    option.RectTransform = rslider.GetComponent<RectTransform>();
                    rslider.initialize(option);
                    break;
                case "Header":
                    var header = list.AddHeader();
                    option.RectTransform = header.GetComponent<RectTransform>();
                    header.initialize(option);
                    break;
                case "Spacer":
                    var spacer = list.AddSpacer();
                    option.RectTransform = spacer;
                    break;
                case "Separator":
                    var separator = list.AddSeparator();
                    option.RectTransform = separator;
                    break;
                default:
                    Warn($"Couldn't create option {option.Label}");
                    break;
            }

            LocalizeUIElement(option);
            if (option.postfix != null) OptionsUIPostfix.AddListener(new UnityAction(option.postfix));
        }

        private static void FixTemplateColors(GSUITemplates templates)
        {
            if (templates == null) return;
            GSUITemplate[] all =
            {
                templates.list, templates.button, templates.rangeslider, templates.slider,
                templates.dropdown, templates.header, templates.togglelist, templates.spacer,
                templates.separator, templates.toggle, templates.input, templates.selector
            };
            foreach (var t in all)
                if (t != null) FixSelectableColors(t.transform);
        }

        private static void FixSelectableColors(Transform root)
        {
            if (root == null) return;
            foreach (var selectable in root.GetComponentsInChildren<Selectable>(true))
            {
                var c = selectable.colors;
                var normal = c.normalColor;
                var changed = false;
                if (IsWashedOutWhite(c.selectedColor, normal))
                {
                    c.selectedColor = DeriveDarkStateColor(normal, 1.25f, 0.15f);
                    changed = true;
                }
                if (IsWashedOutWhite(c.highlightedColor, normal))
                {
                    c.highlightedColor = DeriveDarkStateColor(normal, 1.20f, 0.12f);
                    changed = true;
                }
                if (IsWashedOutWhite(c.pressedColor, normal))
                {
                    c.pressedColor = DeriveDarkStateColor(normal, 0.85f, 0.18f);
                    changed = true;
                }
                if (changed) selectable.colors = c;

                if (selectable is Dropdown dropdown && dropdown.template != null)
                {
                    foreach (var itemToggle in dropdown.template.GetComponentsInChildren<UnityEngine.UI.Toggle>(true))
                    {
                        var ic = itemToggle.colors;
                        ic.highlightedColor = new Color(0.24f, 0.48f, 0.62f, 0.90f);
                        ic.selectedColor = new Color(0.22f, 0.44f, 0.58f, 0.90f);
                        ic.pressedColor = new Color(0.18f, 0.36f, 0.48f, 0.95f);
                        itemToggle.colors = ic;
                    }
                }

                if (selectable is InputField input)
                {
                    var sc = input.selectionColor;
                    if (sc.a > 0.8f && (sc.r * 0.299f + sc.g * 0.587f + sc.b * 0.114f) > 0.70f)
                        input.selectionColor = new Color(0.24f, 0.52f, 0.82f, 0.45f);
                    input.customCaretColor = true;
                    input.caretColor = Color.white;
                    if (input.caretWidth < 2) input.caretWidth = 2;
                    if (input.caretBlinkRate <= 0f) input.caretBlinkRate = 0.85f;
                }
            }
        }

        private static bool IsWashedOutWhite(Color stateColor, Color normalColor)
        {
            var normalLum = normalColor.r * 0.299f + normalColor.g * 0.587f + normalColor.b * 0.114f;
            var stateLum = stateColor.r * 0.299f + stateColor.g * 0.587f + stateColor.b * 0.114f;
            return stateLum > 0.70f && (normalLum < 0.65f || normalColor.a < 0.7f);
        }

        private static Color DeriveDarkStateColor(Color normal, float rgbScale, float alphaBoost)
        {
            return new Color(
                Mathf.Clamp01(normal.r * rgbScale + (rgbScale > 1f ? 0.06f : 0f)),
                Mathf.Clamp01(normal.g * rgbScale + (rgbScale > 1f ? 0.08f : 0f)),
                Mathf.Clamp01(normal.b * rgbScale + (rgbScale > 1f ? 0.10f : 0f)),
                Mathf.Clamp01(normal.a + alphaBoost));
        }

        private static void LocalizeUIElement(GSUI option)
        {
            if (option.RectTransform == null) return;
            var label = option.Label.Translate();
            var hint = option.Hint.Translate();
            switch (option.Type)
            {
                case "Group":
                    var group = option.RectTransform.GetComponent<GSUIList>();
                    group.Label = label;
                    group.Hint = hint;
                    break;
                case "Combobox":
                    var dropdown = option.RectTransform.GetComponent<GSUIDropdown>();
                    dropdown.Label = label;
                    dropdown.Hint = hint;
                    if (option.Data is List<string> choices)
                    {
                        var selected = dropdown._dropdown.value;
                        dropdown.Items = choices.ConvertAll(Localization.Translate);
                        dropdown._dropdown.SetValueWithoutNotify(selected);
                        dropdown._dropdown.RefreshShownValue();
                    }
                    break;
                case "Selector":
                    var selector = option.RectTransform.GetComponent<GSUISelector>();
                    selector.Label = label;
                    selector.Hint = hint;
                    if (selector.Items != null && selector.index >= 0 && selector.index < selector.Items.Count)
                        selector._itemText.text = selector.Items[selector.index].Translate();
                    break;
                case "Input":
                    var input = option.RectTransform.GetComponent<GSUIInput>();
                    input.Label = label;
                    input.Hint = hint;
                    break;
                case "Button":
                    var button = option.RectTransform.GetComponent<GSUIButton>();
                    button.Label = label;
                    button.Hint = hint;
                    if (option.Data is string caption) button.Caption = caption.Translate();
                    break;
                case "Checkbox":
                    var toggle = option.RectTransform.GetComponent<GSUIToggle>();
                    toggle.Label = label;
                    toggle.Hint = hint;
                    break;
                case "Slider":
                    var slider = option.RectTransform.GetComponent<GSUISlider>();
                    slider.Label = label;
                    slider.Hint = hint;
                    if (slider.negativeLabel != "" && slider.Value < 0)
                        slider._valueText.text = slider.negativeLabel.Translate();
                    else
                        slider.RefreshValueText();
                    break;
                case "RangeSlider":
                    var range = option.RectTransform.GetComponent<GSUIRangeSlider>();
                    range.Label = label;
                    range.Hint = hint;
                    break;
                case "Header":
                    var header = option.RectTransform.GetComponent<GSUIHeader>();
                    header.Label = label;
                    header.Hint = hint;
                    break;
            }
        }

        public static void RefreshLocalization()
        {
            if (galacticButton != null)
                galacticButton.GetComponentInChildren<Text>().text = "Galactic Scale".Translate();
            foreach (var option in options) RefreshOption(option);
            foreach (var generatorOptions in generatorPluginOptions)
                foreach (var option in generatorOptions) RefreshOption(option);
            for (var i = 0; i < GeneratorCanvases.Count && i < GS2.Generators.Count; i++)
            {
                var header = GeneratorCanvases[i].GetComponentInChildren<GSUIHeader>(true);
                if (header != null) header.Label = GS2.Generators[i].Name.Translate();
            }
        }

        private static void RefreshOption(GSUI option)
        {
            LocalizeUIElement(option);
            if (option.Type != "Group" || !(option.Data is GSUIGroupConfig config)) return;
            foreach (var child in config.options) RefreshOption(child);
        }


        public static void GalacticScaleTabClick()
        {
            UIRoot.instance.optionWindow.SetTabIndex(MainTabIndex, false);
            details?.gameObject?.SetActive(true);
        }

        public static void DisableDetails()
        {
            details?.gameObject?.SetActive(false);
        }
    }
}
