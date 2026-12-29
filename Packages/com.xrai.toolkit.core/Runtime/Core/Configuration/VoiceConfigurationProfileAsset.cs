using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Configuration
{
    [CreateAssetMenu(fileName = "VoiceConfigurationProfile", menuName = "XR AI Toolkit/Profiles/Voice Configuration Profile")]
    public sealed class VoiceConfigurationProfileAsset : XraiVersionedProfileAsset
    {
        public SttProviderProfileAsset sttProfile;
        public TtsProviderProfileAsset ttsProfile;
        public int sampleRate = 16000;
        public int maxRecordingSeconds = 15;
        public bool halfDuplex = true;
    }
}
