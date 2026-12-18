using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.VRBuilder.Editor.VisualStudio;

namespace XRAI.Toolkit.VRBuilder.Editor.Profiles
{
    [Serializable]
    public sealed class LlmProfile
    {
        public string ProfileId = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Name = "Default LLM Profile";
        public string ProviderMode = "ollama"; // mock | rest | ollama | openai_compatible
        public string EndpointUrl = "http://127.0.0.1:11434";
        public string Model = "qwen3:4b";
        public float Temperature = 0.2f;
        public int MaxTokens = 512;
        public string SystemPrompt = "You are a concise, safety-focused XR procedural assistant.";
        public float TimeoutSeconds = 30f;
        public bool StructuredJsonOutput = false;
        public string BearerEnvVarName = "XRAI_AI_BEARER_TOKEN"; // Env var name only, never plaintext token
    }

    [Serializable]
    public sealed class KnowledgeEntryDto
    {
        public string DocumentId = "manual-1";
        public string ChunkId = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string SourceTitle = "User Manual";
        public string PageLabel = "1";
        public string Content = string.Empty;
    }

    [Serializable]
    public sealed class KnowledgeProfile
    {
        public string ProfileId = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Name = "Default Knowledge Base";
        public string KnowledgeBaseId = "kb-default";
        public string Mode = "in_memory"; // in_memory | external_rest | combined_backend
        public string RetrievalEndpointUrl = string.Empty;
        public int TopK = 4;
        public bool RequireCitations = true;
        public List<KnowledgeEntryDto> ManualEntries = new List<KnowledgeEntryDto>();
    }

    [Serializable]
    public sealed class ContextProfile
    {
        public string ProfileId = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Name = "Default XR Context";
        public string ApplicationId = "xr_ai_app";
        public string ScopeKey = string.Empty;
        public int MaxProperties = 32;
        public int MaxRecentEvents = 5;
        public double StaleThresholdSeconds = 60.0;
        public List<string> BoundObjectIds = new List<string>();
    }

    [Serializable]
    public sealed class MemoryProfile
    {
        public string ProfileId = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Name = "Default Session Memory";
        public bool Enabled = true;
        public int MaxHistoryTurns = 10;
        public int MaxRetainedEventsPerSession = 100;
        public string RetentionPolicy = "session_and_scene_scoped";
    }

    [Serializable]
    public sealed class VoiceProfile
    {
        public string ProfileId = Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Name = "Default Voice Output";
        public string Language = "en";
        public string VoiceId = "default";
        public float SpeechRate = 1.0f;
        public string AudioSourceObjectName = string.Empty;
    }

    [Serializable]
    public sealed class ToolkitProfileBundle
    {
        public string SchemaVersion = "1.0";
        public List<LlmProfile> LlmProfiles = new List<LlmProfile>();
        public List<KnowledgeProfile> KnowledgeProfiles = new List<KnowledgeProfile>();
        public List<ContextProfile> ContextProfiles = new List<ContextProfile>();
        public List<MemoryProfile> MemoryProfiles = new List<MemoryProfile>();
        public List<EvaluationProfile> EvaluationProfiles = new List<EvaluationProfile>();
        public List<VoiceProfile> VoiceProfiles = new List<VoiceProfile>();
    }

    /// <summary>
    /// Portable, secret-free resource profile store saved in ProjectSettings/XRAI_ResourceProfiles.json.
    /// Supports create, edit, duplicate, rename, delete with reference detection, and workflow node binding.
    /// </summary>
    public static class ToolkitProfileStore
    {
        public const string DefaultRelativePath = "ProjectSettings/XRAI_ResourceProfiles.json";

        private static ToolkitProfileBundle _cached;

        public static ToolkitProfileBundle Load(string path = DefaultRelativePath)
        {
            if (_cached != null && path == DefaultRelativePath) return _cached;

            ToolkitProfileBundle bundle = null;
            if (File.Exists(path))
            {
                try
                {
                    bundle = JsonConvert.DeserializeObject<ToolkitProfileBundle>(File.ReadAllText(path));
                }
                catch { bundle = null; }
            }

            if (bundle == null)
            {
                bundle = CreateDefaultBundle();
            }
            EnsureNonEmptyDefaults(bundle);
            if (path == DefaultRelativePath) _cached = bundle;
            return bundle;
        }

        public static void Save(ToolkitProfileBundle bundle, string path = DefaultRelativePath)
        {
            if (bundle == null) throw new ArgumentNullException(nameof(bundle));
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonConvert.SerializeObject(bundle, Formatting.Indented));
            if (path == DefaultRelativePath) _cached = bundle;
        }

        public static void ResetCache() => _cached = null;

        public static ToolkitProfileBundle CreateDefaultBundle()
        {
            var b = new ToolkitProfileBundle();
            b.LlmProfiles.Add(new LlmProfile { ProfileId = "llm-mock", Name = "Mock (Offline Test)", ProviderMode = "mock", Model = "mock" });
            b.LlmProfiles.Add(new LlmProfile { ProfileId = "llm-ollama-qwen3", Name = "Ollama Local (qwen3:4b)", ProviderMode = "ollama", EndpointUrl = "http://127.0.0.1:11434", Model = "qwen3:4b" });
            b.KnowledgeProfiles.Add(new KnowledgeProfile
            {
                ProfileId = "kb-default-profile",
                Name = "Default Sample KB",
                KnowledgeBaseId = "kb-default",
                ManualEntries = new List<KnowledgeEntryDto>
                {
                    new KnowledgeEntryDto { DocumentId = "guide-1", ChunkId = "chk-1", SourceTitle = "Safety Guide", PageLabel = "1", Content = "Verify safety interlocks and close access panels before energizing equipment." }
                }
            });
            b.ContextProfiles.Add(new ContextProfile { ProfileId = "ctx-default", Name = "Default Scene Context" });
            b.MemoryProfiles.Add(new MemoryProfile { ProfileId = "mem-default", Name = "Default Session Memory" });
            b.EvaluationProfiles.Add(new EvaluationProfile
            {
                ProfileId = "eval-default",
                Domain = "generic",
                AllowedActions = new List<string>(),
                AllowedTargetObjects = new List<string>()
            });
            b.VoiceProfiles.Add(new VoiceProfile { ProfileId = "vox-default", Name = "Default TTS Voice" });
            return b;
        }

        private static void EnsureNonEmptyDefaults(ToolkitProfileBundle b)
        {
            if (b.LlmProfiles == null) b.LlmProfiles = new List<LlmProfile>();
            if (b.KnowledgeProfiles == null) b.KnowledgeProfiles = new List<KnowledgeProfile>();
            if (b.ContextProfiles == null) b.ContextProfiles = new List<ContextProfile>();
            if (b.MemoryProfiles == null) b.MemoryProfiles = new List<MemoryProfile>();
            if (b.EvaluationProfiles == null) b.EvaluationProfiles = new List<EvaluationProfile>();
            if (b.VoiceProfiles == null) b.VoiceProfiles = new List<VoiceProfile>();
            if (b.LlmProfiles.Count == 0) b.LlmProfiles.Add(new LlmProfile());
            if (b.KnowledgeProfiles.Count == 0) b.KnowledgeProfiles.Add(new KnowledgeProfile());
            if (b.ContextProfiles.Count == 0) b.ContextProfiles.Add(new ContextProfile());
            if (b.MemoryProfiles.Count == 0) b.MemoryProfiles.Add(new MemoryProfile());
            if (b.EvaluationProfiles.Count == 0) b.EvaluationProfiles.Add(new EvaluationProfile());
            if (b.VoiceProfiles.Count == 0) b.VoiceProfiles.Add(new VoiceProfile());
        }

        public static List<string> FindReferencingNodes(string profileId, WorkflowGraph graph)
        {
            if (string.IsNullOrWhiteSpace(profileId) || graph?.Nodes == null) return new List<string>();
            return graph.Nodes
                .Where(n => n != null && (
                    n.LlmProfileId == profileId ||
                    n.KnowledgeProfileId == profileId ||
                    n.ContextProfileId == profileId ||
                    n.MemoryProfileId == profileId ||
                    n.EvaluationProfileId == profileId ||
                    n.VoiceProfileId == profileId))
                .Select(n => n.Title)
                .ToList();
        }

        public static bool TryDeleteLlmProfile(ToolkitProfileBundle bundle, string profileId, WorkflowGraph activeGraph, out string error)
        {
            if (bundle.LlmProfiles.Count <= 1)
            {
                error = "Cannot delete the last remaining LLM profile.";
                return false;
            }
            List<string> refs = FindReferencingNodes(profileId, activeGraph);
            if (refs.Count > 0)
            {
                error = $"Profile is referenced by workflow node(s): {string.Join(", ", refs)}.";
                return false;
            }
            bundle.LlmProfiles.RemoveAll(p => p.ProfileId == profileId);
            error = string.Empty;
            return true;
        }

        public static LlmProfile DuplicateLlmProfile(ToolkitProfileBundle bundle, LlmProfile src)
        {
            LlmProfile copy = JsonConvert.DeserializeObject<LlmProfile>(JsonConvert.SerializeObject(src));
            copy.ProfileId = Guid.NewGuid().ToString("N").Substring(0, 8);
            copy.Name = $"{src.Name} (Copy)";
            bundle.LlmProfiles.Add(copy);
            return copy;
        }

        public static void ApplyLlmProfileToNode(LlmProfile profile, WorkflowNode node)
        {
            if (profile == null || node == null) return;
            node.LlmProfileId = profile.ProfileId;
            node.ProviderMode = profile.ProviderMode;
            node.EndpointUrl = profile.EndpointUrl;
            node.Model = profile.Model;
            node.Temperature = profile.Temperature;
            node.MaxTokens = profile.MaxTokens;
            node.SystemPrompt = profile.SystemPrompt;
            node.TimeoutSeconds = profile.TimeoutSeconds;
            node.StructuredJsonOutput = profile.StructuredJsonOutput;
            node.BearerEnvVarName = profile.BearerEnvVarName;
        }

        public static InMemoryKnowledgeProvider BuildKnowledgeProvider(KnowledgeProfile kp)
        {
            var list = new List<KnowledgeEvidence>();
            if (kp?.ManualEntries != null)
            {
                foreach (KnowledgeEntryDto e in kp.ManualEntries)
                {
                    if (e == null || string.IsNullOrWhiteSpace(e.Content)) continue;
                    list.Add(new KnowledgeEvidence
                    {
                        DocumentId = e.DocumentId,
                        ChunkId = e.ChunkId,
                        SourceTitle = e.SourceTitle,
                        PageLabel = e.PageLabel,
                        Content = e.Content,
                        Provenance = kp.KnowledgeBaseId
                    });
                }
            }
            return new InMemoryKnowledgeProvider(list);
        }

        public static List<KnowledgeEntryDto> ChunkPlainText(string docId, string title, string text, int chunkSizeChars = 400)
        {
            var result = new List<KnowledgeEntryDto>();
            if (string.IsNullOrWhiteSpace(text)) return result;
            int size = Math.Max(80, chunkSizeChars);
            string normalized = text.Replace("\r\n", "\n").Trim();
            int page = 1;
            for (int i = 0; i < normalized.Length; i += size)
            {
                string part = normalized.Substring(i, Math.Min(size, normalized.Length - i)).Trim();
                if (string.IsNullOrEmpty(part)) continue;
                result.Add(new KnowledgeEntryDto
                {
                    DocumentId = string.IsNullOrWhiteSpace(docId) ? "doc-1" : docId,
                    ChunkId = $"{(string.IsNullOrWhiteSpace(docId) ? "doc" : docId)}-c{page}",
                    SourceTitle = string.IsNullOrWhiteSpace(title) ? "Document" : title,
                    PageLabel = page.ToString(),
                    Content = part
                });
                page++;
            }
            return result;
        }
    }
}
