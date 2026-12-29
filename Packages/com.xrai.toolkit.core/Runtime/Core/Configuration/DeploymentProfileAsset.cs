using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Configuration
{
    [CreateAssetMenu(fileName = "DeploymentProfile", menuName = "XR AI Toolkit/Profiles/Deployment Profile")]
    public sealed class DeploymentProfileAsset : XraiVersionedProfileAsset
    {
        public DeploymentEnvironmentKind environment = DeploymentEnvironmentKind.EditorLocalhost;
        public string overrideBaseEndpoint = "http://127.0.0.1:11434";
        public bool allowCleartextHttpOnLan = true;
    }
}
