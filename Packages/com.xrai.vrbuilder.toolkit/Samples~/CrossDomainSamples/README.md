# Cross-Domain Public Samples

Includes two complete, original VR Builder sample setups using `MockAiAssistantProvider`, `InMemoryKnowledgeProvider`, `ContextManager`, `SemanticSceneObject`, `EvaluationProfile`, action validation, and observed-state validation:

1. **Generic Equipment** (`GenericEquipmentSampleSetup.cs`):
   - Semantic object: `equip_panel` (`scopeKey: "equip_scope"`)
   - Process: `Ask Equipment Guidance` -> `Verify Observed Power State` (or `Handle Failure`)
2. **Generic Printer** (`GenericPrinterSampleSetup.cs`):
   - Semantic object: `tray_1` (`scopeKey: "printer_scope"`)
   - Process: `Ask Printer Guidance` -> `Verify Paper Loaded` (or `Handle Failure`)

## How to Generate & Run Scenes
1. Import **Cross-Domain Public Samples** from the Unity Package Manager (`Window > Package Manager > XR AI Toolkit for VR Builder > Samples > Import`).
2. In the Unity menu bar, select **XR AI Toolkit > Samples > Generate Public Sample Scenes**.
3. Open `Assets/XRAI_SampleScenes/GenericEquipmentSample.unity` or `Assets/XRAI_SampleScenes/GenericPrinterSample.unity` and press **Play**.
