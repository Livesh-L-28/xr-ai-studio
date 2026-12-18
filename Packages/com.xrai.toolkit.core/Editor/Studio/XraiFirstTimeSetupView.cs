using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace XRAI.Toolkit.Studio.Editor
{
    /// <summary>
    /// Stage 17.2: Unified 5-Step First-Time Project Setup Wizard.
    /// </summary>
    public static class XraiFirstTimeSetupView
    {
        public static VisualElement BuildWizard(
            int step,
            Action<int> setStep,
            ProjectDoctorReport report,
            Action<ProjectDoctorReport> onReport,
            AiApplicationBundle bundle,
            Action onComplete,
            Action<string> setStatus,
            Action refresh)
        {
            var scroll = new ScrollView();
            scroll.AddToClassList("xrai-scroll");
            scroll.Add(XraiUiComponents.CreatePageHeader(
                "First-Time Project Setup",
                $"Step {step} of 5 — Guided environment check and reusable AI defaults.",
                XraiUiComponents.CreateSecondaryButton("Skip Setup →", () =>
                {
                    bundle.FirstTimeSetupCompleted = true;
                    AiApplicationStore.Save(bundle);
                    onComplete();
                })));

            var pills = new VisualElement { style = { marginBottom = 10 } };
            pills.AddToClassList("xrai-row");
            string[] names = { "1. Unity Project", "2. AI Model", "3. Optional Capabilities", "4. Verify", "5. Start Building" };
            for (int i = 0; i < names.Length; i++)
            {
                pills.Add(XraiUiComponents.CreateBadge(names[i], (i + 1) == step ? BadgeTone.Accent : (i + 1) < step ? BadgeTone.Success : BadgeTone.Neutral));
            }
            scroll.Add(pills);

            if (step == 1)
            {
                scroll.Add(XraiSpecializedTemplateViews.BuildProjectDoctorCard(report, onReport, setStatus, refresh));
            }
            else if (step == 2)
            {
                CoreResourceProfileBundle profiles = CoreResourceProfileStore.Load();
                var card = XraiUiComponents.CreateCard("Step 2: Connect Default AI Model", "Configure your default AI model once; all 6 templates will reuse it.");
                ModelResourceProfile def = profiles.Models.FirstOrDefault(m => m.IsDefault) ?? profiles.Models[0];
                var mPick = new PopupField<string>("Default Profile", profiles.Models.Select(m => m.Name).ToList(), def.Name);
                mPick.RegisterValueChangedCallback(e =>
                {
                    ModelResourceProfile chosen = profiles.Models.FirstOrDefault(m => m.Name == e.newValue);
                    if (chosen != null)
                    {
                        CoreResourceProfileStore.SetDefaultModelProfile(profiles, chosen.ProfileId);
                        CoreResourceProfileStore.Save(profiles);
                        refresh();
                    }
                });
                card.Add(mPick);
                card.Add(new Label($"Provider: {def.ProviderKind} • Model: {def.Model}") { style = { marginTop = 6 } });
                scroll.Add(card);
            }
            else if (step == 3)
            {
                var card = XraiUiComponents.CreateCard("Step 3: Optional Capabilities", "Ordinary AI Chatbots do not require Voice or VR Builder. You can skip optional capabilities.");
                card.Add(new Label("• Document Search: Local TXT, MD, CSV, and uncompressed PDF ingestion ready."));
                card.Add(new Label("• Scene Intelligence: Safe Hierarchy property observer ready."));
                card.Add(new Label("• Voice / VR Builder: Optional — configure only if building Voice or VR Training apps."));
                scroll.Add(card);
            }
            else if (step == 4)
            {
                scroll.Add(XraiSpecializedTemplateViews.BuildProjectDoctorCard(report, onReport, setStatus, refresh));
            }
            else
            {
                var card = XraiUiComponents.CreateCard("Step 5: Ready to Build!", "Your Unity project is configured. Choose an application template to start.");
                card.Add(XraiUiComponents.CreatePrimaryButton("Open XR AI Studio Home", () =>
                {
                    bundle.FirstTimeSetupCompleted = true;
                    AiApplicationStore.Save(bundle);
                    onComplete();
                }));
                scroll.Add(card);
            }

            var nav = new VisualElement { style = { marginTop = 12, justifyContent = Justify.SpaceBetween } };
            nav.AddToClassList("xrai-row");
            var backBtn = XraiUiComponents.CreateSecondaryButton("← Back", () => { setStep(Math.Max(1, step - 1)); refresh(); });
            backBtn.SetEnabled(step > 1);
            nav.Add(backBtn);

            if (step < 5)
            {
                nav.Add(XraiUiComponents.CreatePrimaryButton("Next →", () => { setStep(step + 1); refresh(); }));
            }
            scroll.Add(nav);
            return scroll;
        }
    }
}
