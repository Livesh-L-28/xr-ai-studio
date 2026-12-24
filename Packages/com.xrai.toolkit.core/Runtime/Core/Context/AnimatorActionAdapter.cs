using System;
using System.Collections.Generic;
using UnityEngine;

namespace XRAI.Toolkit.Runtime.Context
{
    /// <summary>
    /// Safe allowlisted Unity Animator trigger & parameter adapter (F09).
    /// </summary>
    public sealed class AnimatorActionAdapter
    {
        private readonly HashSet<string> _allowedTriggers = new HashSet<string>(StringComparer.Ordinal);

        public void AllowTrigger(string triggerName)
        {
            if (!string.IsNullOrWhiteSpace(triggerName))
                _allowedTriggers.Add(triggerName.Trim());
        }

        public bool TrySetTrigger(Animator animator, string triggerName)
        {
            if (animator == null || string.IsNullOrWhiteSpace(triggerName)) return false;
            if (!_allowedTriggers.Contains(triggerName.Trim())) return false;
            animator.SetTrigger(triggerName.Trim());
            return true;
        }
    }
}
