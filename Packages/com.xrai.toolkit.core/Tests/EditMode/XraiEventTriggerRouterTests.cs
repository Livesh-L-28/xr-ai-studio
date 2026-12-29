using System;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Templates;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiEventTriggerRouterTests
    {
        [Test]
        public void NamedSubscriptionsDispatchCaseInsensitivelyAndDisposeCleanly()
        {
            var router = new EventTriggerRouter(); int first = 0, second = 0; string payload = null;
            var subscription = router.SubscribeDisposable("xr.object.selected", value => { first++; payload = value; });
            router.Subscribe("XR.OBJECT.SELECTED", _ => second++);
            Assert.AreEqual(2, router.Dispatch("xr.object.selected", "object-42"));
            Assert.AreEqual(1, first); Assert.AreEqual(1, second); Assert.AreEqual("object-42", payload);
            subscription.Dispose(); subscription.Dispose();
            Assert.AreEqual(1, router.Dispatch("XR.OBJECT.SELECTED", "later"));
            Assert.AreEqual(1, first); Assert.AreEqual(2, second);
            Assert.AreEqual(0, router.Dispatch("unknown.event", "ignored"));
        }

        [Test]
        public void DisposingDuringDispatchDoesNotCorruptTheCurrentSnapshot()
        {
            var router = new EventTriggerRouter(); int calls = 0; System.IDisposable first = null;
            first = router.SubscribeDisposable("event", _ => { calls++; first.Dispose(); });
            router.Subscribe("event", _ => calls++);
            Assert.AreEqual(2, router.Dispatch("event")); Assert.AreEqual(2, calls);
            Assert.AreEqual(1, router.Dispatch("event")); Assert.AreEqual(3, calls);
        }

        [Test]
        public void EveryRegisteredTemplateBuildsAValidGraphAndEventAutomationHasNamedEntry()
        {
            var templates = ApplicationTemplateRegistry.GetAll();
            Assert.AreEqual(13, templates.Count);
            foreach (var template in templates)
            {
                Assert.IsTrue(template.IsAvailable, template.TemplateId + ": " + template.UnavailableReason);
                WorkflowGraph graph = ApplicationTemplateRegistry.Build(template.TemplateId);
                Assert.IsTrue(WorkflowValidator.Validate(graph).IsValid,
                    template.TemplateId + ": " + string.Join(" | ", WorkflowValidator.Validate(graph).Errors));
            }
            WorkflowGraph automation = ApplicationTemplateRegistry.Build("event_driven_automation");
            var trigger = automation.Nodes.Find(node => node.NodeType == "trigger");
            Assert.IsNotNull(trigger);
            Assert.AreEqual("xrai.automation.run", trigger.TriggerEventName);
        }
    }
}
