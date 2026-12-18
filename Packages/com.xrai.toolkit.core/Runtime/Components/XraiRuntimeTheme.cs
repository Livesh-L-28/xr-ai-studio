using UnityEngine;

namespace XRAI.Toolkit.Components
{
    /// <summary>
    /// Standalone runtime theme ScriptableObject for customizing UI Prefabs
    /// independently per assistant (zero editor dependencies).
    /// </summary>
    [CreateAssetMenu(fileName = "XraiRuntimeTheme", menuName = "XR AI Toolkit/Runtime Theme", order = 20)]
    public sealed class XraiRuntimeTheme : ScriptableObject
    {
        [Header("Core Surfaces")]
        public Color panelBackground = new Color(0.133f, 0.133f, 0.133f, 0.96f);   // #222222
        public Color surfaceColor = new Color(0.173f, 0.173f, 0.173f, 1f);         // #2C2C2C
        public Color inputBackground = new Color(0.110f, 0.110f, 0.110f, 1f);      // #1C1C1C
        public Color borderColor = new Color(0.251f, 0.251f, 0.251f, 1f);          // #404040

        [Header("Typography & Accents")]
        public Color primaryAccent = new Color(0.639f, 0.710f, 0.796f, 1f);        // #A3B5CB
        public Color primaryText = new Color(0.898f, 0.898f, 0.898f, 1f);          // #E5E5E5
        public Color secondaryText = new Color(0.651f, 0.651f, 0.651f, 1f);        // #A6A6A6
        public Font font;
        public int baseFontSize = 12;

        [Header("Conversation Bubbles")]
        public Color userMessageColor = new Color(0.220f, 0.247f, 0.282f, 1f);     // muted slate-blue
        public Color assistantMessageColor = new Color(0.173f, 0.173f, 0.173f, 1f);// #2C2C2C

        [Header("Status Colors")]
        public Color successColor = new Color(0.396f, 0.663f, 0.604f, 1f);         // #65A99A
        public Color warningColor = new Color(0.831f, 0.667f, 0.396f, 1f);         // #D4AA65
        public Color errorColor = new Color(0.851f, 0.424f, 0.459f, 1f);           // #D96C75

        [Header("Voice Orb, Waveform & Highlight")]
        public Color voiceOrbIdleColor = new Color(0.235f, 0.255f, 0.286f, 1f);
        public Color voiceOrbListeningColor = new Color(0.396f, 0.663f, 0.604f, 1f);
        public Color voiceOrbProcessingColor = new Color(0.639f, 0.710f, 0.796f, 1f);
        public Color voiceOrbSpeakingColor = new Color(0.427f, 0.624f, 0.894f, 1f);
        public Color waveformColor = new Color(0.639f, 0.710f, 0.796f, 1f);
        public Color highlightColor = new Color(0.475f, 0.682f, 0.725f, 1f);       // #79AEB9
        public Color loadingColor = new Color(0.639f, 0.710f, 0.796f, 1f);

        public static XraiRuntimeTheme CreateNeutralSlatePreset()
        {
            return CreateInstance<XraiRuntimeTheme>();
        }

        public static XraiRuntimeTheme CreateGraphiteBluePreset()
        {
            var t = CreateInstance<XraiRuntimeTheme>();
            t.panelBackground = new Color(0.125f, 0.137f, 0.161f, 0.96f); // #202329
            t.surfaceColor = new Color(0.161f, 0.176f, 0.204f, 1f);      // #292D34
            t.borderColor = new Color(0.220f, 0.243f, 0.278f, 1f);       // #383E47
            t.primaryAccent = new Color(0.341f, 0.580f, 0.949f, 1f);     // #5794F2
            t.primaryText = new Color(0.882f, 0.898f, 0.922f, 1f);       // #E1E5EB
            t.secondaryText = new Color(0.573f, 0.608f, 0.659f, 1f);     // #929BA8
            return t;
        }
    }
}
