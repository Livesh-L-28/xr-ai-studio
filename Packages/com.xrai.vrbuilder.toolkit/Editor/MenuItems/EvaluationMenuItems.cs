using VRBuilder.Core.Behaviors;
using VRBuilder.Core.Conditions;
using VRBuilder.Core.Editor.UI.StepInspector.Menu;
using XRAI.Toolkit.VRBuilder.Behaviors;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.VRBuilder.Editor.MenuItems
{
    public class EvaluateAiResponseMenuItem : MenuItem<IBehavior>
    {
        public override string DisplayedName => "XR AI Toolkit/Evaluation/Evaluate AI Response";
        public override IBehavior GetNewItem() => new EvaluateAiResponseBehavior();
    }

    public class EvaluateSopPreconditionsMenuItem : MenuItem<IBehavior>
    {
        public override string DisplayedName => "XR AI Toolkit/Evaluation/Evaluate SOP Preconditions";
        public override IBehavior GetNewItem() => new EvaluateSopPreconditionsBehavior();
    }

    public class ApprovedActionMenuItem : MenuItem<ICondition>
    {
        public override string DisplayedName => "XR AI Toolkit/Conditions/Approved Action";
        public override ICondition GetNewItem() => new ApprovedActionCondition();
    }

    public class SopPreconditionsSatisfiedMenuItem : MenuItem<ICondition>
    {
        public override string DisplayedName => "XR AI Toolkit/Conditions/SOP Preconditions Satisfied";
        public override ICondition GetNewItem() => new SopPreconditionsSatisfiedCondition();
    }

    public class EvaluationPassedMenuItem : MenuItem<ICondition>
    {
        public override string DisplayedName => "XR AI Toolkit/Conditions/Evaluation Passed";
        public override ICondition GetNewItem() => new EvaluationPassedCondition();
    }
}
