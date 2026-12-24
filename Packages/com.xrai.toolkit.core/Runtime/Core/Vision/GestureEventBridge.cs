using System;

namespace XRAI.Toolkit.Runtime.Vision
{
    public enum GestureKind
    {
        Unknown,
        Point,
        Grab,
        Pinch,
        Wave,
        ThumbsUp,
        OpenPalm
    }

    [Serializable]
    public sealed class GestureObservation
    {
        public GestureKind Kind = GestureKind.Unknown;
        public float Confidence;
        public string Handedness = "right"; // left | right
        public DateTime TimestampUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// Routes gesture observations from compatible hand-tracking/vision providers to workflow listeners (D09).
    /// </summary>
    public sealed class GestureEventBridge
    {
        public float MinConfidence { get; set; } = 0.6f;
        public event Action<GestureObservation> GestureAccepted;

        public bool Submit(GestureObservation obs)
        {
            if (obs == null || obs.Kind == GestureKind.Unknown || obs.Confidence < MinConfidence)
                return false;
            GestureAccepted?.Invoke(obs);
            return true;
        }
    }
}
