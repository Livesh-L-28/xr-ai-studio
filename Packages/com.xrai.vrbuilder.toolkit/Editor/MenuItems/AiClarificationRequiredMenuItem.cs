using VRBuilder.Core.Conditions;
using VRBuilder.Core.Editor.UI.StepInspector.Menu;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.VRBuilder.Editor.MenuItems
{
    public class AiClarificationRequiredMenuItem : MenuItem<ICondition>
    {
        public override string DisplayedName => "XR AI Toolkit/Conditions/AI Clarification Required";
        public override ICondition GetNewItem() => new AiClarificationRequiredCondition();
    }
}
