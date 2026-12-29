using System;
using UnityEngine;

namespace XRAI.Toolkit.Runtime.Configuration
{
    [CreateAssetMenu(fileName = "ToolPolicyProfile", menuName = "XR AI Toolkit/Profiles/Tool Policy Profile")]
    public sealed class XraiToolPolicyProfileAsset : XraiVersionedProfileAsset
    {
        public string[] allowedToolIds = Array.Empty<string>();
        public bool redactDiagnostics = true;
        public int maxRecordedTokens;
        public float maxEstimatedCostUsd;
    }
}
