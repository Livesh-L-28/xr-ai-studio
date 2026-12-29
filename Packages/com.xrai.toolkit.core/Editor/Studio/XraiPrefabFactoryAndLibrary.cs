using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime.Workflow;
using UnityEngine.UIElements;
using Button = UnityEngine.UI.Button;
using Image = UnityEngine.UI.Image;

namespace XRAI.Toolkit.Studio.Editor
{
    public static class XraiPrefabFactory
    {
        public const string PackagePrefabFolder = "Packages/com.xrai.toolkit.core/Prefabs";
        public const string GeneratedPrefabFolder = "Assets/XRAI/GeneratedPrefabs";

        public static readonly (string TypeId, string FileName, string Title, string Description)[] PrefabSpecs =
        {
            ("ui_voice_orb", "Voice_Orb.prefab", "Voice Orb", "Animated runtime Voice Orb bound to AiVoiceOrbUi."),
            ("ui_mic_button", "Microphone_Button.prefab", "Microphone Button", "Push-to-talk Microphone capture button."),
            ("ui_audio_waveform", "Audio_Waveform.prefab", "Audio Waveform", "Audio input level indicator bar."),
            ("ui_chat_panel", "Chat_Panel.prefab", "Chat Panel", "Full scrollable AI Chat Panel with Send/Stop/Clear/Copy."),
            ("ui_floating_assistant", "Floating_Assistant.prefab", "Floating Assistant", "Compact floating assistant panel for Screen or World space."),
            ("ui_chat_bubble", "Chat_Bubble.prefab", "Chat Bubble", "Styled individual message bubble."),
            ("ui_object_highlight", "Object_Highlight.prefab", "Object Highlight", "UI target highlight frame bound to AiObjectHighlighter."),
            ("ui_spatial_tooltip", "Spatial_Tooltip.prefab", "Spatial Tooltip", "World/Screen spatial tooltip card."),
            ("ui_training_panel", "Training_Panel.prefab", "Training Panel", "Guided training HUD with Evaluator & Action Controller."),
            ("ui_audio_player", "Audio_Player.prefab", "Audio Player", "TTS audio synthesis & playback bar."),
            ("ui_loading_indicator", "Loading_Indicator.prefab", "Loading Indicator", "AI processing indicator badge."),
            ("ui_status_indicator", "Status_Indicator.prefab", "Status Indicator", "Connection and runtime status pill.")
        };

        public static string GetPrefabAssetPath(string typeId)
        {
            var spec = PrefabSpecs.FirstOrDefault(s => s.TypeId == typeId);
            if (string.IsNullOrEmpty(spec.FileName)) return string.Empty;
            string generated = $"{GeneratedPrefabFolder}/{spec.FileName}";
            return AssetDatabase.LoadAssetAtPath<GameObject>(generated) != null
                ? generated : $"{PackagePrefabFolder}/{spec.FileName}";
        }

        [MenuItem("Tools/XR AI Toolkit/Rebuild 12 UI Prefabs", priority = 30)]
        public static void EnsureAllPrefabsExist()
        {
            string fullDir = Path.GetFullPath(GeneratedPrefabFolder);
            if (!Directory.Exists(fullDir)) Directory.CreateDirectory(fullDir);

            foreach (var spec in PrefabSpecs)
            {
                string assetPath = $"{GeneratedPrefabFolder}/{spec.FileName}";
                GameObject built = BuildStyledPrefabRoot(spec.TypeId, spec.Title);
                PrefabUtility.SaveAsPrefabAsset(built, assetPath);
                UnityEngine.Object.DestroyImmediate(built);
            }
            AssetDatabase.Refresh();
        }

        public static GameObject AddPrefabToActiveScene(string typeId, bool worldSpace = false)
        {
            string assetPath = GetPrefabAssetPath(typeId);
            if (string.IsNullOrEmpty(assetPath)) return null;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
            {
                EnsureAllPrefabsExist();
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            }
            if (prefab == null) return null;

            Canvas canvas = EnsureSingleCanvas(worldSpace);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, canvas.transform);
            Undo.RegisterCreatedObjectUndo(instance, $"Add {prefab.name}");
            Selection.activeGameObject = instance;
            return instance;
        }

        public static Canvas EnsureSingleCanvas(bool worldSpace)
        {
            Canvas existing = UnityEngine.Object.FindFirstObjectByType<Canvas>();
            if (existing != null)
            {
                EnsureSingleEventSystem();
                return existing;
            }

            var canvasGo = new GameObject("XRAI_Canvas");
            Undo.RegisterCreatedObjectUndo(canvasGo, "Create XRAI_Canvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = worldSpace ? RenderMode.WorldSpace : RenderMode.ScreenSpaceOverlay;
            if (worldSpace)
            {
                var rt = canvasGo.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(1200f, 800f);
                rt.localScale = Vector3.one * 0.002f;
                rt.position = new Vector3(0f, 1.5f, 2f);
            }
            canvasGo.AddComponent<CanvasScaler>();
            canvasGo.AddComponent<GraphicRaycaster>();
            EnsureSingleEventSystem();
            return canvas;
        }

        private static void EnsureSingleEventSystem()
        {
            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem");
            Undo.RegisterCreatedObjectUndo(es, "Create EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        private static GameObject BuildStyledPrefabRoot(string typeId, string title)
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root = new GameObject(title.Replace(" ", "_"));
            var rt = root.AddComponent<RectTransform>();
            rt.sizeDelta = typeId == "ui_chat_panel" || typeId == "ui_floating_assistant"
                ? new Vector2(460f, 340f)
                : new Vector2(280f, 120f);
            var bg = root.AddComponent<Image>();
            bg.color = new Color(0.133f, 0.133f, 0.133f, 0.96f); // Neutral Slate #222222

            if (typeId == "ui_chat_panel" || typeId == "ui_floating_assistant")
            {
                var ai = root.AddComponent<AiAssistantComponent>();
                root.AddComponent<AiMemoryComponent>();
                var panelUi = root.AddComponent<AiChatPanelUi>();

                var titleTxt = CreateText(root.transform, "Title", title, font, 14, FontStyle.Bold, new Color(0.898f, 0.898f, 0.898f));
                SetAnchors(titleTxt.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(12, -32), new Vector2(-12, -8));

                var historyTxt = CreateText(root.transform, "History", "Ready. Ask a question below.", font, 12, FontStyle.Normal, new Color(0.898f, 0.898f, 0.898f));
                historyTxt.alignment = TextAnchor.UpperLeft;
                SetAnchors(historyTxt.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 80), new Vector2(-12, -38));

                var statusTxt = CreateText(root.transform, "Status", "Idle", font, 11, FontStyle.Normal, new Color(0.651f, 0.651f, 0.651f));
                SetAnchors(statusTxt.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(12, 52), new Vector2(-12, 72));

                InputField input = CreateInput(root.transform, "Input", font);
                SetAnchors(input.GetComponent<RectTransform>(), new Vector2(0, 0), new Vector2(1, 0), new Vector2(12, 12), new Vector2(-190, 46));

                Button sendBtn = CreateButton(root.transform, "SendButton", "Send", font, new Color(0.220f, 0.247f, 0.282f));
                SetAnchors(sendBtn.GetComponent<RectTransform>(), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-182, 12), new Vector2(-124, 46));

                Button stopBtn = CreateButton(root.transform, "StopButton", "Stop", font, new Color(0.28f, 0.18f, 0.19f));
                SetAnchors(stopBtn.GetComponent<RectTransform>(), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-118, 12), new Vector2(-66, 46));

                Button copyBtn = CreateButton(root.transform, "CopyButton", "Copy", font, new Color(0.173f, 0.173f, 0.173f));
                SetAnchors(copyBtn.GetComponent<RectTransform>(), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-60, 12), new Vector2(-12, 46));

                panelUi.Bind(ai, input, historyTxt, statusTxt, sendBtn, stopBtn, null, copyBtn);
            }
            else if (typeId == "ui_voice_orb")
            {
                rt.sizeDelta = new Vector2(160f, 160f);
                bg.color = new Color(0.235f, 0.255f, 0.286f, 1f); // Neutral Slate orb
                var mic = root.AddComponent<AiMicrophoneRecorder>();
                var ai = root.AddComponent<AiAssistantComponent>();
                root.AddComponent<AudioSource>();
                var tts = root.AddComponent<AiVoiceOutputComponent>();
                var orb = root.AddComponent<AiVoiceOrbUi>();
                var lbl = CreateText(root.transform, "StateLabel", "Idle", font, 14, FontStyle.Bold, Color.white);
                lbl.alignment = TextAnchor.MiddleCenter;
                SetAnchors(lbl.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                orb.Bind(bg, lbl, mic, ai, tts);
            }
            else if (typeId == "ui_mic_button")
            {
                rt.sizeDelta = new Vector2(180f, 48f);
                var mic = root.AddComponent<AiMicrophoneRecorder>();
                var btn = root.AddComponent<Button>();
                UnityEventTools.AddVoidPersistentListener(btn.onClick, mic.ToggleRecording);
                var lbl = CreateText(root.transform, "Label", "Push to Talk", font, 13, FontStyle.Bold, Color.white);
                lbl.alignment = TextAnchor.MiddleCenter;
                SetAnchors(lbl.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            }
            else
            {
                if (typeId == "ui_training_panel")
                {
                    root.AddComponent<AiEvaluatorComponent>();
                    root.AddComponent<AiActionControllerComponent>();
                }
                else if (typeId == "ui_audio_player")
                {
                    var src = root.AddComponent<AudioSource>();
                    var v = root.AddComponent<AiVoiceOutputComponent>();
                    v.Bind(src);
                }
                else if (typeId == "ui_object_highlight")
                {
                    root.AddComponent<AiObjectHighlighter>();
                }
                var lbl = CreateText(root.transform, "Label", title, font, 13, FontStyle.Bold, new Color(0.886f, 0.910f, 0.941f));
                lbl.alignment = TextAnchor.MiddleCenter;
                SetAnchors(lbl.rectTransform, Vector2.zero, Vector2.one, new Vector2(8, 8), new Vector2(-8, -8));
            }
            return root;
        }

        private static Text CreateText(Transform parent, string name, string text, Font font, int size, FontStyle style, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = font;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            return t;
        }

        private static InputField CreateInput(Transform parent, string name, Font font)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = new Color(0.075f, 0.082f, 0.106f, 1f); // #13151B
            var txt = CreateText(go.transform, "Text", "", font, 12, FontStyle.Normal, new Color(0.886f, 0.910f, 0.941f));
            SetAnchors(txt.rectTransform, Vector2.zero, Vector2.one, new Vector2(6, 4), new Vector2(-6, -4));
            var field = go.AddComponent<InputField>();
            field.textComponent = txt;
            return field;
        }

        private static Button CreateButton(Transform parent, string name, string label, Font font, Color bgColor)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = bgColor;
            var btn = go.AddComponent<Button>();
            var t = CreateText(go.transform, "Label", label, font, 11, FontStyle.Bold, Color.white);
            t.alignment = TextAnchor.MiddleCenter;
            SetAnchors(t.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            return btn;
        }

        private static void SetAnchors(RectTransform rt, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }
    }

    public sealed class XraiPrefabLibraryWindow : EditorWindow
    {
        private string _search = string.Empty;
        private bool _worldSpace = false;
        private ScrollView _gridScroll;

        [MenuItem("Tools/XR AI Toolkit/UI Prefab Library", priority = 20)]
        public static void ShowWindow()
        {
            XraiPrefabLibraryWindow win = GetWindow<XraiPrefabLibraryWindow>("UI Prefab Library");
            win.minSize = new Vector2(640f, 440f);
        }

        private void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.Clear();
            root.style.backgroundColor = new Color(0.075f, 0.082f, 0.106f);
            root.style.paddingLeft = 12;
            root.style.paddingRight = 12;
            root.style.paddingTop = 10;
            root.style.paddingBottom = 10;

            var topBar = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginBottom = 10 } };
            var title = new UnityEngine.UIElements.Label("UI Prefab Library") { style = { fontSize = 15, unityFontStyleAndWeight = FontStyle.Bold, color = new Color(0.886f, 0.910f, 0.941f), marginRight = 12 } };
            topBar.Add(title);

            var search = new UnityEngine.UIElements.TextField { value = _search };
            search.textEdition.placeholder = "Search prefabs...";
            search.style.flexGrow = 1;
            search.RegisterValueChangedCallback(e => { _search = e.newValue ?? string.Empty; RebuildGrid(); });
            topBar.Add(search);

            var wsToggle = new UnityEngine.UIElements.Toggle("World Space Canvas") { value = _worldSpace, style = { marginLeft = 10, color = new Color(0.886f, 0.910f, 0.941f) } };
            wsToggle.RegisterValueChangedCallback(e => _worldSpace = e.newValue);
            topBar.Add(wsToggle);

            var rebuildBtn = new UnityEngine.UIElements.Button(() => { XraiPrefabFactory.EnsureAllPrefabsExist(); RebuildGrid(); }) { text = "Rebuild Assets" };
            rebuildBtn.style.marginLeft = 8;
            topBar.Add(rebuildBtn);

            root.Add(topBar);

            _gridScroll = new ScrollView { style = { flexGrow = 1 } };
            root.Add(_gridScroll);
            RebuildGrid();
        }

        private void RebuildGrid()
        {
            _gridScroll.Clear();
            var container = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap } };
            string q = (_search ?? string.Empty).Trim().ToLowerInvariant();

            foreach (var spec in XraiPrefabFactory.PrefabSpecs)
            {
                if (!string.IsNullOrEmpty(q) && !spec.Title.ToLowerInvariant().Contains(q) && !spec.Description.ToLowerInvariant().Contains(q))
                    continue;

                EditorThemePalette pal = XraiEditorTheme.Current;
                var card = new VisualElement
                {
                    style =
                    {
                        width = 210,
                        paddingLeft = 10, paddingRight = 10, paddingTop = 10, paddingBottom = 10,
                        marginRight = 8, marginBottom = 8,
                        backgroundColor = pal.PanelBackground,
                        borderTopWidth = 1, borderBottomWidth = 1, borderLeftWidth = 1, borderRightWidth = 1,
                        borderTopColor = pal.StandardBorder,
                        borderBottomColor = pal.StandardBorder,
                        borderLeftColor = pal.StandardBorder,
                        borderRightColor = pal.StandardBorder,
                        borderTopLeftRadius = 4, borderTopRightRadius = 4, borderBottomLeftRadius = 4, borderBottomRightRadius = 4
                    }
                };

                var hdr = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginBottom = 6 } };
                hdr.Add(XraiVectorIcons.CreateComponentIcon(spec.TypeId, pal.PrimaryAccent, 18f));
                var nameLbl = new UnityEngine.UIElements.Label(spec.Title) { style = { marginLeft = 8, fontSize = 13, unityFontStyleAndWeight = FontStyle.Bold, color = pal.PrimaryText } };
                hdr.Add(nameLbl);
                card.Add(hdr);

                var descLbl = new UnityEngine.UIElements.Label(spec.Description) { style = { fontSize = 11, color = pal.SecondaryText, whiteSpace = WhiteSpace.Normal, flexGrow = 1, marginBottom = 8 } };
                card.Add(descLbl);

                var addBtn = new UnityEngine.UIElements.Button(() => XraiPrefabFactory.AddPrefabToActiveScene(spec.TypeId, _worldSpace))
                {
                    text = "Add to Scene"
                };
                addBtn.style.backgroundColor = pal.ActiveSurface;
                addBtn.style.color = pal.PrimaryText;
                addBtn.style.borderTopColor = pal.SelectionOutline;
                addBtn.style.borderBottomColor = pal.SelectionOutline;
                addBtn.style.borderLeftColor = pal.SelectionOutline;
                addBtn.style.borderRightColor = pal.SelectionOutline;
                card.Add(addBtn);

                container.Add(card);
            }
            _gridScroll.Add(container);
        }
    }
}
