using VRBuilder.Core.Behaviors;
using VRBuilder.Core.Conditions;
using VRBuilder.Core.Editor.UI.StepInspector.Menu;
using XRAI.Toolkit.VRBuilder.Behaviors;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.VRBuilder.Editor.MenuItems
{
    public class CaptureXrContextMenuItem : MenuItem<IBehavior>
    {
        public override string DisplayedName => "XR AI Toolkit/Context/Capture XR Context";
        public override IBehavior GetNewItem() => new CaptureXrContextBehavior();
    }

    public class UpdateSessionContextMenuItem : MenuItem<IBehavior>
    {
        public override string DisplayedName => "XR AI Toolkit/Context/Update Session Context";
        public override IBehavior GetNewItem() => new UpdateSessionContextBehavior();
    }

    public class ContextAvailableMenuItem : MenuItem<ICondition>
    {
        public override string DisplayedName => "XR AI Toolkit/Conditions/Context Available";
        public override ICondition GetNewItem() => new ContextAvailableCondition();
    }

    public class ObservedStateValidationMenuItem : MenuItem<ICondition>
    {
        public override string DisplayedName => "XR AI Toolkit/Conditions/Observed State Validated";
        public override ICondition GetNewItem() => new ObservedStateValidationCondition();
    }
}
