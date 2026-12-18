using UnityEngine;
using UnityEngine.UIElements;

namespace XRAI.Toolkit.Studio.Editor
{
    /// <summary>
    /// Crisp vector-style icons rendered via UI Toolkit Painter2D.
    /// </summary>
    public static class XraiVectorIcons
    {
        public static VisualElement CreateComponentIcon(string typeId, Color strokeColor, float size = 16f)
        {
            var el = new VisualElement();
            el.style.width = size;
            el.style.height = size;
            el.style.flexShrink = 0;

            el.generateVisualContent += ctx =>
            {
                Painter2D p = ctx.painter2D;
                p.strokeColor = strokeColor;
                p.fillColor = strokeColor;
                p.lineWidth = 1.5f;
                p.lineCap = LineCap.Round;
                p.lineJoin = LineJoin.Round;

                float s = size;
                switch (typeId)
                {
                    case "text_input":
                        p.BeginPath();
                        p.MoveTo(new Vector2(s * 0.2f, s * 0.25f)); p.LineTo(new Vector2(s * 0.8f, s * 0.25f));
                        p.MoveTo(new Vector2(s * 0.2f, s * 0.50f)); p.LineTo(new Vector2(s * 0.8f, s * 0.50f));
                        p.MoveTo(new Vector2(s * 0.2f, s * 0.75f)); p.LineTo(new Vector2(s * 0.58f, s * 0.75f));
                        p.Stroke();
                        break;

                    case "microphone":
                        p.BeginPath();
                        p.Arc(new Vector2(s * 0.5f, s * 0.36f), s * 0.16f, 180f, 360f);
                        p.LineTo(new Vector2(s * 0.66f, s * 0.54f));
                        p.Arc(new Vector2(s * 0.5f, s * 0.54f), s * 0.16f, 0f, 180f);
                        p.ClosePath();
                        p.Stroke();
                        p.BeginPath();
                        p.Arc(new Vector2(s * 0.5f, s * 0.54f), s * 0.28f, 0f, 180f);
                        p.MoveTo(new Vector2(s * 0.5f, s * 0.82f)); p.LineTo(new Vector2(s * 0.5f, s * 0.92f));
                        p.Stroke();
                        break;

                    case "speech_to_text":
                        p.BeginPath();
                        p.MoveTo(new Vector2(s * 0.18f, s * 0.5f)); p.LineTo(new Vector2(s * 0.18f, s * 0.5f));
                        p.MoveTo(new Vector2(s * 0.22f, s * 0.35f)); p.LineTo(new Vector2(s * 0.22f, s * 0.65f));
                        p.MoveTo(new Vector2(s * 0.42f, s * 0.20f)); p.LineTo(new Vector2(s * 0.42f, s * 0.80f));
                        p.MoveTo(new Vector2(s * 0.62f, s * 0.32f)); p.LineTo(new Vector2(s * 0.62f, s * 0.68f));
                        p.MoveTo(new Vector2(s * 0.82f, s * 0.40f)); p.LineTo(new Vector2(s * 0.82f, s * 0.60f));
                        p.Stroke();
                        break;

                    case "input_router":
                        p.BeginPath();
                        p.MoveTo(new Vector2(s * 0.16f, s * 0.28f)); p.LineTo(new Vector2(s * 0.48f, s * 0.50f));
                        p.MoveTo(new Vector2(s * 0.16f, s * 0.72f)); p.LineTo(new Vector2(s * 0.48f, s * 0.50f));
                        p.LineTo(new Vector2(s * 0.84f, s * 0.50f));
                        p.MoveTo(new Vector2(s * 0.70f, s * 0.36f)); p.LineTo(new Vector2(s * 0.84f, s * 0.50f)); p.LineTo(new Vector2(s * 0.70f, s * 0.64f));
                        p.Stroke();
                        break;

                    case "llm":
                        p.BeginPath();
                        p.MoveTo(new Vector2(s * 0.5f, s * 0.12f));
                        p.LineTo(new Vector2(s * 0.60f, s * 0.40f));
                        p.LineTo(new Vector2(s * 0.88f, s * 0.50f));
                        p.LineTo(new Vector2(s * 0.60f, s * 0.60f));
                        p.LineTo(new Vector2(s * 0.50f, s * 0.88f));
                        p.LineTo(new Vector2(s * 0.40f, s * 0.60f));
                        p.LineTo(new Vector2(s * 0.12f, s * 0.50f));
                        p.LineTo(new Vector2(s * 0.40f, s * 0.40f));
                        p.ClosePath();
                        p.Stroke();
                        break;

                    case "system_prompt":
                        p.BeginPath();
                        p.MoveTo(new Vector2(s * 0.20f, s * 0.22f)); p.LineTo(new Vector2(s * 0.80f, s * 0.22f));
                        p.LineTo(new Vector2(s * 0.80f, s * 0.78f)); p.LineTo(new Vector2(s * 0.20f, s * 0.78f));
                        p.ClosePath();
                        p.Stroke();
                        p.BeginPath();
                        p.MoveTo(new Vector2(s * 0.34f, s * 0.42f)); p.LineTo(new Vector2(s * 0.48f, s * 0.52f)); p.LineTo(new Vector2(s * 0.34f, s * 0.62f));
                        p.MoveTo(new Vector2(s * 0.52f, s * 0.62f)); p.LineTo(new Vector2(s * 0.68f, s * 0.62f));
                        p.Stroke();
                        break;

                    case "rag":
                        p.BeginPath();
                        p.MoveTo(new Vector2(s * 0.22f, s * 0.20f)); p.LineTo(new Vector2(s * 0.68f, s * 0.20f));
                        p.LineTo(new Vector2(s * 0.68f, s * 0.72f)); p.LineTo(new Vector2(s * 0.22f, s * 0.72f));
                        p.ClosePath();
                        p.Stroke();
                        p.BeginPath();
                        p.Arc(new Vector2(s * 0.62f, s * 0.62f), s * 0.16f, 0f, 360f);
                        p.MoveTo(new Vector2(s * 0.74f, s * 0.74f)); p.LineTo(new Vector2(s * 0.86f, s * 0.86f));
                        p.Stroke();
                        break;

                    case "scene_context":
                        p.BeginPath();
                        p.MoveTo(new Vector2(s * 0.50f, s * 0.16f));
                        p.LineTo(new Vector2(s * 0.82f, s * 0.34f));
                        p.LineTo(new Vector2(s * 0.82f, s * 0.68f));
                        p.LineTo(new Vector2(s * 0.50f, s * 0.84f));
                        p.LineTo(new Vector2(s * 0.18f, s * 0.68f));
                        p.LineTo(new Vector2(s * 0.18f, s * 0.34f));
                        p.ClosePath();
                        p.MoveTo(new Vector2(s * 0.18f, s * 0.34f)); p.LineTo(new Vector2(s * 0.50f, s * 0.50f)); p.LineTo(new Vector2(s * 0.82f, s * 0.34f));
                        p.MoveTo(new Vector2(s * 0.50f, s * 0.50f)); p.LineTo(new Vector2(s * 0.50f, s * 0.84f));
                        p.Stroke();
                        break;

                    case "memory":
                        p.BeginPath();
                        p.Arc(new Vector2(s * 0.50f, s * 0.50f), s * 0.32f, 35f, 325f);
                        p.Stroke();
                        p.BeginPath();
                        p.MoveTo(new Vector2(s * 0.50f, s * 0.30f)); p.LineTo(new Vector2(s * 0.50f, s * 0.52f)); p.LineTo(new Vector2(s * 0.66f, s * 0.60f));
                        p.Stroke();
                        break;

                    case "text_to_speech":
                    case "audio_output":
                        p.BeginPath();
                        p.MoveTo(new Vector2(s * 0.18f, s * 0.40f)); p.LineTo(new Vector2(s * 0.36f, s * 0.40f));
                        p.LineTo(new Vector2(s * 0.54f, s * 0.24f)); p.LineTo(new Vector2(s * 0.54f, s * 0.76f));
                        p.LineTo(new Vector2(s * 0.36f, s * 0.60f)); p.LineTo(new Vector2(s * 0.18f, s * 0.60f));
                        p.ClosePath();
                        p.Stroke();
                        p.BeginPath();
                        p.Arc(new Vector2(s * 0.56f, s * 0.50f), s * 0.18f, -50f, 50f);
                        p.Stroke();
                        p.BeginPath();
                        p.Arc(new Vector2(s * 0.56f, s * 0.50f), s * 0.30f, -50f, 50f);
                        p.Stroke();
                        break;

                    case "highlight":
                        p.BeginPath();
                        p.Arc(new Vector2(s * 0.50f, s * 0.50f), s * 0.26f, 0f, 360f);
                        p.MoveTo(new Vector2(s * 0.50f, s * 0.12f)); p.LineTo(new Vector2(s * 0.50f, s * 0.24f));
                        p.MoveTo(new Vector2(s * 0.50f, s * 0.76f)); p.LineTo(new Vector2(s * 0.50f, s * 0.88f));
                        p.MoveTo(new Vector2(s * 0.12f, s * 0.50f)); p.LineTo(new Vector2(s * 0.24f, s * 0.50f));
                        p.MoveTo(new Vector2(s * 0.76f, s * 0.50f)); p.LineTo(new Vector2(s * 0.88f, s * 0.50f));
                        p.Stroke();
                        break;

                    case "vr_procedure":
                        p.BeginPath();
                        p.MoveTo(new Vector2(s * 0.16f, s * 0.34f)); p.LineTo(new Vector2(s * 0.84f, s * 0.34f));
                        p.LineTo(new Vector2(s * 0.84f, s * 0.68f)); p.LineTo(new Vector2(s * 0.60f, s * 0.68f));
                        p.LineTo(new Vector2(s * 0.50f, s * 0.56f)); p.LineTo(new Vector2(s * 0.40f, s * 0.68f));
                        p.LineTo(new Vector2(s * 0.16f, s * 0.68f));
                        p.ClosePath();
                        p.Stroke();
                        break;

                    default: // UI Prefabs
                        p.BeginPath();
                        p.MoveTo(new Vector2(s * 0.18f, s * 0.22f)); p.LineTo(new Vector2(s * 0.82f, s * 0.22f));
                        p.LineTo(new Vector2(s * 0.82f, s * 0.78f)); p.LineTo(new Vector2(s * 0.18f, s * 0.78f));
                        p.ClosePath();
                        p.MoveTo(new Vector2(s * 0.18f, s * 0.40f)); p.LineTo(new Vector2(s * 0.82f, s * 0.40f));
                        p.Stroke();
                        break;
                }
            };
            return el;
        }
    }
}
