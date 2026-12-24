using UnityEngine;

namespace XRAI.Toolkit.Runtime.Context
{
    /// <summary>
    /// Computes deterministic spatial distances and relative directions between Unity scene objects (F03).
    /// Must be called on the Unity main thread when reading Transform positions.
    /// </summary>
    public static class SpatialRelationshipCalculator
    {
        public static string DescribeRelationship(Vector3 fromPos, Vector3 fromForward, Vector3 targetPos)
        {
            Vector3 delta = targetPos - fromPos;
            float dist = delta.magnitude;
            if (dist < 0.001f) return "at same position (0.00 m)";

            Vector3 dir = delta / dist;
            float fwdDot = Vector3.Dot(fromForward.normalized, dir);
            string rel = fwdDot > 0.5f ? "in front" : (fwdDot < -0.5f ? "behind" : "to the side");
            return $"{rel} ({dist:F2} m)";
        }
    }
}
