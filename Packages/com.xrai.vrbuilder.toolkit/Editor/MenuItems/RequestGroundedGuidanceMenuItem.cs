using VRBuilder.Core.Behaviors;
using VRBuilder.Core.Editor.UI.StepInspector.Menu;
using XRAI.Toolkit.VRBuilder.Behaviors;

namespace XRAI.Toolkit.VRBuilder.Editor.MenuItems
{
    public class RequestGroundedGuidanceMenuItem : MenuItem<IBehavior>
    {
        public override string DisplayedName { get; } = "XR AI Toolkit/RAG/Request Grounded Guidance";
        public override IBehavior GetNewItem() => new RequestGroundedGuidanceBehavior();
    }
}
