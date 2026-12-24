using System;

namespace XRAI.Toolkit.Runtime.Providers
{
    /// <summary>
    /// Metadata descriptor for externally fine-tuned models or LoRA adapters (A13).
    /// </summary>
    [Serializable]
    public sealed class FineTunedModelDescriptor
    {
        public string BaseModelId = string.Empty;
        public string FineTunedModelId = string.Empty;
        public string AdapterName = string.Empty;
        public string ProviderId = "openai_compatible";
        public string Notes = string.Empty;

        public string ResolveEffectiveModelId()
        {
            return !string.IsNullOrWhiteSpace(FineTunedModelId) ? FineTunedModelId.Trim() : BaseModelId.Trim();
        }
    }
}
