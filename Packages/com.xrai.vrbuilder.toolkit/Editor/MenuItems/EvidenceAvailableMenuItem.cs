using VRBuilder.Core.Conditions;
using VRBuilder.Core.Editor.UI.StepInspector.Menu;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.VRBuilder.Editor.MenuItems
{
    public class EvidenceAvailableMenuItem : MenuItem<ICondition>
    {
        public override string DisplayedName { get; } = "XR AI Toolkit/Conditions/Evidence Available";
        public override ICondition GetNewItem() => new EvidenceAvailableCondition();
    }
}
