using System.Threading.Tasks;
using UnityEditor;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.VRBuilder.Editor.Workflows
{
    /// <summary>
    /// Registers the optional VR Procedure workflow node hook when com.xrai.vrbuilder.toolkit is installed.
    /// Keeps com.xrai.toolkit.core completely decoupled from VRBuilder.Core.
    /// </summary>
    [InitializeOnLoad]
    public static class VrProcedureHookRegistrar
    {
        static VrProcedureHookRegistrar()
        {
            WorkflowRunner.VrProcedureHook = (node, result, ct) =>
            {
                // Non-destructive verification hook: never marks a VR Builder step complete without real conditions.
                return Task.FromResult(node != null && result != null && result.Succeeded);
            };
        }
    }
}
