using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Context;

namespace XRAI.Toolkit.VRBuilder
{
    /// <summary>
    /// Reusable semantic object registration component for Unity scenes.
    /// Automatically unregisters on destroy so destroyed Unity references are never retained.
    /// </summary>
    public class SemanticSceneObject : MonoBehaviour
    {
        [Serializable]
        public struct KeyValueEntry
        {
            public string key;
            public string value;
        }

        [SerializeField] private string semanticId = string.Empty;
        [SerializeField] private string scopeKey = string.Empty;
        [SerializeField] private bool allowShared = false;
        [SerializeField] private string objectType = "equipment";
        [SerializeField] private List<string> allowedActions = new List<string>();
        [SerializeField] private List<KeyValueEntry> observedState = new List<KeyValueEntry>();
        [SerializeField] private List<KeyValueEntry> targetState = new List<KeyValueEntry>();

        private bool _registered;

        public string ResolvedScopeKey => string.IsNullOrWhiteSpace(scopeKey)
            ? ContextManager.GetSceneScopeKey(gameObject.scene)
            : scopeKey;

        public string SemanticId
        {
            get => string.IsNullOrWhiteSpace(semanticId) ? gameObject.name : semanticId;
            set
            {
                if (_registered) ContextManager.UnregisterObject(SemanticId, ResolvedScopeKey);
                semanticId = value;
                _registered = false;
                SyncToContextManager();
            }
        }

        public void SetScopeKey(string newScopeKey)
        {
            if (_registered) ContextManager.UnregisterObject(SemanticId, ResolvedScopeKey);
            scopeKey = newScopeKey ?? string.Empty;
            _registered = false;
            SyncToContextManager();
        }

        private void OnEnable() => SyncToContextManager();
        private void OnDisable() { ContextManager.UnregisterObject(SemanticId, ResolvedScopeKey); _registered = false; }
        private void OnDestroy() { ContextManager.UnregisterObject(SemanticId, ResolvedScopeKey); _registered = false; }

        public void SetObservedValue(string key, string value)
        {
            for (int i = 0; i < observedState.Count; i++)
            {
                if (string.Equals(observedState[i].key, key, StringComparison.Ordinal))
                {
                    observedState[i] = new KeyValueEntry { key = key, value = value };
                    SyncToContextManager();
                    return;
                }
            }
            observedState.Add(new KeyValueEntry { key = key, value = value });
            SyncToContextManager();
        }

        public void SetTargetValue(string key, string value)
        {
            for (int i = 0; i < targetState.Count; i++)
            {
                if (string.Equals(targetState[i].key, key, StringComparison.Ordinal))
                {
                    targetState[i] = new KeyValueEntry { key = key, value = value };
                    SyncToContextManager();
                    return;
                }
            }
            targetState.Add(new KeyValueEntry { key = key, value = value });
            SyncToContextManager();
        }

        public void SyncToContextManager()
        {
            var obs = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValueEntry e in observedState)
            {
                if (!string.IsNullOrWhiteSpace(e.key)) obs[e.key] = e.value ?? string.Empty;
            }

            var tgt = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValueEntry e in targetState)
            {
                if (!string.IsNullOrWhiteSpace(e.key)) tgt[e.key] = e.value ?? string.Empty;
            }

            bool ok = ContextManager.RegisterObject(new SemanticObjectDescriptor
            {
                ObjectId = SemanticId,
                ScopeKey = ResolvedScopeKey,
                AllowShared = allowShared,
                ObjectType = objectType,
                DisplayName = gameObject.name,
                ObservedState = obs,
                TargetState = tgt,
                AllowedActions = new List<string>(allowedActions),
                ObservedAtUtc = DateTime.UtcNow,
                Provenance = "unity_scene_object"
            }, allowOverwrite: _registered);
            if (ok) _registered = true;
        }
    }
}
