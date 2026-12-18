using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime.Workflow;
using XRAI.Toolkit.Studio.Editor;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class ThemeSystemTests
    {
        [Test]
        public void EditorTheme_Persistence_And_Tokens_AreValid()
        {
            EditorThemeMode original = XraiEditorTheme.SelectedMode;
            try
            {
                XraiEditorTheme.SelectedMode = EditorThemeMode.GraphiteBlue;
                Assert.AreEqual(EditorThemeMode.GraphiteBlue, XraiEditorTheme.SelectedMode);
                Assert.AreEqual(XraiEditorTheme.Hex("#181A1E"), XraiEditorTheme.Current.MainCanvas);
                Assert.AreEqual(XraiEditorTheme.Hex("#5794F2"), XraiEditorTheme.Current.PrimaryAccent);

                XraiEditorTheme.SelectedMode = EditorThemeMode.NeutralSlate;
                Assert.AreEqual(XraiEditorTheme.Hex("#181818"), XraiEditorTheme.Current.MainCanvas);
                Assert.AreEqual(XraiEditorTheme.Hex("#A3B5CB"), XraiEditorTheme.Current.PrimaryAccent);

                XraiEditorTheme.SelectedMode = EditorThemeMode.UnityLight;
                Assert.IsTrue(XraiEditorTheme.Current.IsLight);
            }
            finally
            {
                XraiEditorTheme.SelectedMode = original;
            }
        }

        [Test]
        public void AllPortDataTypes_And_Categories_HaveThemeColors()
        {
            foreach (PortDataType dt in Enum.GetValues(typeof(PortDataType)))
            {
                Color c = XraiEditorTheme.GetPortColor(dt);
                Assert.Greater(c.a, 0.9f, $"PortDataType.{dt} missing alpha");
            }
            foreach (ComponentCategory cat in Enum.GetValues(typeof(ComponentCategory)))
            {
                Color c = XraiEditorTheme.GetCategoryAccent(string.Empty, cat);
                Assert.Greater(c.a, 0.9f, $"ComponentCategory.{cat} missing alpha");
            }
        }

        [Test]
        public void RuntimeTheme_IndependentPerAssistant_And_ZeroEditorDependencies()
        {
            // Verify runtime assembly has no UnityEditor reference
            var runtimeAsm = typeof(XraiRuntimeTheme).Assembly;
            foreach (var refAsm in runtimeAsm.GetReferencedAssemblies())
            {
                Assert.IsFalse(refAsm.Name.Contains("UnityEditor", StringComparison.OrdinalIgnoreCase),
                    $"Runtime assembly must not reference {refAsm.Name}");
            }

            XraiRuntimeTheme slate = XraiRuntimeTheme.CreateNeutralSlatePreset();
            XraiRuntimeTheme blue = XraiRuntimeTheme.CreateGraphiteBluePreset();

            var go1 = new GameObject("ChatA");
            var img1 = go1.AddComponent<Image>();
            var chat1 = go1.AddComponent<AiChatPanelUi>();
            chat1.ApplyTheme(slate);

            var go2 = new GameObject("ChatB");
            var img2 = go2.AddComponent<Image>();
            var chat2 = go2.AddComponent<AiChatPanelUi>();
            chat2.ApplyTheme(blue);

            Assert.AreEqual(slate.panelBackground, img1.color);
            Assert.AreEqual(blue.panelBackground, img2.color);
            Assert.AreNotEqual(img1.color, img2.color);

            UnityEngine.Object.DestroyImmediate(go1);
            UnityEngine.Object.DestroyImmediate(go2);
            UnityEngine.Object.DestroyImmediate(slate);
            UnityEngine.Object.DestroyImmediate(blue);
        }

        [Test]
        public void MainWorkspaceWindow_SwitchesThemesCleanly()
        {
            EditorThemeMode original = XraiEditorTheme.SelectedMode;
            var win = XraiMainWorkspaceWindow.ShowWindow();
            try
            {
                XraiEditorTheme.SelectedMode = EditorThemeMode.GraphiteBlue;
                win.ApplyEditorThemeClass();
                Assert.IsTrue(win.rootVisualElement.ClassListContains("xrai-theme-graphite-blue"));

                XraiEditorTheme.SelectedMode = EditorThemeMode.UnityLight;
                win.ApplyEditorThemeClass();
                Assert.IsTrue(win.rootVisualElement.ClassListContains("xrai-theme-unity-light"));

                XraiEditorTheme.SelectedMode = EditorThemeMode.NeutralSlate;
                win.ApplyEditorThemeClass();
                Assert.IsFalse(win.rootVisualElement.ClassListContains("xrai-theme-graphite-blue"));
                Assert.IsFalse(win.rootVisualElement.ClassListContains("xrai-theme-unity-light"));
            }
            finally
            {
                XraiEditorTheme.SelectedMode = original;
                win.Close();
            }
        }
    }
}
