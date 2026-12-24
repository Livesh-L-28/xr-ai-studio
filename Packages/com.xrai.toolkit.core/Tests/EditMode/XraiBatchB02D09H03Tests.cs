using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.Events;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Tools;
using XRAI.Toolkit.Runtime.Vision;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiBatchB02D09H03Tests
    {
        [Test]
        public void FolderDocumentEnumerator_FiltersSupportedExtensions()
        {
            string dir = Path.Combine(Path.GetTempPath(), "xrai_b02_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, "manual.md"), "# Guide");
                File.WriteAllText(Path.Combine(dir, "notes.txt"), "hello");
                File.WriteAllText(Path.Combine(dir, "ignored.exe"), "bin");

                var files = FolderDocumentEnumerator.EnumerateSupportedFiles(dir);
                Assert.AreEqual(2, files.Count);
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Test]
        public void GestureEventBridge_EnforcesConfidenceThreshold()
        {
            var bridge = new GestureEventBridge { MinConfidence = 0.7f };
            GestureObservation received = null;
            bridge.GestureAccepted += g => received = g;

            Assert.IsFalse(bridge.Submit(new GestureObservation { Kind = GestureKind.Pinch, Confidence = 0.4f }));
            Assert.IsTrue(bridge.Submit(new GestureObservation { Kind = GestureKind.Point, Confidence = 0.9f }));
            Assert.AreEqual(GestureKind.Point, received.Kind);
        }

        [Test]
        public async Task UnityEventToolAdapter_InvokesEventAndSupportsDryRun()
        {
            string seen = null;
            var evt = new UnityEvent<string>();
            evt.AddListener(s => seen = s);
            var tool = new UnityEventToolAdapter("evt_1", "Test Event", evt);

            var dry = await tool.ExecuteAsync(new Dictionary<string, string> { { "payload", "x" } }, dryRun: true, CancellationToken.None);
            Assert.IsTrue(dry.DryRun);
            Assert.IsNull(seen);

            var live = await tool.ExecuteAsync(new Dictionary<string, string> { { "payload", "open" } }, dryRun: false, CancellationToken.None);
            Assert.IsTrue(live.Succeeded);
            Assert.AreEqual("open", seen);
        }
    }
}
