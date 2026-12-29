using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Configuration
{
    [CreateAssetMenu(fileName = "MemoryProfile", menuName = "XR AI Toolkit/Profiles/Memory Profile")]
    public sealed class MemoryProfileAsset : XraiVersionedProfileAsset
    {
        public bool enabled = true;
        public string sessionId = "sess-default";
        public int maxTurns = 10;
        public int historyTokenBudget = 1200;
        public bool persistToDisk = false;
        public bool redactSensitiveData = true;
    }
}
