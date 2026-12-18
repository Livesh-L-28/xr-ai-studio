using VRBuilder.Core.Conditions;
using VRBuilder.Core.Editor.UI.StepInspector.Menu;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.VRBuilder.Editor.MenuItems
{
    public class AiResponseSucceededMenuItem : MenuItem<ICondition>
    {
        public override string DisplayedName { get; } = "XR AI Toolkit/Conditions/AI Response Succeeded";

        public override ICondition GetNewItem()
        {
            return new AiResponseSucceededCondition();
        }
    }
}
