using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Configuration
{
    [CreateAssetMenu(fileName = "TtsProviderProfile", menuName = "XR AI Toolkit/Profiles/TTS Provider Profile")]
    public sealed class TtsProviderProfileAsset : XraiVersionedProfileAsset
    {
        public string endpointUrl = "http://127.0.0.1:8000/tts";
        public string voiceId = "default";
        public string language = "en";
        [Range(0.5f, 2f)] public float speechRate = 1.0f;
        public float timeoutSeconds = 15f;
        public string bearerEnvVarName = "XRAI_AI_BEARER_TOKEN";
    }
}
