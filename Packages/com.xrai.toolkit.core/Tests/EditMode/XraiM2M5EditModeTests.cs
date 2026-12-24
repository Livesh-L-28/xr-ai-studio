using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Tools;
using XRAI.Toolkit.Runtime.Vision;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiM2M5EditModeTests
    {
        private sealed class EchoTool : IXraiToolHandler
        {
            public XraiToolDescriptor Descriptor { get; } = new XraiToolDescriptor
            {
                ToolId = "echo_tool",
                DisplayName = "Echo Tool",
                Kind = XraiToolKind.CSharpFunction,
                RequiresHumanConfirmation = true
            };

            public Task<XraiToolExecutionResult> ExecuteAsync(
                IReadOnlyDictionary<string, string> parameters,
                bool dryRun,
                CancellationToken cancellationToken)
            {
                parameters.TryGetValue("msg", out string msg);
                return Task.FromResult(new XraiToolExecutionResult
                {
                    Succeeded = true,
                    DryRun = dryRun,
                    Output = dryRun ? $"DRY_RUN:{msg}" : msg
                });
            }
        }

        [Test]
        public void TokenUsageTracker_CalculatesCostAndEnforcesBudget()
        {
            var tracker = new TokenUsageAndCostTracker { MaxBudgetUsd = 0.01, MaxTotalTokens = 2000 };
            tracker.SetRate("gpt-4", inputPer1MUsd: 10.0, outputPer1MUsd: 20.0);

            var r = tracker.Record("req-1", "openai", "gpt-4o", promptTokens: 500, completionTokens: 250, latencyMs: 120);
            Assert.AreEqual(750, r.TotalTokens);
            Assert.AreEqual(0.01, r.EstimatedCostUsd, 1e-6);
            Assert.IsTrue(tracker.IsWithinBudget());

            tracker.Record("req-2", "openai", "gpt-4o", promptTokens: 500, completionTokens: 250, latencyMs: 120);
            Assert.IsFalse(tracker.IsWithinBudget());
        }

        [Test]
        public async Task ToolRegistry_EnforcesAllowlistConfirmationAndAuditLog()
        {
            var reg = new XraiToolRegistry();
            reg.Register(new EchoTool(), allowExecution: false);

            var denied = await reg.InvokeAsync("echo_tool", "r1", new Dictionary<string, string> { { "msg", "hi" } });
            Assert.IsTrue(denied.Rejected);

            reg.SetAllowed("echo_tool", true);
            var needsConfirm = await reg.InvokeAsync("echo_tool", "r2", new Dictionary<string, string> { { "msg", "hi" } }, humanConfirmed: false);
            Assert.IsTrue(needsConfirm.Rejected);

            var dry = await reg.InvokeAsync("echo_tool", "r3", new Dictionary<string, string> { { "msg", "hi" } }, humanConfirmed: false, dryRun: true);
            Assert.IsTrue(dry.Succeeded);
            Assert.AreEqual("DRY_RUN:hi", dry.Output);

            var ok = await reg.InvokeAsync("echo_tool", "r4", new Dictionary<string, string> { { "msg", "hi" } }, humanConfirmed: true);
            Assert.IsTrue(ok.Succeeded);
            Assert.AreEqual("hi", ok.Output);
            Assert.AreEqual(4, reg.GetAuditLog().Count);
        }

        [Test]
        public void SpatialGroundingLabelMap_MapsDetectionsToSceneEntities()
        {
            var map = new SpatialGroundingLabelMap();
            map.BindLabel("valve", "scene_valve_01");

            var result = new VisionAnalysisResult
            {
                Succeeded = true,
                Task = VisionTaskKind.ObjectDetection,
                Detections = { new VisionDetectionBox { Label = "valve", Confidence = 0.92f } }
            };

            map.ApplyTo(result);
            Assert.AreEqual("scene_valve_01", result.Detections[0].MappedSceneEntityId);
        }
    }
}
