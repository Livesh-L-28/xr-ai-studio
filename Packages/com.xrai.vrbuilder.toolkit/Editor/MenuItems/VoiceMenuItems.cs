using VRBuilder.Core.Behaviors;
using VRBuilder.Core.Editor.UI.StepInspector.Menu;
using XRAI.Toolkit.VRBuilder.Behaviors;

namespace XRAI.Toolkit.VRBuilder.Editor.MenuItems
{
    public class SpeakAiResponseMenuItem : MenuItem<IBehavior>
    {
        public override string DisplayedName => "XR AI Toolkit/Voice/Speak AI Response";
        public override IBehavior GetNewItem() => new SpeakAiResponseBehavior();
    }
}
