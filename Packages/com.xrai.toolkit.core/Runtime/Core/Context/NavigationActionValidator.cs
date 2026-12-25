using System;
using UnityEngine;

namespace XRAI.Toolkit.Runtime.Context
{
    /// <summary>
    /// Safe bounded destination validator for approved NPC/agent navigation actions (F06).
    /// Keeps Unity core independent of optional NavMeshAgent packages when not attached.
    /// </summary>
    public sealed class NavigationActionValidator
    {
        public float MaxSingleMoveDistanceMeters { get; set; } = 25.0f;

        public bool IsDestinationAllowed(Vector3 currentPos, Vector3 targetPos, out string reason)
        {
            reason = string.Empty;
            float dist = Vector3.Distance(currentPos, targetPos);
            if (float.IsNaN(dist) || float.IsInfinity(dist))
            {
                reason = "Destination coordinates are invalid.";
                return false;
            }
            if (dist > MaxSingleMoveDistanceMeters)
            {
                reason = $"Destination distance ({dist:F2} m) exceeds max allowed ({MaxSingleMoveDistanceMeters:F2} m).";
                return false;
            }
            return true;
        }
    }
}
