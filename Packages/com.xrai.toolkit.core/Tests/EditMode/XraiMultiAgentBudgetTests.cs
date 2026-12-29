using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Agents;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiMultiAgentBudgetTests
    {
        private sealed class DelegateProvider : IAiAssistantProvider
        {
            public string ProviderName => "BudgetRegressionProvider";
            public Func<AiQueryRequest, CancellationToken, Task<AiQueryResponse>> Handler;
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken)
                => Handler(request, cancellationToken);
        }

        private static AiQueryResponse Success(string answer = "done")
            => new AiQueryResponse { Status = AiRequestStatus.Succeeded, Answer = answer };

        private static void Add(MultiAgentOrchestrator runner, string id,
            Func<AiQueryRequest, CancellationToken, Task<AiQueryResponse>> handler)
            => runner.RegisterAgent(new AgentRoleSpec { AgentId = id, Provider = new DelegateProvider { Handler = handler } });

        [Test]
        public async Task StepLimit_DoesNotReportTruncatedChainAsSuccess()
        {
            var runner = new MultiAgentOrchestrator { MaxSteps = 1 };
            int secondCalls = 0;
            Add(runner, "first", (r, ct) => Task.FromResult(Success()));
            Add(runner, "second", (r, ct) => { secondCalls++; return Task.FromResult(Success()); });
            var result = await runner.RunSequentialAsync("task", "session");
            Assert.IsFalse(result.Succeeded);
            Assert.IsTrue(result.BudgetExceeded);
            Assert.AreEqual(1, result.Trace.Count);
            Assert.AreEqual(0, secondCalls);
        }

        [TestCase(0)]
        [TestCase(-1)]
        public async Task InvalidStepBudget_DoesNotInvokeProvider(int maxSteps)
        {
            var runner = new MultiAgentOrchestrator { MaxSteps = maxSteps };
            Add(runner, "first", (r, ct) => throw new InvalidOperationException("Must not run"));
            var result = await runner.RunSequentialAsync("task", "session");
            Assert.IsFalse(result.Succeeded);
            Assert.IsTrue(result.BudgetExceeded);
            Assert.IsEmpty(result.Trace);
        }

        [TestCase(0)]
        [TestCase(-1)]
        public async Task InvalidTimeBudget_DoesNotInvokeProvider(int seconds)
        {
            var runner = new MultiAgentOrchestrator { TimeBudget = TimeSpan.FromSeconds(seconds) };
            Add(runner, "first", (r, ct) => throw new InvalidOperationException("Must not run"));
            var result = await runner.RunSequentialAsync("task", "session");
            Assert.IsTrue(result.BudgetExceeded);
            Assert.IsEmpty(result.Trace);
        }

        [Test]
        public async Task Deadline_ReturnsWhenProviderIgnoresCancellation_AndIgnoresLateFault()
        {
            var runner = new MultiAgentOrchestrator { TimeBudget = TimeSpan.FromMilliseconds(50) };
            var pending = new TaskCompletionSource<AiQueryResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            CancellationToken providerToken = default;
            Add(runner, "slow", (r, ct) => { providerToken = ct; return pending.Task; });
            var watch = Stopwatch.StartNew();
            var result = await runner.RunSequentialAsync("task", "session");
            Assert.IsFalse(result.Succeeded);
            Assert.IsTrue(result.BudgetExceeded);
            Assert.IsTrue(providerToken.IsCancellationRequested);
            Assert.AreEqual(1, result.Trace.Count);
            Assert.IsFalse(result.Trace[0].Succeeded);
            Assert.Less(watch.Elapsed.TotalSeconds, 5);
            pending.SetException(new InvalidOperationException("late provider failure"));
            await Task.Delay(20);
            Assert.IsFalse(result.Succeeded);
            Assert.IsEmpty(result.FinalOutput);
        }

        [Test]
        public async Task Deadline_CancelsCooperativeProvider()
        {
            var runner = new MultiAgentOrchestrator { TimeBudget = TimeSpan.FromMilliseconds(50) };
            Add(runner, "slow", async (r, ct) => { await Task.Delay(Timeout.Infinite, ct); return Success(); });
            var result = await runner.RunSequentialAsync("task", "session");
            Assert.IsTrue(result.BudgetExceeded);
            Assert.IsFalse(result.Succeeded);
        }

        [Test]
        public async Task CallerCancellation_PropagatesForUncooperativeProvider()
        {
            var runner = new MultiAgentOrchestrator { TimeBudget = TimeSpan.FromSeconds(10) };
            var pending = new TaskCompletionSource<AiQueryResponse>();
            Add(runner, "slow", (r, ct) => pending.Task);
            using (var cancellation = new CancellationTokenSource())
            {
                var run = runner.RunSequentialAsync("task", "session", cancellation.Token);
                cancellation.Cancel();
                bool cancelled = false;
                try { await run; }
                catch (OperationCanceledException ex) { cancelled = true; Assert.AreEqual(cancellation.Token, ex.CancellationToken); }
                Assert.IsTrue(cancelled);
            }
            pending.SetException(new InvalidOperationException("late cancelled provider failure"));
        }

        [Test]
        public async Task PreCancelledCaller_DoesNotInvokeProvider()
        {
            var runner = new MultiAgentOrchestrator();
            Add(runner, "first", (r, ct) => throw new InvalidOperationException("Must not run"));
            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                bool cancelled = false;
                try { await runner.RunSequentialAsync("task", "session", cancellation.Token); }
                catch (OperationCanceledException) { cancelled = true; }
                Assert.IsTrue(cancelled);
            }
        }

        [Test]
        public async Task CompleteChain_PassesPreviousOutputAndRecordsSuccess()
        {
            var runner = new MultiAgentOrchestrator { MaxSteps = 2 };
            Add(runner, "first", (r, ct) => Task.FromResult(Success("first output")));
            Add(runner, "second", (r, ct) =>
            {
                StringAssert.Contains("first output", r.Question);
                Assert.AreEqual("session", r.SessionId);
                return Task.FromResult(Success("final output"));
            });
            var result = await runner.RunSequentialAsync("task", "session");
            Assert.IsTrue(result.Succeeded);
            Assert.IsFalse(result.BudgetExceeded);
            Assert.AreEqual("final output", result.FinalOutput);
            Assert.AreEqual(2, result.Trace.Count);
        }

        [Test]
        public async Task ProviderFailure_StopsChainWithFailedTrace()
        {
            var runner = new MultiAgentOrchestrator();
            Add(runner, "broken", (r, ct) => throw new InvalidOperationException("provider failed"));
            Add(runner, "second", (r, ct) => throw new InvalidOperationException("Must not run"));
            var result = await runner.RunSequentialAsync("task", "session");
            Assert.IsFalse(result.Succeeded);
            Assert.AreEqual(1, result.Trace.Count);
            StringAssert.Contains("provider failed", result.Trace[0].ErrorMessage);
        }
    }
}
