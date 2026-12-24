using System;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Voice;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiBatchE05G07J05J11Tests
    {
        [Test]
        public void WakeWordMatcher_ExtractsRemainder()
        {
            var matcher = new WakeWordMatcher { WakePhrase = "hey studio" };
            Assert.IsTrue(matcher.Matches("Hey Studio, check valve status", out var rem));
            Assert.AreEqual("check valve status", rem);
            Assert.IsFalse(matcher.Matches("just talking normally", out _));
        }

        [Test]
        public void ConversationSummarizer_RespectsCharBudget()
        {
            var turns = new[]
            {
                new ConversationTurn("user", "First question about pump pressure.", DateTime.UtcNow),
                new ConversationTurn("assistant", "Normal pressure is 40 PSI.", DateTime.UtcNow)
            };
            string summary = ConversationSummarizer.SummarizeTurns(turns, maxChars: 40);
            Assert.IsNotEmpty(summary);
            Assert.LessOrEqual(summary.Length, 40);
        }

        [Test]
        public void ToolCorrectnessEvaluator_ComputesAccuracy()
        {
            var report = ToolCorrectnessEvaluator.Evaluate(new[]
            {
                ("get_status", "get_status"),
                ("highlight", "other")
            });
            Assert.AreEqual(2, report.TotalCases);
            Assert.AreEqual(1, report.ExactMatches);
            Assert.AreEqual(0.5, report.Accuracy, 1e-6);
        }

        [Test]
        public void WorkflowVersionHistory_SavesAndRestoresSnapshot()
        {
            var history = new WorkflowVersionHistory();
            var g1 = new WorkflowGraph { WorkflowName = "Original" };
            history.SaveSnapshot("v1", g1);
            var g2 = new WorkflowGraph { WorkflowName = "Modified" };
            history.SaveSnapshot("v2", g2);

            var restored = history.Restore("v1");
            Assert.IsNotNull(restored);
            Assert.AreEqual("Original", restored.WorkflowName);
        }
    }
}
