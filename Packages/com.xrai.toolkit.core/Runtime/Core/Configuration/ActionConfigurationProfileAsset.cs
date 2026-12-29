using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Configuration
{
    [CreateAssetMenu(fileName = "ActionConfigurationProfile", menuName = "XR AI Toolkit/Profiles/Action Configuration Profile")]
    public sealed class ActionConfigurationProfileAsset : XraiVersionedProfileAsset
    {
        public List<string> allowedActionIds = new List<string>();
        public List<string> allowedTargetObjectIds = new List<string>();
        public bool requireConfirmation = false;
    }
}
