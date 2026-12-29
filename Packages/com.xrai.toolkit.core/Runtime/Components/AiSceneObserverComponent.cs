using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.Components
{
    [AddComponentMenu("XR AI Toolkit/AI Scene Observer")]
    public class AiSceneObserverComponent : MonoBehaviour
    {
        [SerializeField] private string objectId = string.Empty;
        [SerializeField] private string objectType = "equipment";
        [SerializeField] private string initialKey = "state";
        [SerializeField] private string initialValue = "idle";
        [Header("Approved Safe Properties")]
        [SerializeField] private bool exposeActiveState = true;
        [SerializeField] private bool exposePosition = false;
        [SerializeField] private bool exposeRotation = false;
        [SerializeField] private bool exposeAnimatorState = false;
        [SerializeField] private List<WatchedPropertyBinding> propertyBindings = new List<WatchedPropertyBinding>();

        public string ObjectId => string.IsNullOrWhiteSpace(objectId) ? gameObject.name : objectId;
        public List<WatchedPropertyBinding> PropertyBindings => propertyBindings;

        private void OnEnable()
        {
            ContextManager.RegisterObject(new SemanticObjectDescriptor
            {
                ObjectId = ObjectId,
                ScopeKey = ContextManager.GetSceneScopeKey(gameObject.scene),
                ObjectType = objectType,
                DisplayName = gameObject.name,
                ObservedState = BuildApprovedState()
            }, allowOverwrite: true);
        }

        private void OnDisable() => ContextManager.UnregisterObject(ObjectId, ContextManager.GetSceneScopeKey(gameObject.scene));

        public void SyncApprovedProperties()
        {
            if (this == null || gameObject == null) return;
            ContextManager.UpdateObservedState(ObjectId, BuildApprovedState(), ContextManager.GetSceneScopeKey(gameObject.scene));
        }

        public void AddPropertyBinding(Component comp, string memberName, string label = "")
        {
            if (comp == null || string.IsNullOrWhiteSpace(memberName)) return;
            propertyBindings.Add(new WatchedPropertyBinding
            {
                label = string.IsNullOrWhiteSpace(label) ? $"{comp.gameObject.name}.{memberName}" : label,
                targetComponent = comp,
                memberName = memberName
            });
            SyncApprovedProperties();
        }

        public void SetObservedValue(string key, string value)
            => ContextManager.UpdateObservedState(ObjectId, new Dictionary<string, string> { { key, value } }, ContextManager.GetSceneScopeKey(gameObject.scene));

        public Dictionary<string, string> BuildApprovedState()
        {
            var dict = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { initialKey, initialValue }
            };
            if (exposeActiveState) dict["active"] = gameObject.activeSelf ? "true" : "false";
            if (exposePosition) dict["position"] = transform.position.ToString("F2");
            if (exposeRotation) dict["rotation"] = transform.eulerAngles.ToString("F1");
            if (exposeAnimatorState)
            {
                Animator anim = GetComponent<Animator>();
                if (anim != null && anim.runtimeAnimatorController != null)
                {
                    dict["animator_enabled"] = anim.enabled ? "true" : "false";
                }
            }

            if (propertyBindings != null)
            {
                foreach (WatchedPropertyBinding b in propertyBindings)
                {
                    if (b == null || b.targetComponent == null || string.IsNullOrWhiteSpace(b.memberName)) continue;
                    if (TryReadSafeMember(b.targetComponent, b.memberName, out string val))
                    {
                        string key = string.IsNullOrWhiteSpace(b.label) ? $"{b.targetComponent.gameObject.name}.{b.memberName}" : b.label;
                        dict[key] = val;
                    }
                }
            }
            return dict;
        }

        public static bool IsSafeValueType(Type t)
        {
            if (t == null) return false;
            return t == typeof(bool) || t == typeof(int) || t == typeof(float) || t == typeof(double) ||
                   t == typeof(string) || t.IsEnum || t == typeof(Vector2) || t == typeof(Vector3);
        }

        private static bool TryReadSafeMember(Component comp, string memberName, out string formatted)
        {
            formatted = string.Empty;
            if (comp == null || string.IsNullOrWhiteSpace(memberName)) return false;
            Type type = comp.GetType();
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
            System.Reflection.PropertyInfo prop = type.GetProperty(memberName, flags);
            if (prop != null && prop.CanRead && prop.GetIndexParameters().Length == 0 && IsSafeValueType(prop.PropertyType))
            {
                object v = prop.GetValue(comp);
                formatted = v?.ToString() ?? string.Empty;
                return true;
            }
            System.Reflection.FieldInfo field = type.GetField(memberName, flags);
            if (field != null && IsSafeValueType(field.FieldType))
            {
                object v = field.GetValue(comp);
                formatted = v?.ToString() ?? string.Empty;
                return true;
            }
            return false;
        }
    }
}
