using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Validation;
using XRAI.Toolkit.Runtime.Voice;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class ComponentCustomizationIntegrationTests
    {
        [Test]
        public void ConfigResolver_EnforcesDeterministicPrecedence()
        {
            var profile = ScriptableObject.CreateInstance<LlmProviderProfileAsset>();
            profile.providerKind = LlmProviderKind.Ollama;
            profile.endpointUrl = "http://profile-host:11434";
            profile.model = "profile-model";
            profile.temperature = 0.5f;
            profile.topP = 0.8f;

            var node = new WorkflowNode
            {
                NodeType = "llm",
                ProviderMode = "ollama",
                EndpointUrl = "http://node-host:11434",
                Model = "node-model",
                Temperature = 0.1f,
                OverrideEndpointUrl = false,
                OverrideModel = true,
                OverrideGenerationParams = false
            };

            // Without deployment override: Model overridden by node, Endpoint & Temp inherited from profile
            LlmGenerationOptions resolved1 = XraiConfigResolver.ResolveLlmOptions(node, profile, null);
            Assert.AreEqual("http://profile-host:11434", resolved1.EndpointUrl);
            Assert.AreEqual("node-model", resolved1.Model);
            Assert.AreEqual(0.5f, resolved1.Temperature, 0.001f);
            Assert.AreEqual(0.8f, resolved1.TopP, 0.001f);

            // With deployment override: endpoint overridden for environment
            var dep = ScriptableObject.CreateInstance<DeploymentProfileAsset>();
            dep.environment = DeploymentEnvironmentKind.QuestLocalhost;
            dep.overrideBaseEndpoint = "http://192.168.1.50:11434";
            LlmGenerationOptions resolved2 = XraiConfigResolver.ResolveLlmOptions(node, profile, dep);
            Assert.AreEqual("http://192.168.1.50:11434", resolved2.EndpointUrl);

            UnityEngine.Object.DestroyImmediate(profile);
            UnityEngine.Object.DestroyImmediate(dep);
        }

        [Test]
        public void SchemaValidatorEngine_ValidatesTypedFieldsRangesEnumsAndStrictUnknowns()
        {
            var schema = ScriptableObject.CreateInstance<StructuredSchemaAsset>();
            schema.schemaName = "EquipmentAction";
            schema.strictUnknownFields = true;
            schema.fields.Add(new SchemaFieldRule { fieldName = "answer", fieldType = SchemaFieldType.String, required = true, minLength = 2 });
            schema.fields.Add(new SchemaFieldRule { fieldName = "temp", fieldType = SchemaFieldType.Integer, required = true, hasMin = true, minValue = 16, hasMax = true, maxValue = 30 });
            schema.fields.Add(new SchemaFieldRule { fieldName = "mode", fieldType = SchemaFieldType.String, required = true, enumValues = { "cool", "dry", "fan" } });

            Assert.IsTrue(SchemaValidatorEngine.ValidateAgainstSchema("{\"answer\":\"Set to 22C\",\"temp\":22,\"mode\":\"cool\"}", schema).IsValid);

            // Out of range, bad enum, unknown field, malformed JSON
            Assert.IsFalse(SchemaValidatorEngine.ValidateAgainstSchema("{\"answer\":\"ok\",\"temp\":40,\"mode\":\"cool\"}", schema).IsValid);
            Assert.IsFalse(SchemaValidatorEngine.ValidateAgainstSchema("{\"answer\":\"ok\",\"temp\":22,\"mode\":\"invalid\"}", schema).IsValid);
            Assert.IsFalse(SchemaValidatorEngine.ValidateAgainstSchema("{\"answer\":\"ok\",\"temp\":22,\"mode\":\"cool\",\"extra\":1}", schema).IsValid);
            Assert.IsFalse(SchemaValidatorEngine.ValidateAgainstSchema("{bad", schema).IsValid);

            StringAssert.Contains("\"additionalProperties\": false", schema.ExportJsonSchema());
            UnityEngine.Object.DestroyImmediate(schema);
        }

        [Test]
        public void DocumentIngestion_SentenceAndParagraphChunking_And_TtsSentenceSplit()
        {
            string path = Path.Combine(Path.GetTempPath(), $"xrai_chunk_{Guid.NewGuid():N}.txt");
            try
            {
                File.WriteAllText(path,
                    "First paragraph sentence one. First paragraph sentence two.\n\n" +
                    "Second paragraph sentence one. Second paragraph sentence two.");
                DocumentIngestionResult para = DocumentIngestionService.IngestFile(path, "kb-p", 90, 0, ChunkingStrategy.Paragraph);
                Assert.IsTrue(para.Success);
                Assert.AreEqual(2, para.Chunks.Count);

                DocumentIngestionResult sent = DocumentIngestionService.IngestFile(path, "kb-s", 80, 0, ChunkingStrategy.Sentence);
                Assert.IsTrue(sent.Success);
                Assert.GreaterOrEqual(sent.Chunks.Count, 2);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }

            var segments = RestTextToSpeechProvider.SplitSentences("<think>hidden</think>First sentence. Second sentence.", 25);
            Assert.AreEqual(2, segments.Count);
            Assert.AreEqual("First sentence.", segments[0]);
            Assert.AreEqual("Second sentence.", segments[1]);
        }

        [Test]
        public void WorkflowAsset_ProfilePersistence_And_MultiComponentConfigResolution()
        {
            var wfAsset = ScriptableObject.CreateInstance<WorkflowAsset>();
            var llmProf = ScriptableObject.CreateInstance<LlmProviderProfileAsset>();
            llmProf.name = "SharedOllama";
            llmProf.model = "qwen3:4b";

            var kbProf = ScriptableObject.CreateInstance<KnowledgeBaseProfileAsset>();
            kbProf.name = "ManualsKB";
            kbProf.knowledgeBaseId = "kb-manuals";
            kbProf.topK = 6;

            var spProf = ScriptableObject.CreateInstance<SystemPromptTemplateAsset>();
            spProf.name = "SafetyPrompt";
            spProf.assistantRole = "Safety Officer";
            spProf.instructions = "Verify lockout before maintenance.";

            var memProf = ScriptableObject.CreateInstance<MemoryProfileAsset>();
            memProf.name = "ShortMemory";
            memProf.maxTurns = 4;
            memProf.historyTokenBudget = 800;

            var sttProf = ScriptableObject.CreateInstance<SttProviderProfileAsset>();
            sttProf.name = "WhisperLocal";
            sttProf.endpointUrl = "http://127.0.0.1:8781/stt";
            sttProf.model = "tiny.en";

            var ttsProf = ScriptableObject.CreateInstance<TtsProviderProfileAsset>();
            ttsProf.name = "KokoroLocal";
            ttsProf.endpointUrl = "http://127.0.0.1:8781/tts";
            ttsProf.voiceId = "af_heart";

            wfAsset.RegisterProfile(llmProf);
            wfAsset.RegisterProfile(kbProf);
            wfAsset.RegisterProfile(spProf);
            wfAsset.RegisterProfile(memProf);
            wfAsset.RegisterProfile(sttProf);
            wfAsset.RegisterProfile(ttsProf);

            Assert.AreSame(llmProf, wfAsset.ResolveProfile<LlmProviderProfileAsset>("SharedOllama"));
            Assert.AreSame(kbProf, wfAsset.ResolveProfile<KnowledgeBaseProfileAsset>("ManualsKB"));

            var ragNode = new WorkflowNode { NodeType = "rag", OverrideProfileSettings = false };
            var ragCfg = XraiConfigResolver.ResolveKnowledgeSettings(ragNode, kbProf);
            Assert.AreEqual("kb-manuals", ragCfg.kbId);
            Assert.AreEqual(6, ragCfg.topK);

            var spNode = new WorkflowNode { NodeType = "system_prompt", OverrideProfileSettings = false };
            var spCfg = XraiConfigResolver.ResolveSystemPrompt(spNode, spProf);
            Assert.AreEqual("Safety Officer", spCfg.role);

            var memNode = new WorkflowNode { NodeType = "memory", OverrideProfileSettings = true, MaxRetainedTurns = 12, HistoryTokenBudget = 2000 };
            var memCfg = XraiConfigResolver.ResolveMemorySettings(memNode, memProf);
            Assert.AreEqual(12, memCfg.maxTurns);
            Assert.AreEqual(2000, memCfg.tokenBudget);

            var sttNode = new WorkflowNode { NodeType = "speech_to_text", OverrideProfileSettings = false };
            var sttCfg = XraiConfigResolver.ResolveSttSettings(sttNode, sttProf);
            Assert.AreEqual("http://127.0.0.1:8781/stt", sttCfg.endpoint);
            Assert.AreEqual("tiny.en", sttCfg.model);

            var ttsNode = new WorkflowNode { NodeType = "text_to_speech", OverrideProfileSettings = false };
            var ttsCfg = XraiConfigResolver.ResolveTtsSettings(ttsNode, ttsProf);
            Assert.AreEqual("http://127.0.0.1:8781/tts", ttsCfg.endpoint);
            Assert.AreEqual("af_heart", ttsCfg.voiceId);

            UnityEngine.Object.DestroyImmediate(wfAsset);
            UnityEngine.Object.DestroyImmediate(llmProf);
            UnityEngine.Object.DestroyImmediate(kbProf);
            UnityEngine.Object.DestroyImmediate(spProf);
            UnityEngine.Object.DestroyImmediate(memProf);
            UnityEngine.Object.DestroyImmediate(sttProf);
            UnityEngine.Object.DestroyImmediate(ttsProf);
        }
    }
}
