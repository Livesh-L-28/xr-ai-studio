using System;

namespace XRAI.Toolkit.Runtime.Configuration
{
    public enum ReleaseStageKind
    {
        Development,
        Testing,
        Production
    }

    /// <summary>
    /// Stage-specific deployment policy enforcing stricter safety defaults in Production (J12).
    /// </summary>
    [Serializable]
    public sealed class DeploymentPolicyConfig
    {
        public ReleaseStageKind Stage = ReleaseStageKind.Development;
        public bool AllowMockProvider;
        public bool RequireHumanConfirmationForActions = true;
        public bool EnablePiiRedaction = true;
        public bool EnableAuditLogging = true;

        public static DeploymentPolicyConfig CreateDefault(ReleaseStageKind stage)
        {
            return new DeploymentPolicyConfig
            {
                Stage = stage,
                AllowMockProvider = stage != ReleaseStageKind.Production,
                RequireHumanConfirmationForActions = true,
                EnablePiiRedaction = true,
                EnableAuditLogging = true
            };
        }
    }
}
