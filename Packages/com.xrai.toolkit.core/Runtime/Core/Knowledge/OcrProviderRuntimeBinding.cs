using System;
using UnityEngine;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Vision;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    /// <summary>
    /// Scene-local owner for the OCR service used by workflow nodes. The serialized profile keeps
    /// provider configuration reusable across reloads; credentials remain environment-variable names.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OcrProviderRuntimeBinding : MonoBehaviour
    {
        [SerializeField] private XraiVisionManagerProfileAsset profile;
        private OcrService _ownedService;

        public XraiVisionManagerProfileAsset Profile
        {
            get => profile;
            set => profile = value;
        }

        public bool ConfigureNow()
        {
            if (profile == null) throw new InvalidOperationException("Assign a reusable Vision Manager profile to the OCR runtime binding.");
            var client = new HttpVisionProviderClient(profile.providerId, profile.endpointUrl,
                timeout: TimeSpan.FromSeconds(Math.Max(1f, profile.timeoutSeconds)), tokenEnvVar: profile.bearerTokenEnvVarName);
            var registry = new OcrProviderRegistry();
            registry.Register(new VisionOcrProviderAdapter(client, ownsVisionProvider: true));
            var configured = new OcrService(registry);
            OcrService previous = XraiToolkitServices.OcrService;
            _ownedService = configured;
            XraiToolkitServices.OcrService = configured;
            if (previous != null && !ReferenceEquals(previous, configured)) previous.Dispose();
            return true;
        }

        private void OnEnable()
        {
            if (profile == null) return;
            try { ConfigureNow(); }
            catch (Exception exception) { Debug.LogError("XR AI OCR binding could not configure: " + exception.Message, this); }
        }

        private void OnDisable() => ReleaseRuntimeService();

        public void ReleaseRuntimeService()
        {
            if (_ownedService != null && ReferenceEquals(XraiToolkitServices.OcrService, _ownedService))
                XraiToolkitServices.OcrService = null;
            _ownedService?.Dispose();
            _ownedService = null;
        }
    }
}
