using System;
using System.Collections.Generic;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.VRBuilder.Editor.MenuItems;

namespace XRAI.Toolkit.Tests.EditMode
{
    public class ToolkitPhase4EditModeTests
    {
        [SetUp]
        public void SetUp() => ContextManager.ResetAll();

        [Test]
        public void ContextBuilder_EnforcesSizeLimits_AndDetectsStaleObservations()
        {
            var staleDesc = new SemanticObjectDescriptor
            {
                ObjectId = "sensor-1",
                ObservedState = new Dictionary<string, string> { { "temp", "28C" } },
                ObservedAtUtc = DateTime.UtcNow.AddMinutes(-5)
            };

            var opts = new ContextEngineeringOptions { MaxProperties = 3, StaleThresholdSeconds = 60.0 };
            XrContextSnapshot snap = new ContextBuilder(opts)
                .AddContributor(new ObservedStateProvider(() => new[] { staleDesc }))
                .AddContributor(new ProcedureContextProvider { ApplicationId = "app", UserGoal = "cool" })
                .Build("s1", "p1", "step1");

            Assert.AreEqual("true", snap.Properties["observation_stale"]);
            Assert.LessOrEqual(snap.Properties.Count, 3);
        }

        [Test]
        public void ContextManager_IsolatesInteractionsBySession_AndDistinguishesObservedVsTargetState()
        {
            ContextManager.RegisterObject(new SemanticObjectDescriptor
            {
                ObjectId = "unit-a",
                ObservedState = new Dictionary<string, string> { { "temperature_c", "28" } },
                TargetState = new Dictionary<string, string> { { "temperature_c", "24" } },
                AllowedActions = new List<string> { "temp_down" },
                ObservedAtUtc = DateTime.UtcNow
            });

            ContextManager.RecordInteraction("sess-1", "unit-a", "press_power");
            var mgr = new ContextManager();

            XrContextSnapshot s1 = mgr.CaptureContext("sess-1", "proc-cool", "step-1");
            XrContextSnapshot s2 = mgr.CaptureContext("sess-2", "proc-cool", "step-1");

            Assert.AreEqual("28", s1.Properties["observed:unit-a.temperature_c"]);
            Assert.AreEqual("24", s1.Properties["target:unit-a.temperature_c"]);
            Assert.IsTrue(s1.Properties.ContainsKey("recent_interactions"));
            Assert.IsFalse(s2.Properties.ContainsKey("recent_interactions"));
        }

        [Test]
        public void ContextMenuItems_ExposeExpectedCategories()
        {
            Assert.AreEqual("XR AI Toolkit/Context/Capture XR Context", new CaptureXrContextMenuItem().DisplayedName);
            Assert.AreEqual("XR AI Toolkit/Context/Update Session Context", new UpdateSessionContextMenuItem().DisplayedName);
            Assert.AreEqual("XR AI Toolkit/Conditions/Context Available", new ContextAvailableMenuItem().DisplayedName);
            Assert.AreEqual("XR AI Toolkit/Conditions/Observed State Validated", new ObservedStateValidationMenuItem().DisplayedName);
        }
    }
}
