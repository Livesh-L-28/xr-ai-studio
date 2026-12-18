using VRBuilder.Core.Behaviors;
using VRBuilder.Core.Editor.UI.StepInspector.Menu;
using XRAI.Toolkit.VRBuilder.Behaviors;

namespace XRAI.Toolkit.VRBuilder.Editor.MenuItems
{
    public class AskAiAssistantMenuItem : MenuItem<IBehavior>
    {
        public override string DisplayedName { get; } = "XR AI Toolkit/Ask AI Assistant";

        public override IBehavior GetNewItem()
        {
            return new AskAiAssistantBehavior();
        }
    }
}
