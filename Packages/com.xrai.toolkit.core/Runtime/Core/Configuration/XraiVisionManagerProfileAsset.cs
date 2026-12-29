using UnityEngine;
using XRAI.Toolkit.Runtime.Vision;

namespace XRAI.Toolkit.Runtime.Configuration
{
    [CreateAssetMenu(fileName = "VisionManagerProfile", menuName = "XR AI Toolkit/Profiles/Vision Manager Profile")]
    public sealed class XraiVisionManagerProfileAsset : XraiVersionedProfileAsset
    {
        public string providerId = "http_vision";
        public string endpointUrl = "http://127.0.0.1:8765/vision";
        public string bearerTokenEnvVarName = string.Empty;
        public VisionTaskKind task = VisionTaskKind.ObjectDetection;
        public float confidenceThreshold = 0.25f;
        public float timeoutSeconds = 30;
    }
}
