using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Configuration
{
    [CreateAssetMenu(fileName = "SttProviderProfile", menuName = "XR AI Toolkit/Profiles/STT Provider Profile")]
    public sealed class SttProviderProfileAsset : XraiVersionedProfileAsset
    {
        public string endpointUrl = "http://127.0.0.1:8000/stt";
        public string model = "faster-whisper";
        public string language = "en";
        public float timeoutSeconds = 15f;
        public string bearerEnvVarName = "XRAI_AI_BEARER_TOKEN";
    }
}
