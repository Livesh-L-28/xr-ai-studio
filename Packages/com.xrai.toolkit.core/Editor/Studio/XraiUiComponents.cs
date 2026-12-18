using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace XRAI.Toolkit.Studio.Editor
{
    public enum BadgeTone
    {
        Neutral,
        Accent,
        Success,
        Warning,
        Error
    }

    /// <summary>
    /// Reusable UI Toolkit component factory for XR AI Studio (Stage 15.2 Design System).
    /// </summary>
    public static class XraiUiComponents
    {
        public static StyleSheet LoadTheme()
        {
            string[] guids = AssetDatabase.FindAssets("XraiStudioTheme t:StyleSheet");
            if (guids.Length > 0)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[0]);
                return AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
            }
            return null;
        }

        public static VisualElement CreatePageHeader(string title, string subtitle, VisualElement rightAction = null)
        {
            var header = new VisualElement();
            header.AddToClassList("xrai-page-header");

            var left = new VisualElement { style = { flexShrink = 1 } };
            var h1 = new Label(title);
            h1.AddToClassList("xrai-h1");
            left.Add(h1);

            if (!string.IsNullOrWhiteSpace(subtitle))
            {
                var sub = new Label(subtitle);
                sub.AddToClassList("xrai-subtitle");
                left.Add(sub);
            }
            header.Add(left);

            if (rightAction != null) header.Add(rightAction);
            return header;
        }

        public static VisualElement CreateCard(string title = null, string subtitle = null, bool isTile = false)
        {
            var card = new VisualElement();
            card.AddToClassList("xrai-card");
            if (isTile) card.AddToClassList("xrai-card--tile");

            if (!string.IsNullOrWhiteSpace(title))
            {
                var h2 = new Label(title);
                h2.AddToClassList("xrai-h2");
                card.Add(h2);
            }
            if (!string.IsNullOrWhiteSpace(subtitle))
            {
                var sub = new Label(subtitle) { style = { marginBottom = 8 } };
                sub.AddToClassList("xrai-subtitle");
                card.Add(sub);
            }
            return card;
        }

        public static Label CreateBadge(string text, BadgeTone tone = BadgeTone.Neutral)
        {
            var b = new Label(text);
            b.AddToClassList("xrai-badge");
            switch (tone)
            {
                case BadgeTone.Success: b.AddToClassList("xrai-badge--success"); break;
                case BadgeTone.Warning: b.AddToClassList("xrai-badge--warning"); break;
                case BadgeTone.Error: b.AddToClassList("xrai-badge--error"); break;
                case BadgeTone.Accent: b.AddToClassList("xrai-badge--accent"); break;
                default: b.AddToClassList("xrai-badge--neutral"); break;
            }
            return b;
        }

        public static Button CreatePrimaryButton(string text, Action onClick)
        {
            var btn = new Button(onClick) { text = text };
            btn.AddToClassList("xrai-btn-primary");
            return btn;
        }

        public static Button CreateSecondaryButton(string text, Action onClick)
        {
            var btn = new Button(onClick) { text = text };
            btn.AddToClassList("xrai-btn-secondary");
            return btn;
        }

        public static Button CreateDangerButton(string text, Action onClick)
        {
            var btn = new Button(onClick) { text = text };
            btn.AddToClassList("xrai-btn-danger");
            return btn;
        }

        public static Foldout CreateCollapsibleAdvanced(string title, bool defaultOpen = false)
        {
            var fold = new Foldout { text = title, value = defaultOpen };
            fold.style.marginTop = 8;
            fold.style.marginBottom = 4;
            return fold;
        }

        public static VisualElement CreateEmptyState(string title, string description, string ctaLabel = null, Action onCta = null)
        {
            var box = new VisualElement();
            box.AddToClassList("xrai-empty-state");
            var t = new Label(title) { style = { fontSize = 14, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 4 } };
            var d = new Label(description) { style = { color = new Color(0.58f, 0.64f, 0.72f), whiteSpace = WhiteSpace.Normal, marginBottom = 10 } };
            box.Add(t);
            box.Add(d);
            if (!string.IsNullOrEmpty(ctaLabel) && onCta != null)
            {
                box.Add(CreatePrimaryButton(ctaLabel, onCta));
            }
            return box;
        }

        public static VisualElement CreateStatusBanner(string message, HelpBoxMessageType type)
        {
            return new HelpBox(message, type) { style = { marginTop = 6, marginBottom = 6 } };
        }
    }
}
