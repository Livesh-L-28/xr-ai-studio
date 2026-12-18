using VRBuilder.Core.Behaviors;
using VRBuilder.Core.Editor.UI.StepInspector.Menu;
using XRAI.Toolkit.VRBuilder.Behaviors;

namespace XRAI.Toolkit.VRBuilder.Editor.MenuItems
{
    /// <summary>
    /// Registers <see cref="ToolkitProbeBehavior"/> under Add Behavior -> XR AI Toolkit -> Diagnostic Probe.
    /// </summary>
    public class ToolkitProbeBehaviorMenuItem : MenuItem<IBehavior>
    {
        public override string DisplayedName { get; } = "XR AI Toolkit/Diagnostic Probe";

        public override IBehavior GetNewItem()
        {
            return new ToolkitProbeBehavior();
        }
    }
}
