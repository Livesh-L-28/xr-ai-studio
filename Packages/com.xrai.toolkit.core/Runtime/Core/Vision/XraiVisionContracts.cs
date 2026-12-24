using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace XRAI.Toolkit.Runtime.Vision
{
    public enum VisionTaskKind
    {
        VisionLanguage,
        ObjectDetection,
        Classification,
        Segmentation,
        Ocr
    }

    [Serializable]
    public sealed class VisionDetectionBox
    {
        public string Label = string.Empty;
        public float Confidence;
        public float X;
        public float Y;
        public float Width;
        public float Height;
        public string MappedSceneEntityId = string.Empty;
    }

    [Serializable]
    public sealed class VisionAnalysisResult
    {
        public bool Succeeded;
        public VisionTaskKind Task;
        public string SummaryText = string.Empty;
        public string ExtractedOcrText = string.Empty;
        public string ErrorMessage = string.Empty;
        public List<VisionDetectionBox> Detections = new List<VisionDetectionBox>();
    }

    public sealed class VisionFrameRequest
    {
        public byte[] ImageBytes;
        public string MimeType = "image/png";
        public string Prompt = string.Empty;
        public VisionTaskKind Task = VisionTaskKind.VisionLanguage;
        public float ConfidenceThreshold = 0.25f;
    }

    /// <summary>
    /// Interchangeable provider contract for optional vision-language models,
    /// YOLO-compatible object detection, classification, segmentation, and OCR.
    /// No model weights are bundled in com.xrai.toolkit.core.
    /// </summary>
    public interface IVisionProvider
    {
        string ProviderId { get; }
        bool SupportsTask(VisionTaskKind task);
        Task<VisionAnalysisResult> AnalyzeAsync(VisionFrameRequest request, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Maps detected object labels to registered Unity scene entity IDs for spatial grounding.
    /// </summary>
    public sealed class SpatialGroundingLabelMap
    {
        private readonly Dictionary<string, string> _map =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public void BindLabel(string detectedLabel, string unitySceneEntityId)
        {
            if (string.IsNullOrWhiteSpace(detectedLabel) || string.IsNullOrWhiteSpace(unitySceneEntityId)) return;
            _map[detectedLabel.Trim()] = unitySceneEntityId.Trim();
        }

        public void ApplyTo(VisionAnalysisResult result)
        {
            if (result?.Detections == null) return;
            foreach (var box in result.Detections)
            {
                if (box != null && _map.TryGetValue(box.Label, out string entityId))
                    box.MappedSceneEntityId = entityId;
            }
        }
    }
}
