using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Agents;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Safety;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiWorkstreams126Tests
    {
        private sealed class EchoAgentProvider : IAiAssistantProvider
        {
            public string ProviderName => "echo_agent";
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken) =>
                Task.FromResult(new AiQueryResponse { Status = AiRequestStatus.Succeeded, Answer = $"handled:{request.Question.Contains("Agent Memory")}" });
        }

        [Test]
        public void CloudAdapters_BuildAndParseGeminiClaudeAzureContracts()
        {
            string gUrl = CloudLlmProviderAdapters.BuildGeminiGenerateUrl("gemini-2.0-flash", "k");
            Assert.IsTrue(gUrl.Contains("gemini-2.0-flash:generateContent"));
            string gBody = CloudLlmProviderAdapters.BuildGeminiRequestJson("hello", "sys");
            Assert.IsTrue(gBody.Contains("systemInstruction"));
            Assert.AreEqual("hi", CloudLlmProviderAdapters.ParseGeminiResponseText("{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"hi\"}]}}]}"));

            string cBody = CloudLlmProviderAdapters.BuildClaudeRequestJson("claude-3-5-sonnet", "hello", "sys");
            Assert.IsTrue(cBody.Contains("claude-3-5-sonnet"));
            Assert.AreEqual("ok", CloudLlmProviderAdapters.ParseClaudeResponseText("{\"content\":[{\"text\":\"ok\"}]}"));

            string aUrl = CloudLlmProviderAdapters.BuildAzureOpenAiChatUrl("https://demo.openai.azure.com/", "gpt4o");
            Assert.IsTrue(aUrl.Contains("/openai/deployments/gpt4o/chat/completions"));
        }

        [Test]
        public async Task SupervisorAgent_IsolatesPerAgentMemoryAndRejectsUnknown()
        {
            var sup = new SupervisorAgentService();
            sup.RegisterSpecialist(new AgentRoleSpec { AgentId = "researcher", Role = "Research", SystemInstruction = "Research", Provider = new EchoAgentProvider() });

            var unknown = await sup.DispatchAsync("missing", "task", "sess-sup-1");
            Assert.IsFalse(unknown.Succeeded);

            var first = await sup.DispatchAsync("researcher", "first", "sess-sup-1");
            Assert.IsTrue(first.Succeeded);
            Assert.AreEqual("handled:False", first.Output);

            var second = await sup.DispatchAsync("researcher", "second", "sess-sup-1");
            Assert.IsTrue(second.Succeeded);
            Assert.AreEqual("handled:True", second.Output);
        }

        [Test]
        public void PiiRedaction_MasksEmailBearerApiKeyAndPhone()
        {
            string raw = "Contact alice@example.com or +1 555-234-5678 with Bearer abcdef123456 and sk-1234567890abcdef";
            string redacted = PiiRedactionService.Redact(raw);
            Assert.IsFalse(redacted.Contains("alice@example.com"));
            Assert.IsFalse(redacted.Contains("abcdef123456"));
            Assert.IsFalse(redacted.Contains("sk-1234567890abcdef"));
            Assert.IsTrue(redacted.Contains("[REDACTED_EMAIL]"));
            Assert.IsTrue(redacted.Contains("[REDACTED_TOKEN]"));
            Assert.IsTrue(redacted.Contains("[REDACTED_API_KEY]"));
            Assert.IsTrue(redacted.Contains("[REDACTED_PHONE]"));
        }
    }
}
