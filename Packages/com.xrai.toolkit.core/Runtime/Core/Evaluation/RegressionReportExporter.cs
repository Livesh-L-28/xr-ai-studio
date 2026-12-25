using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace XRAI.Toolkit.Runtime.Evaluation
{
    /// <summary>
    /// Exports reproducible evaluation summaries as JSON for regression tracking and CI (J06).
    /// </summary>
    public static class RegressionReportExporter
    {
        public static string ExportJson(EvalDatasetSummary summary, string outputPath = null)
        {
            string json = JsonConvert.SerializeObject(summary ?? new EvalDatasetSummary(), Formatting.Indented);
            if (!string.IsNullOrWhiteSpace(outputPath))
            {
                string dir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(outputPath, json, Encoding.UTF8);
            }
            return json;
        }
    }
}
