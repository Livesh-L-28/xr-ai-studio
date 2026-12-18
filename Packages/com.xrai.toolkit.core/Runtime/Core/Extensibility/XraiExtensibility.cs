using System;
using System.Collections.Generic;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.Runtime.Extensibility
{
    /// <summary>
    /// Public extension registry allowing third-party developers to register custom
    /// LLM, Embedding, Knowledge, STT, and TTS providers without modifying com.xrai.toolkit.core.
    /// </summary>
    public static class XraiProviderRegistry
    {
        private static readonly object SyncLock = new object();
        private static readonly Dictionary<string, Func<LlmGenerationOptions, IAiAssistantProvider>> LlmFactories =
            new Dictionary<string, Func<LlmGenerationOptions, IAiAssistantProvider>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Func<IEmbeddingProvider>> EmbeddingFactories =
            new Dictionary<string, Func<IEmbeddingProvider>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Func<IKnowledgeProvider>> KnowledgeFactories =
            new Dictionary<string, Func<IKnowledgeProvider>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Func<ISpeechToTextProvider>> SttFactories =
            new Dictionary<string, Func<ISpeechToTextProvider>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Func<ITextToSpeechProvider>> TtsFactories =
            new Dictionary<string, Func<ITextToSpeechProvider>>(StringComparer.OrdinalIgnoreCase);

        public static void RegisterLlmProvider(string id, Func<LlmGenerationOptions, IAiAssistantProvider> factory)
        {
            if (string.IsNullOrWhiteSpace(id) || factory == null) throw new ArgumentException("Provider id and factory are required.");
            lock (SyncLock) { LlmFactories[id.Trim()] = factory; }
        }

        public static bool TryCreateLlmProvider(string id, LlmGenerationOptions options, out IAiAssistantProvider provider)
        {
            provider = null;
            if (string.IsNullOrWhiteSpace(id)) return false;
            Func<LlmGenerationOptions, IAiAssistantProvider> f;
            lock (SyncLock) { LlmFactories.TryGetValue(id.Trim(), out f); }
            if (f == null) return false;
            provider = f(options);
            return provider != null;
        }

        public static void RegisterEmbeddingProvider(string id, Func<IEmbeddingProvider> factory)
        {
            if (!string.IsNullOrWhiteSpace(id) && factory != null) lock (SyncLock) { EmbeddingFactories[id.Trim()] = factory; }
        }

        public static void RegisterKnowledgeProvider(string id, Func<IKnowledgeProvider> factory)
        {
            if (!string.IsNullOrWhiteSpace(id) && factory != null) lock (SyncLock) { KnowledgeFactories[id.Trim()] = factory; }
        }

        public static void RegisterSttProvider(string id, Func<ISpeechToTextProvider> factory)
        {
            if (!string.IsNullOrWhiteSpace(id) && factory != null) lock (SyncLock) { SttFactories[id.Trim()] = factory; }
        }

        public static void RegisterTtsProvider(string id, Func<ITextToSpeechProvider> factory)
        {
            if (!string.IsNullOrWhiteSpace(id) && factory != null) lock (SyncLock) { TtsFactories[id.Trim()] = factory; }
        }

        public static IReadOnlyCollection<string> RegisteredLlmProviderIds
        {
            get { lock (SyncLock) { return new List<string>(LlmFactories.Keys); } }
        }
    }
}
