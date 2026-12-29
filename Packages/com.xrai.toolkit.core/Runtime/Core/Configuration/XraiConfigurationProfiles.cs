using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Configuration
{
    public enum DeploymentEnvironmentKind
    {
        EditorLocalhost,
        WindowsLocalhost,
        QuestLocalhost,
        RemoteEndpoint
    }

    public abstract class XraiVersionedProfileAsset : ScriptableObject
    {
        [SerializeField] private int schemaVersion = 1;
        public int SchemaVersion => schemaVersion;
        public virtual void ResetToDefaults() { }
    }
}
