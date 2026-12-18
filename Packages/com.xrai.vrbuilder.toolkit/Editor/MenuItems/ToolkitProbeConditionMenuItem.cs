using VRBuilder.Core.Conditions;
using VRBuilder.Core.Editor.UI.StepInspector.Menu;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.VRBuilder.Editor.MenuItems
{
    /// <summary>
    /// Registers <see cref="ToolkitProbeCondition"/> under Add Condition -> XR AI Toolkit -> Diagnostic Condition.
    /// </summary>
    public class ToolkitProbeConditionMenuItem : MenuItem<ICondition>
    {
        public override string DisplayedName { get; } = "XR AI Toolkit/Diagnostic Condition";

        public override ICondition GetNewItem()
        {
            return new ToolkitProbeCondition();
        }
    }
}
