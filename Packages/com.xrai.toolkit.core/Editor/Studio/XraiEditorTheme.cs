using UnityEditor;
using UnityEngine;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Studio.Editor
{
    public enum EditorThemeMode
    {
        NeutralSlate = 0,
        GraphiteBlue = 1,
        UnityLight = 2,
        FollowUnityEditor = 3
    }

    public sealed class EditorThemePalette
    {
        public Color MainCanvas;
        public Color PanelBackground;
        public Color NodeSurface;
        public Color ElevatedSurface;
        public Color HoverSurface;
        public Color ActiveSurface;
        public Color InputBackground;
        public Color StandardBorder;
        public Color SubtleDivider;
        public Color PrimaryText;
        public Color SecondaryText;
        public Color DisabledText;
        public Color PrimaryAccent;
        public Color SelectionOutline;
        public Color Success;
        public Color Warning;
        public Color Error;
        public Color Info;
        public Color GridDot;
        public bool IsLight;
    }

    /// <summary>
    /// Centralized XR AI Studio editor theme and semantic color token registry.
    /// </summary>
    public static class XraiEditorTheme
    {
        public const string ThemePrefKey = "XRAI_V2_EditorThemeMode";

        public static EditorThemeMode SelectedMode
        {
            get => (EditorThemeMode)EditorPrefs.GetInt(ThemePrefKey, (int)EditorThemeMode.NeutralSlate);
            set => EditorPrefs.SetInt(ThemePrefKey, (int)value);
        }

        public static EditorThemeMode ResolvedMode
        {
            get
            {
                EditorThemeMode m = SelectedMode;
                if (m == EditorThemeMode.FollowUnityEditor)
                    return EditorGUIUtility.isProSkin ? EditorThemeMode.NeutralSlate : EditorThemeMode.UnityLight;
                return m;
            }
        }

        public static EditorThemePalette Current => GetPalette(ResolvedMode);

        public static EditorThemePalette GetPalette(EditorThemeMode mode)
        {
            if (mode == EditorThemeMode.FollowUnityEditor)
                mode = EditorGUIUtility.isProSkin ? EditorThemeMode.NeutralSlate : EditorThemeMode.UnityLight;

            if (mode == EditorThemeMode.GraphiteBlue)
            {
                return new EditorThemePalette
                {
                    MainCanvas = Hex("#181A1E"),
                    PanelBackground = Hex("#202329"),
                    NodeSurface = Hex("#292D34"),
                    ElevatedSurface = Hex("#2D323B"),
                    HoverSurface = Hex("#323740"),
                    ActiveSurface = Hex("#383E47"),
                    InputBackground = Hex("#15171B"),
                    StandardBorder = Hex("#383E47"),
                    SubtleDivider = Hex("#2C313A"),
                    PrimaryText = Hex("#E1E5EB"),
                    SecondaryText = Hex("#929BA8"),
                    DisabledText = Hex("#626A75"),
                    PrimaryAccent = Hex("#5794F2"),
                    SelectionOutline = Hex("#5794F2"),
                    Success = Hex("#65A99A"),
                    Warning = Hex("#D4AA65"),
                    Error = Hex("#D96C75"),
                    Info = Hex("#7E9FC5"),
                    GridDot = new Color(0.220f, 0.243f, 0.278f, 0.75f),
                    IsLight = false
                };
            }

            if (mode == EditorThemeMode.UnityLight)
            {
                return new EditorThemePalette
                {
                    MainCanvas = Hex("#EAEAEA"),
                    PanelBackground = Hex("#DCDCDC"),
                    NodeSurface = Hex("#F5F5F5"),
                    ElevatedSurface = Hex("#FFFFFF"),
                    HoverSurface = Hex("#E2E6EC"),
                    ActiveSurface = Hex("#D4DCE8"),
                    InputBackground = Hex("#FFFFFF"),
                    StandardBorder = Hex("#BDBDBD"),
                    SubtleDivider = Hex("#CFCFCF"),
                    PrimaryText = Hex("#1F1F1F"),
                    SecondaryText = Hex("#595959"),
                    DisabledText = Hex("#8C8C8C"),
                    PrimaryAccent = Hex("#2E6BE6"),
                    SelectionOutline = Hex("#2E6BE6"),
                    Success = Hex("#2B7A67"),
                    Warning = Hex("#9C6B19"),
                    Error = Hex("#B83B45"),
                    Info = Hex("#35689C"),
                    GridDot = new Color(0.68f, 0.68f, 0.68f, 0.8f),
                    IsLight = true
                };
            }

            // Default: Neutral Slate
            return new EditorThemePalette
            {
                MainCanvas = Hex("#181818"),
                PanelBackground = Hex("#222222"),
                NodeSurface = Hex("#2C2C2C"),
                ElevatedSurface = Hex("#303030"),
                HoverSurface = Hex("#353535"),
                ActiveSurface = Hex("#383838"),
                InputBackground = Hex("#1C1C1C"),
                StandardBorder = Hex("#404040"),
                SubtleDivider = Hex("#333333"),
                PrimaryText = Hex("#E5E5E5"),
                SecondaryText = Hex("#A6A6A6"),
                DisabledText = Hex("#707070"),
                PrimaryAccent = Hex("#A3B5CB"),
                SelectionOutline = Hex("#8EAACB"),
                Success = Hex("#65A99A"),
                Warning = Hex("#D4AA65"),
                Error = Hex("#D96C75"),
                Info = Hex("#7E9FC5"),
                GridDot = new Color(0.251f, 0.251f, 0.251f, 0.75f),
                IsLight = false
            };
        }

        public static Color GetCategoryAccent(string nodeType, ComponentCategory category)
        {
            if (nodeType == "rag") return Hex("#C4AA76");
            if (nodeType == "scene_context") return Hex("#79AEB9");
            if (nodeType == "memory") return Hex("#B49BC8");

            switch (category)
            {
                case ComponentCategory.Input: return Hex("#6D9FE4");
                case ComponentCategory.Intelligence: return Hex("#AA96D5");
                case ComponentCategory.ControlFlow: return Hex("#A7ADB8");
                case ComponentCategory.Output: return Hex("#65A99A");
                default: return Hex("#8CAAC5");
            }
        }

        public static Color GetPortColor(PortDataType dt)
        {
            switch (dt)
            {
                case PortDataType.Text: return Hex("#6D9FE4");
                case PortDataType.Audio: return Hex("#D4AA65");
                case PortDataType.Response:
                case PortDataType.StructuredData:
                case PortDataType.SystemPrompt: return Hex("#AA96D5");
                case PortDataType.Evidence: return Hex("#65A99A");
                case PortDataType.Context: return Hex("#79AEB9");
                case PortDataType.Memory: return Hex("#B49BC8");
                case PortDataType.Execution: return Hex("#C9CDD4");
                case PortDataType.Boolean: return Hex("#D28B9A");
                case PortDataType.Numeric: return Hex("#8CAAC5");
                case PortDataType.ObjectRef: return Hex("#89B5B0");
                case PortDataType.ValidatedAction: return Hex("#A6B88A");
                case PortDataType.Error: return Hex("#D96C75");
                default: return Hex("#A3B5CB");
            }
        }

        public static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.gray;
        }
    }
}
