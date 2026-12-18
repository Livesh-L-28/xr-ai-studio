using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Studio.Editor
{
    public enum VoiceCapabilityMode { VoiceOutputOnly, VoiceInputOnly, FullVoiceConversation }

    [Serializable]
    public sealed class ModelResourceProfile
    {
        public string ProfileId = "mdl-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Name = "Ollama Local (qwen3:4b)";
        public LlmProviderKind ProviderKind = LlmProviderKind.Ollama;
        public string EndpointUrl = "http://127.0.0.1:11434";
        public string Model = "qwen3:4b";
        public string BearerEnvVarName = "XRAI_AI_BEARER_TOKEN";
        public float Temperature = 0.2f;
        public int MaxTokens = 512;
        public float TimeoutSeconds = 30f;
        public bool IsDefault;
    }

    [Serializable]
    public sealed class KnowledgeResourceProfile
    {
        public string ProfileId = "kbp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Name = "Default Knowledge Base";
        public string KnowledgeBaseId = "kb-default";
        public string RetrievalMode = "Keyword Search"; // Keyword Search | Semantic Search | Existing RAG Backend
        public string ExternalEndpointUrl = string.Empty;
        public List<string> DocumentPaths = new List<string>();
        public int ChunkCount;
        public bool IsDefault;
    }

    [Serializable]
    public sealed class VoiceResourceProfile
    {
        public string ProfileId = "vox-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Name = "Default Voice Profile";
        public VoiceCapabilityMode CapabilityMode = VoiceCapabilityMode.FullVoiceConversation;
        public string SttProviderKind = "Local Whisper / REST STT";
        public string SttEndpointUrl = string.Empty;
        public string TtsProviderKind = "Local Kokoro / REST TTS";
        public string TtsEndpointUrl = string.Empty;
        public string Language = "en";
        public string VoiceId = "default";
        public bool IsDefault;
    }

    [Serializable]
    public sealed class MemoryResourceProfile
    {
        public string ProfileId = "mem-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Name = "Default Session Memory";
        public MemoryModeKind Mode = MemoryModeKind.Conversation;
        public int MaxTurns = 10;
        public bool IsDefault;
    }

    [Serializable]
    public sealed class EvaluationPolicyProfile
    {
        public string ProfileId = "evp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Name = "Safe Default Policy";
        public bool DenyUnregisteredActions = true;
        public List<string> AllowedActions = new List<string>();
        public List<string> AllowedTargets = new List<string>();
        public bool IsDefault;
    }

    [Serializable]
    public sealed class CoreResourceProfileBundle
    {
        public string SchemaVersion = "1.0";
        public List<ModelResourceProfile> Models = new List<ModelResourceProfile>();
        public List<KnowledgeResourceProfile> KnowledgeBases = new List<KnowledgeResourceProfile>();
        public List<VoiceResourceProfile> VoiceProfiles = new List<VoiceResourceProfile>();
        public List<MemoryResourceProfile> MemoryProfiles = new List<MemoryResourceProfile>();
        public List<EvaluationPolicyProfile> EvaluationPolicies = new List<EvaluationPolicyProfile>();
    }

    /// <summary>
    /// Stage 17.3: Portable, secret-free resource profile store for com.xrai.toolkit.core.
    /// Supports Create, Edit, Duplicate, Rename, Delete (with dependent-app protection), Set Default.
    /// </summary>
    public static class CoreResourceProfileStore
    {
        public const string DefaultPath = "ProjectSettings/XRAI_CoreProfiles.json";

        public static CoreResourceProfileBundle Load(string path = DefaultPath)
        {
            CoreResourceProfileBundle b = null;
            if (File.Exists(path))
            {
                try { b = JsonConvert.DeserializeObject<CoreResourceProfileBundle>(File.ReadAllText(path)); }
                catch { b = null; }
            }
            b ??= CreateDefaultBundle();
            EnsureDefaults(b);
            return b;
        }

        public static void Save(CoreResourceProfileBundle bundle, string path = DefaultPath)
        {
            if (bundle == null) throw new ArgumentNullException(nameof(bundle));
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonConvert.SerializeObject(bundle, Formatting.Indented));
        }

        public static CoreResourceProfileBundle CreateDefaultBundle()
        {
            var b = new CoreResourceProfileBundle();
            b.Models.Add(new ModelResourceProfile { ProfileId = "mdl-ollama-default", Name = "Ollama Local (qwen3:4b)", ProviderKind = LlmProviderKind.Ollama, Model = "qwen3:4b", IsDefault = true });
            b.Models.Add(new ModelResourceProfile { ProfileId = "mdl-mock-offline", Name = "Mock (Offline Test)", ProviderKind = LlmProviderKind.Mock, EndpointUrl = string.Empty, Model = "mock", IsDefault = false });
            b.KnowledgeBases.Add(new KnowledgeResourceProfile { ProfileId = "kbp-default", Name = "Default Knowledge Base", IsDefault = true });
            b.VoiceProfiles.Add(new VoiceResourceProfile { ProfileId = "vox-default", Name = "Default Voice Profile", IsDefault = true });
            b.MemoryProfiles.Add(new MemoryResourceProfile { ProfileId = "mem-default", Name = "Conversation Memory (10 turns)", IsDefault = true });
            b.EvaluationPolicies.Add(new EvaluationPolicyProfile { ProfileId = "evp-default", Name = "Safe Default (Deny Unregistered)", DenyUnregisteredActions = true, IsDefault = true });
            return b;
        }

        private static void EnsureDefaults(CoreResourceProfileBundle b)
        {
            b.Models ??= new List<ModelResourceProfile>();
            b.KnowledgeBases ??= new List<KnowledgeResourceProfile>();
            b.VoiceProfiles ??= new List<VoiceResourceProfile>();
            b.MemoryProfiles ??= new List<MemoryResourceProfile>();
            b.EvaluationPolicies ??= new List<EvaluationPolicyProfile>();
            if (b.Models.Count == 0) b.Models.Add(new ModelResourceProfile { IsDefault = true });
            if (b.KnowledgeBases.Count == 0) b.KnowledgeBases.Add(new KnowledgeResourceProfile { IsDefault = true });
            if (b.VoiceProfiles.Count == 0) b.VoiceProfiles.Add(new VoiceResourceProfile { IsDefault = true });
            if (b.MemoryProfiles.Count == 0) b.MemoryProfiles.Add(new MemoryResourceProfile { IsDefault = true });
            if (b.EvaluationPolicies.Count == 0) b.EvaluationPolicies.Add(new EvaluationPolicyProfile { IsDefault = true });
        }

        public static List<string> FindDependentApplications(string profileId, AiApplicationBundle apps)
        {
            if (string.IsNullOrWhiteSpace(profileId) || apps?.Applications == null) return new List<string>();
            return apps.Applications
                .Where(a => a != null && (
                    a.ModelProfileId == profileId ||
                    a.KnowledgeProfileId == profileId ||
                    a.VoiceProfileId == profileId ||
                    a.MemoryProfileId == profileId ||
                    a.EvaluationProfileId == profileId))
                .Select(a => a.Name)
                .ToList();
        }

        public static bool TryDeleteModelProfile(CoreResourceProfileBundle bundle, string profileId, AiApplicationBundle apps, out string error)
        {
            if (bundle.Models.Count <= 1) { error = "Cannot delete the last remaining model profile."; return false; }
            List<string> deps = FindDependentApplications(profileId, apps);
            if (deps.Count > 0) { error = $"Profile is used by application(s): {string.Join(", ", deps)}."; return false; }
            bundle.Models.RemoveAll(m => m.ProfileId == profileId);
            if (!bundle.Models.Any(m => m.IsDefault)) bundle.Models[0].IsDefault = true;
            error = string.Empty;
            return true;
        }

        public static ModelResourceProfile DuplicateModelProfile(CoreResourceProfileBundle bundle, ModelResourceProfile src)
        {
            var copy = JsonConvert.DeserializeObject<ModelResourceProfile>(JsonConvert.SerializeObject(src));
            copy.ProfileId = "mdl-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            copy.Name = src.Name + " (Copy)";
            copy.IsDefault = false;
            bundle.Models.Add(copy);
            return copy;
        }

        public static void SetDefaultModelProfile(CoreResourceProfileBundle bundle, string profileId)
        {
            foreach (ModelResourceProfile m in bundle.Models) m.IsDefault = (m.ProfileId == profileId);
        }
    }
}
