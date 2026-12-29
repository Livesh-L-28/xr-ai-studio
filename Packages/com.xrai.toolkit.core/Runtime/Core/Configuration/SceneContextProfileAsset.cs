using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Configuration
{
    [CreateAssetMenu(fileName = "SceneContextProfile", menuName = "XR AI Toolkit/Profiles/Scene Context Profile")]
    public sealed class SceneContextProfileAsset : XraiVersionedProfileAsset
    {
        public string sceneScopeFilter = string.Empty;
        public int maxProperties = 32;
        public float periodicRefreshSeconds = 0f;
        public bool captureOnRequest = true;
    }
}
