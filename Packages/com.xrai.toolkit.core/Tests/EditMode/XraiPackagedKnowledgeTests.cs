using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiPackagedKnowledgeTests
    {
        private string _folder;
        private GameObject _first;
        private GameObject _second;
        private IAiAssistantProvider _previousProvider;
        private IKnowledgeProvider _previousKnowledge;

        [SetUp]
        public void SetUp()
        {
            _folder = "Assets/KnowledgeValidation_" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(_folder);
            _previousProvider = XraiToolkitServices.Provider;
            _previousKnowledge = XraiToolkitServices.KnowledgeProvider;
        }

        [TearDown]
        public void TearDown()
        {
            if (_first != null) UnityEngine.Object.DestroyImmediate(_first);
            if (_second != null) UnityEngine.Object.DestroyImmediate(_second);
            XraiToolkitServices.Provider = _previousProvider;
            XraiToolkitServices.KnowledgeProvider = _previousKnowledge;
            AssetDatabase.DeleteAsset(_folder);
        }

        private TextAsset Document(string name, string text)
        {
            string path = _folder + "/" + name + ".txt";
            File.WriteAllText(path, text);
            AssetDatabase.ImportAsset(path);
            return AssetDatabase.LoadAssetAtPath<TextAsset>(path);
        }

        [Test]
        public async Task DocumentsRemainLocalToTheirAssistant()
        {
            _first = new GameObject("first");
            _second = new GameObject("second");
            var first = _first.AddComponent<AiKnowledgeAssistantComponent>();
            var second = _second.AddComponent<AiKnowledgeAssistantComponent>();
            first.ConfigureKnowledgeBase("first-kb");
            second.ConfigureKnowledgeBase("second-kb");
            first.BindDocument(Document("first", "First manual: copper wiring is insulated."));
            second.BindDocument(Document("second", "Second manual: cobalt glass is blue."));
            Assert.AreSame(_previousKnowledge, XraiToolkitServices.KnowledgeProvider);
            var copper = await first.RetrieveAsync("copper");
            var other = await second.RetrieveAsync("copper");
            Assert.AreEqual(KnowledgeRetrievalStatus.Succeeded, copper.Status);
            Assert.AreEqual(KnowledgeRetrievalStatus.Empty, other.Status);
        }

        [Test]
        public async Task SerializedPrefabReloadReconstructsItsDocumentIndex()
        {
            _first = new GameObject("saved assistant");
            var knowledge = _first.AddComponent<AiKnowledgeAssistantComponent>();
            knowledge.ConfigureKnowledgeBase("saved-kb");
            knowledge.BindDocument(Document("manual", "The blue switch controls ventilation."));
            string path = _folder + "/Assistant.prefab";
            PrefabUtility.SaveAsPrefabAsset(_first, path);
            UnityEngine.Object.DestroyImmediate(_first);
            _first = null;
            var loaded = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var result = await loaded.GetComponent<AiKnowledgeAssistantComponent>().RetrieveAsync("ventilation");
                Assert.AreEqual(KnowledgeRetrievalStatus.Succeeded, result.Status);
                StringAssert.Contains("ventilation", result.Evidence[0].Content);
            }
            finally { PrefabUtility.UnloadPrefabContents(loaded); }
        }

        [Test]
        public async Task OrdinaryAssistantInputAbstainsWhenDocumentHasNoEvidence()
        {
            _first = new GameObject("grounded assistant");
            var assistant = _first.AddComponent<AiAssistantComponent>();
            var knowledge = _first.AddComponent<AiKnowledgeAssistantComponent>();
            knowledge.BindDocument(Document("manual", "Copper wiring is insulated."));
            var capture = new CaptureProvider();
            XraiToolkitServices.Provider = capture;
            var response = await assistant.AskAsync("astronomy");
            Assert.AreEqual(AiRequestStatus.ClarificationRequired, response.Status);
            Assert.AreEqual(0, capture.Calls);
        }

        [Test]
        public void DefaultAssistantAndMemorySessionsAreIsolatedAcrossInstances()
        {
            _first = new GameObject("first assistant");
            _second = new GameObject("second assistant");
            var firstAssistant = _first.AddComponent<AiAssistantComponent>();
            var secondAssistant = _second.AddComponent<AiAssistantComponent>();
            var firstMemory = _first.AddComponent<AiMemoryComponent>();
            var secondMemory = _second.AddComponent<AiMemoryComponent>();
            firstMemory.RecordUserTurn("private first message");
            Assert.AreNotEqual(firstAssistant.SessionId, secondAssistant.SessionId);
            Assert.AreEqual(1, firstMemory.GetTurns().Count);
            Assert.AreEqual(0, secondMemory.GetTurns().Count);
            firstMemory.ClearMemory();
            secondMemory.ClearMemory();
        }

        private sealed class CaptureProvider : IAiAssistantProvider
        {
            public int Calls;
            public string ProviderName => "unit-test";
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken ct)
            {
                Calls++;
                return new MockAiAssistantProvider().QueryAsync(request, ct);
            }
        }
    }
}
