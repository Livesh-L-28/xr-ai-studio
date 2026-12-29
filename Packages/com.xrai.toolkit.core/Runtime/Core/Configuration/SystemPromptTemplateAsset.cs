using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Configuration
{
    [CreateAssetMenu(fileName = "SystemPromptTemplate", menuName = "XR AI Toolkit/Profiles/System Prompt Template")]
    public sealed class SystemPromptTemplateAsset : XraiVersionedProfileAsset
    {
        public string assistantRole = "XR AI Assistant";
        [TextArea(2, 6)] public string instructions = "You are a concise, safety-focused XR AI assistant.";
        public string responseLanguage = "English";
        public string responseStyle = "Concise and grounded";
        [TextArea(3, 8)] public string template = "Role: {role}\nLanguage: {language}\nStyle: {style}\nInstructions: {instructions}";
    }
}
