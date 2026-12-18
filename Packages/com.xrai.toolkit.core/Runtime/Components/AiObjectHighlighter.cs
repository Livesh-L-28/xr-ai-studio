using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XRAI.Toolkit.Components
{
    /// <summary>
    /// Reusable registered-target highlighter for 3D Renderers and UI Graphics.
    /// Restores original materials/colors cleanly and rejects unregistered targets.
    /// </summary>
    [AddComponentMenu("XR AI Toolkit/AI Object Highlighter")]
    public class AiObjectHighlighter : MonoBehaviour
    {
        [Serializable]
        public sealed class RegisteredTarget
        {
            public string targetId = string.Empty;
            public GameObject targetObject;
            public string tooltipText = string.Empty;
        }

        [SerializeField] private Color highlightColor = new Color(0.18f, 0.85f, 0.92f, 1f);
        [SerializeField] private float defaultDurationSeconds = 5f;
        [SerializeField] private List<RegisteredTarget> registeredTargets = new List<RegisteredTarget>();

        private readonly Dictionary<Renderer, Material[]> _originalMaterials = new Dictionary<Renderer, Material[]>();
        private readonly Dictionary<Graphic, Color> _originalGraphicColors = new Dictionary<Graphic, Color>();
        private readonly List<Material> _runtimeMaterials = new List<Material>();
        private string _activeTargetId = string.Empty;
        private float _clearAtRealtime = -1f;

        public string ActiveTargetId => _activeTargetId;

        public void RegisterTarget(string targetId, GameObject targetObject, string tooltip = "")
        {
            if (string.IsNullOrWhiteSpace(targetId) || targetObject == null) return;
            registeredTargets.RemoveAll(t => string.Equals(t.targetId, targetId, StringComparison.Ordinal));
            registeredTargets.Add(new RegisteredTarget { targetId = targetId, targetObject = targetObject, tooltipText = tooltip ?? string.Empty });
        }

        public bool Highlight(string targetId, float? durationOverride = null)
        {
            ClearHighlight();
            if (string.IsNullOrWhiteSpace(targetId)) return false;

            RegisteredTarget entry = registeredTargets.Find(t => string.Equals(t.targetId, targetId, StringComparison.Ordinal));
            if (entry == null || entry.targetObject == null) return false;

            foreach (Renderer r in entry.targetObject.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                _originalMaterials[r] = r.sharedMaterials;
                Material[] tinted = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < tinted.Length; i++)
                {
                    Material orig = r.sharedMaterials[i];
                    if (orig == null) continue;
                    var inst = new Material(orig);
                    if (inst.HasProperty("_Color")) inst.color = Color.Lerp(inst.color, highlightColor, 0.65f);
                    if (inst.HasProperty("_BaseColor")) inst.SetColor("_BaseColor", Color.Lerp(inst.GetColor("_BaseColor"), highlightColor, 0.65f));
                    if (inst.HasProperty("_EmissionColor"))
                    {
                        inst.EnableKeyword("_EMISSION");
                        inst.SetColor("_EmissionColor", highlightColor * 0.6f);
                    }
                    _runtimeMaterials.Add(inst);
                    tinted[i] = inst;
                }
                r.sharedMaterials = tinted;
            }

            foreach (Graphic g in entry.targetObject.GetComponentsInChildren<Graphic>(true))
            {
                if (g == null) continue;
                _originalGraphicColors[g] = g.color;
                g.color = Color.Lerp(g.color, highlightColor, 0.65f);
            }

            _activeTargetId = targetId;
            float dur = durationOverride ?? defaultDurationSeconds;
            _clearAtRealtime = dur > 0 ? Time.realtimeSinceStartup + dur : -1f;
            return true;
        }

        public void ClearHighlight()
        {
            foreach (KeyValuePair<Renderer, Material[]> kv in _originalMaterials)
            {
                if (kv.Key != null) kv.Key.sharedMaterials = kv.Value;
            }
            _originalMaterials.Clear();

            foreach (KeyValuePair<Graphic, Color> kv in _originalGraphicColors)
            {
                if (kv.Key != null) kv.Key.color = kv.Value;
            }
            _originalGraphicColors.Clear();

            foreach (Material m in _runtimeMaterials)
            {
                if (m != null) Destroy(m);
            }
            _runtimeMaterials.Clear();

            _activeTargetId = string.Empty;
            _clearAtRealtime = -1f;
        }

        private void Update()
        {
            if (_clearAtRealtime > 0f && Time.realtimeSinceStartup >= _clearAtRealtime)
            {
                ClearHighlight();
            }
        }

        private void OnDestroy() => ClearHighlight();
    }
}
