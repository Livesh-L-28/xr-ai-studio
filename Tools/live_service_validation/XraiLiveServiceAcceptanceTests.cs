using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Voice;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.LiveServices
{
    /// <summary>Only actual HTTP services/models; no provider or transport doubles.</summary>
    public sealed class XraiLiveServiceAcceptanceTests
    {
        private static JObject Config => JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("XRAI_LIVE_CONFIG")
            ?? throw new InvalidOperationException("Live service orchestration is required.")));
        private static string Value(string key) => Config[key]?.Value<string>() ?? throw new InvalidOperationException("Missing live configuration: " + key);
        private static string VectorUrl(string engine) => Config["vector_urls"]?[engine]?.Value<string>() ?? throw new InvalidOperationException("Missing vector endpoint.");
        private static OllamaEmbeddingProvider Embeddings() => new OllamaEmbeddingProvider(Value("embedding_url"), Value("embedding_model"));
        private static HttpFaissVectorAdapter Adapter(string engine) => new HttpFaissVectorAdapter(VectorUrl(engine),
            timeout: TimeSpan.FromSeconds(60), backend: engine, tokenEnvVar: "XRAI_LIVE_VECTOR_TOKEN");
        private static void Record(string name, JObject evidence) => File.WriteAllText(Path.Combine(Value("evidence"), name + ".json"), evidence.ToString());

        [TestCase("faiss")]
        [TestCase("chroma")]
        [TestCase("qdrant")]
        [TestCase("pgvector")]
        public async Task RealVectorEmbeddingWorkflowAndComponentRoundtrip(string engine)
        {
            var timer = Stopwatch.StartNew();
            string collection = "unity-" + engine + "-" + Guid.NewGuid().ToString("N");
            string workflowCollection = collection + "-workflow";
            const string copper = "Copper wiring requires insulation to protect electrical conductors.";
            const string lantern = "The lantern beside the wooden door is blue.";
            var previousKnowledge = XraiToolkitServices.KnowledgeProvider;
            var previousProvider = XraiToolkitServices.Provider;
            var previousContext = XraiToolkitServices.ContextProvider;
            GameObject assistantObject = null;
            string session = null;
            using (var adapter = Adapter(engine))
            {
                try
                {
                    var provider = new ExternalVectorKnowledgeProvider(adapter, Embeddings(), -1f);
                    var rows = new[] {
                        new KnowledgeEvidence { DocumentId = "copper", ChunkId = "c1", SourceTitle = "Electrical manual", PageLabel = "2", Content = copper },
                        new KnowledgeEvidence { DocumentId = "lantern", ChunkId = "l1", SourceTitle = "Room inventory", PageLabel = "3", Content = lantern },
                        new KnowledgeEvidence { DocumentId = "tea", ChunkId = "t1", SourceTitle = "Kitchen guide", PageLabel = "4", Content = "Tea leaves are brewed with hot water." }
                    };
                    Assert.AreEqual(3, await provider.IndexChunksAsync(collection, rows));
                    var hits = await provider.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = collection, QueryText = copper, TopK = 1 }, CancellationToken.None);
                    Assert.AreEqual(KnowledgeRetrievalStatus.Succeeded, hits.Status);
                    Assert.AreEqual("copper", hits.Evidence[0].DocumentId);
                    Assert.AreEqual("Electrical manual", hits.Evidence[0].SourceTitle);
                    Assert.AreEqual("2", hits.Evidence[0].PageLabel);
                    var filtered = await provider.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = collection, QueryText = copper, TopK = 1,
                        Filters = new Dictionary<string,string> { ["document_id"] = "lantern" } }, CancellationToken.None);
                    Assert.AreEqual(1, filtered.Evidence.Count);
                    Assert.AreEqual("lantern", filtered.Evidence[0].DocumentId, "Metadata must filter before top-k selection");
                    var absent = await provider.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = collection, QueryText = copper,
                        Filters = new Dictionary<string,string> { ["document_id"] = "absent" } }, CancellationToken.None);
                    Assert.AreEqual(KnowledgeRetrievalStatus.Empty, absent.Status);
                    Assert.AreEqual(1, await adapter.DeleteDocumentAsync(collection, "tea"));
                    var deleted = await provider.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = collection, QueryText = "tea",
                        Filters = new Dictionary<string,string> { ["document_id"] = "tea" } }, CancellationToken.None);
                    Assert.AreEqual(KnowledgeRetrievalStatus.Empty, deleted.Status);
                    rows[0].Content = "Updated copper wiring manual: use a protective insulated sleeve.";
                    Assert.AreEqual(1, await provider.IndexChunksAsync(collection, new[] { rows[0] }));
                    var updated = await provider.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = collection, QueryText = rows[0].Content, TopK = 1 }, CancellationToken.None);
                    Assert.AreEqual(rows[0].Content, updated.Evidence[0].Content);
                    using (var reconnected = Adapter(engine))
                    {
                        var reopened = new ExternalVectorKnowledgeProvider(reconnected, Embeddings(), -1f);
                        Assert.AreEqual(2, (await reopened.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = collection, QueryText = lantern, TopK = 10 }, CancellationToken.None)).Evidence.Count);
                    }
                    using (var http = new HttpClient())
                    using (var unauthorized = await http.GetAsync(VectorUrl(engine) + "/health"))
                        Assert.AreEqual(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
                    using (var mismatch = new HttpFaissVectorAdapter(VectorUrl(engine), backend: engine == "faiss" ? "chroma" : "faiss", tokenEnvVar: "XRAI_LIVE_VECTOR_TOKEN"))
                    {
                        bool rejected = false;
                        try { await mismatch.QueryAsync(collection, await Embeddings().EmbedAsync(copper), 1); }
                        catch (HttpRequestException) { rejected = true; }
                        Assert.IsTrue(rejected, "A backend mismatch must fail the real HTTP request");
                    }
                    using (var cancelled = new CancellationTokenSource())
                    {
                        cancelled.Cancel();
                        bool rejected = false;
                        try { await provider.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = collection, QueryText = copper }, cancelled.Token); }
                        catch (OperationCanceledException) { rejected = true; }
                        Assert.IsTrue(rejected, "A pre-cancelled real retrieval must not return evidence");
                    }

                    // This executes the shipped workflow ingestion/indexing/retrieval methods, not a local fixture index.
                    var workflow = new WorkflowNode { NodeType = "rag", RetrievalMode = "external_rag", KnowledgeBaseId = workflowCollection,
                        VectorBackend = engine, VectorServiceUrl = VectorUrl(engine), VectorTokenEnvVarName = "XRAI_LIVE_VECTOR_TOKEN",
                        EmbeddingEndpointUrl = Value("embedding_url"), EmbeddingModel = Value("embedding_model"),
                        DocumentPath = Value("workflow_document"), TimeoutSeconds = 60f, TopK = 2, RetrievalThreshold = -1f };
                    Assert.Greater(await WorkflowRunner.IndexExternalRagDocumentAsync(workflow), 0);
                    var workflowResult = await WorkflowRunner.ExecuteRagNodeAsync(workflow, "blue lantern", CancellationToken.None);
                    Assert.AreEqual(KnowledgeRetrievalStatus.Succeeded, workflowResult.Status);
                    StringAssert.Contains("blue", workflowResult.Evidence[0].Content.ToLowerInvariant());

                    // Ordinary Unity assistant component -> real vector retrieval -> real local Ollama generation.
                    XraiToolkitServices.KnowledgeProvider = provider;
                    XraiToolkitServices.Provider = null;
                    XraiToolkitServices.ContextProvider = null;
                    assistantObject = new GameObject("live " + engine + " assistant");
                    var assistant = assistantObject.AddComponent<AiAssistantComponent>();
                    assistant.ConfigureProvider(LlmProviderKind.Ollama, Value("embedding_url"), Value("llm_model"),
                        "Answer using retrieved_evidence only. Reply in one short sentence. Do not invent facts.");
                    var serialized = new SerializedObject(assistant);
                    serialized.FindProperty("timeoutSeconds").floatValue = 120f;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    assistantObject.AddComponent<AiKnowledgeAssistantComponent>().ConfigureKnowledgeBase(collection);
                    session = assistant.SessionId;
                    int responses = 0, completions = 0;
                    assistant.OnResponse.AddListener(_ => responses++);
                    assistant.OnCompleted.AddListener(() => completions++);
                    var answer = await assistant.AskAsync("What color is the lantern beside the wooden door?");
                    Assert.AreEqual(AiRequestStatus.Succeeded, answer.Status, answer.Error?.Code);
                    StringAssert.Contains("blue", answer.Answer.ToLowerInvariant(),
                        "Live component answer must name the retrieved lantern color. Actual answer: " + answer.Answer);
                    Assert.AreEqual("ollama_local", answer.ResponseOrigin);
                    Assert.AreEqual(1, responses);
                    Assert.AreEqual(1, completions);
                    Assert.IsFalse(assistant.IsBusy);
                    Assert.AreEqual(2, SessionMemoryStore.GetTurns(session).Count);
                    Record("unity-vector-" + engine, new JObject { ["result"] = "PASSED", ["engine"] = engine,
                        ["embedding_provider"] = "Ollama all-minilm:22m", ["component_answer"] = answer.Answer,
                        ["workflow_evidence_count"] = workflowResult.Evidence.Count, ["elapsed_seconds"] = timer.Elapsed.TotalSeconds,
                        ["real_services"] = true, ["physical_device_tested"] = false });
                }
                finally
                {
                    if (assistantObject != null) UnityEngine.Object.DestroyImmediate(assistantObject);
                    if (session != null) SessionMemoryStore.ClearSession(session);
                    XraiToolkitServices.KnowledgeProvider = previousKnowledge;
                    XraiToolkitServices.Provider = previousProvider;
                    XraiToolkitServices.ContextProvider = previousContext;
                    await adapter.DeleteCollectionAsync(collection);
                    await adapter.DeleteCollectionAsync(workflowCollection);
                }
            }
        }

        [TestCase("docx")]
        [TestCase("html")]
        [TestCase("pdf")]
        public async Task ActualDocumentParserFeedsShippedWorkflowIngestion(string format)
        {
            string path = Config["documents"][format].Value<string>();
            string collection = "unity-document-" + format + "-" + Guid.NewGuid().ToString("N");
            var timer = Stopwatch.StartNew();
            using (var parser = new HttpDocumentParser(Value("processing_url") + "/ingest/document", "XRAI_LIVE_VECTOR_TOKEN"))
            using (var adapter = Adapter("faiss"))
            {
                try
                {
                    var parsed = await parser.IngestFileAsync(path, collection);
                    Assert.IsTrue(parsed.Success, parsed.ErrorMessage);
                    Assert.Greater(parsed.Chunks.Count, 0);
                    string extracted = string.Join(" ", parsed.Chunks.ConvertAll(chunk => chunk.Content));
                    StringAssert.Contains("ventilation", extracted);
                    StringAssert.DoesNotContain("hidden_secret_instruction", extracted);
                    var node = new WorkflowNode { NodeType = "rag", DocumentPath = path,
                        DocumentParserEndpoint = Value("processing_url") + "/ingest/document", DocumentParserTokenEnvVar = "XRAI_LIVE_VECTOR_TOKEN",
                        KnowledgeBaseId = collection, RetrievalMode = "external_rag", VectorBackend = "faiss", VectorServiceUrl = VectorUrl("faiss"),
                        VectorTokenEnvVarName = "XRAI_LIVE_VECTOR_TOKEN", EmbeddingEndpointUrl = Value("embedding_url"), EmbeddingModel = Value("embedding_model"),
                        RetrievalThreshold = -1f, TimeoutSeconds = 60f };
                    Assert.Greater(await WorkflowRunner.IndexExternalRagDocumentAsync(node), 0);
                    var retrieved = await WorkflowRunner.ExecuteRagNodeAsync(node, "What controls ventilation?", CancellationToken.None);
                    Assert.AreEqual(KnowledgeRetrievalStatus.Succeeded, retrieved.Status);
                    StringAssert.Contains("copper switch", retrieved.Evidence[0].Content.ToLowerInvariant());
                    using (var unauthenticated = new HttpDocumentParser(Value("processing_url") + "/ingest/document"))
                    {
                        var rejected = await unauthenticated.IngestFileAsync(path, collection);
                        Assert.IsFalse(rejected.Success);
                        StringAssert.Contains("401", rejected.ErrorMessage);
                    }
                    using (var cancelled = new CancellationTokenSource())
                    {
                        cancelled.Cancel();
                        bool rejected = false;
                        try { await parser.IngestFileAsync(path, collection, cancellationToken: cancelled.Token); }
                        catch (OperationCanceledException) { rejected = true; }
                        Assert.IsTrue(rejected);
                    }
                    Record("unity-document-" + format, new JObject { ["result"] = "PASSED", ["format"] = format,
                        ["parsed_chunks"] = parsed.Chunks.Count, ["workflow_evidence_count"] = retrieved.Evidence.Count,
                        ["elapsed_seconds"] = timer.Elapsed.TotalSeconds, ["real_parser"] = true,
                        ["real_ollama_embeddings"] = true, ["real_faiss"] = true });
                }
                finally { await adapter.DeleteCollectionAsync(collection); }
            }
        }

        [Test]
        public async Task RealKokoroWhisperRoundtripThroughUnityRestProviders()
        {
            const string phrase = "The blue lantern is beside the wooden door.";
            var tts = new RestTextToSpeechProvider(Value("voice_url") + "/tts", new VoiceConfiguration { TimeoutSeconds = 120, VoiceId = "af_heart" });
            var stt = new RestSpeechToTextProvider(Value("voice_url") + "/stt");
            var timer = Stopwatch.StartNew();
            var synthesized = await tts.SynthesizeAsync(new VoiceRequest { SessionId = "unity-live-voice", Text = phrase }, CancellationToken.None);
            Assert.IsTrue(synthesized.Succeeded, synthesized.Error?.Code);
            Assert.Greater(synthesized.SynthesizedAudioWav.Length, 1000);
            Assert.AreEqual("RIFF", System.Text.Encoding.ASCII.GetString(synthesized.SynthesizedAudioWav, 0, 4));
            var transcript = await stt.TranscribeAsync(new VoiceRequest { SessionId = "unity-live-voice", AudioWavBytes = synthesized.SynthesizedAudioWav }, CancellationToken.None);
            Assert.IsTrue(transcript.Succeeded, transcript.Error?.Code);
            foreach (string word in new[] { "blue", "lantern", "wooden", "door" }) StringAssert.Contains(word, transcript.Transcript.ToLowerInvariant());
            File.WriteAllBytes(Path.Combine(Value("evidence"), "unity-kokoro.wav"), synthesized.SynthesizedAudioWav);
            Record("unity-voice-roundtrip", new JObject { ["result"] = "PASSED", ["transcript"] = transcript.Transcript,
                ["tts_latency_ms"] = synthesized.LatencyMs, ["elapsed_seconds"] = timer.Elapsed.TotalSeconds,
                ["audio_bytes"] = synthesized.SynthesizedAudioWav.Length, ["microphone_tested"] = false,
                ["speaker_tested"] = false, ["gpu_tested"] = false });
        }

        [Test]
        public async Task RealVoiceMalformedInputAndCancellationRecover()
        {
            var tts = new RestTextToSpeechProvider(Value("voice_url") + "/tts", new VoiceConfiguration { TimeoutSeconds = 120, VoiceId = "af_heart" });
            var stt = new RestSpeechToTextProvider(Value("voice_url") + "/stt");
            var bad = await stt.TranscribeAsync(new VoiceRequest { AudioWavBytes = new byte[] { 1, 2, 3 } }, CancellationToken.None);
            Assert.IsFalse(bad.Succeeded);
            Assert.AreEqual("HTTP_400", bad.Error.Code);
            using (var cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel();
                var ttsCancelled = await tts.SynthesizeAsync(new VoiceRequest { Text = "Cancellation check." }, cancelled.Token);
                Assert.IsFalse(ttsCancelled.Succeeded);
                Assert.AreEqual("TTS_CANCELLED", ttsCancelled.Error.Code);
                var sttCancelled = await stt.TranscribeAsync(new VoiceRequest { AudioWavBytes = new byte[] { 1, 2, 3 } }, cancelled.Token);
                Assert.IsFalse(sttCancelled.Succeeded);
                Assert.IsEmpty(sttCancelled.Transcript);
            }
            var recovered = await tts.SynthesizeAsync(new VoiceRequest { Text = "The blue lantern is beside the wooden door." }, CancellationToken.None);
            Assert.IsTrue(recovered.Succeeded, recovered.Error?.Code);
            Assert.IsTrue((await stt.TranscribeAsync(new VoiceRequest { AudioWavBytes = recovered.SynthesizedAudioWav }, CancellationToken.None)).Succeeded);
            Record("unity-voice-errors", new JObject { ["result"] = "PASSED", ["malformed_wav_status"] = "HTTP_400",
                ["pre_cancelled_stt_rejected"] = true, ["pre_cancelled_tts_rejected"] = true, ["recovery"] = true });
        }
    }
}
