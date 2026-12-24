using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Templates;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiWorkflowRunnerIntegrationTests
    {
        [Test]
        public async Task WorkflowRunner_RecordsUsageIntoGlobalCostTracker()
        {
            var tracker = new XRAI.Toolkit.Runtime.Providers.TokenUsageAndCostTracker();
            var prev = WorkflowRunner.GlobalCostTracker;
            WorkflowRunner.GlobalCostTracker = tracker;
            try
            {
                var graph = ApplicationTemplateRegistry.Build("ai_chatbot");
                var res = await WorkflowRunner.ExecuteAsync(graph, "Hello from integration test");
                Assert.IsTrue(res.Succeeded, res.ErrorMessage);
                Assert.AreEqual(1, tracker.GetRecords().Count);
                Assert.AreEqual("mock", tracker.GetRecords()[0].ProviderId);
            }
            finally
            {
                WorkflowRunner.GlobalCostTracker = prev;
            }
        }

        [Test]
        public async Task WorkflowRunner_GlobalSemanticMemoryAndPiiRedaction_AreWired()
        {
            Assert.IsNotNull(WorkflowRunner.GlobalSemanticMemory);
            Assert.IsTrue(WorkflowRunner.EnablePiiRedaction);
            var graph = ApplicationTemplateRegistry.Build("ai_chatbot");
            var res = await WorkflowRunner.ExecuteAsync(graph, "Email me at alice@example.com");
            Assert.IsTrue(res.Succeeded, res.ErrorMessage);
        }
    }
}
