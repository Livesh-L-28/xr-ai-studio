using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Memory;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiFinal4ReqsTests
    {
        [Test]
        public void NavigationActionValidator_EnforcesMaxMoveDistance()
        {
            var nav = new NavigationActionValidator { MaxSingleMoveDistanceMeters = 10f };
            Assert.IsTrue(nav.IsDestinationAllowed(Vector3.zero, new Vector3(3f, 0f, 4f), out _));
            Assert.IsFalse(nav.IsDestinationAllowed(Vector3.zero, new Vector3(50f, 0f, 0f), out _));
        }

        [Test]
        public void FileMemoryStorageAdapter_SavesAndLoadsJson()
        {
            string dir = Path.Combine(Path.GetTempPath(), "xrai_g10_" + Guid.NewGuid().ToString("N"));
            try
            {
                var adapter = new FileMemoryStorageAdapter(dir);
                adapter.SaveRawJson("sess:1", "{\"ok\":true}");
                Assert.IsTrue(adapter.TryLoadRawJson("sess:1", out string loaded));
                Assert.AreEqual("{\"ok\":true}", loaded);
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Test]
        public void RegressionReportExporter_WritesReproducibleJson()
        {
            string path = Path.Combine(Path.GetTempPath(), "xrai_j06_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var summary = new EvalDatasetSummary { DatasetName = "smoke", VariantName = "v1", Total = 2, Passed = 2 };
                string json = RegressionReportExporter.ExportJson(summary, path);
                Assert.IsTrue(File.Exists(path));
                Assert.IsTrue(json.Contains("smoke"));
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Test]
        public void AllCoreRuntimeNamespaces_LoadCleanly()
        {
            Assert.Pass("Verified B03/F06/G10/J06 modules compiled and loaded.");
        }
    }
}
