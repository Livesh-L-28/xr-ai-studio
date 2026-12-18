# XR AI Studio — Developer Guide

## 1. Installation
- **Core Package (Standalone, no VR Builder required):** Install `Packages/com.xrai.toolkit.core` via Unity Package Manager (`Add package from disk...` -> `package.json`).
- **Optional VR Builder Adapter:** Install `Packages/com.xrai.vrbuilder.toolkit` alongside VR Builder `5.9.0` and Process Engine `1.0.0`.

## 2. Quick Start (Zero C# Required)
1. Open any existing Unity scene.
2. Open `Tools > XR AI Toolkit > UI Prefab Library` and click **Add to Scene** on `Chat Panel`.
3. Select the `Chat_Panel` GameObject, choose `Ollama` and model `qwen3:4b` in `AiAssistantComponent`.
4. Press **Play** and type a question.

## 3. Direct Component Integration
Attach individual MonoBehaviours (`Component > XR AI Toolkit`):
- `AiAssistantComponent`: LLM provider (`Ollama`, `OpenAI-Compatible`, `Generic REST`, `Mock`), system prompt, streaming, timeout, cancellation.
- `AiKnowledgeAssistantComponent`: Local `.txt`, `.md`, `.csv`, text `.pdf` ingestion & retrieval.
- `AiSceneObserverComponent`: Drag-and-drop scene GameObjects/Components and bind safe readable properties.
- `AiMemoryComponent`: Session-isolated turn history with optional opt-in disk persistence.
- `AiMicrophoneRecorder` & `AiVoiceOutputComponent`: Real Unity `Microphone` capture + PCM16 WAV + REST STT/TTS playback.
- `AiObjectHighlighter` & `AiActionControllerComponent`: Registered target highlighting and guarded UnityEvent actions.
- `RuntimeWorkflowRunner`: Executes a saved `WorkflowAsset` (`ScriptableObject`) in Play Mode.

## 4. Visual Workflow Integration
1. Open `Tools > XR AI Toolkit > XR AI Studio`.
2. Drag components from the left **Component Library** onto the **Canvas**.
3. Connect typed ports (incompatible types are rejected automatically).
4. Configure each node in the right **Component Inspector** and click **Test Component**.
5. Click **Validate**, then **Run** (uses `Text Input` node) or **Send** in the **Playground** tab.

## 5. Provider Configuration & Credentials
- **Ollama:** `http://127.0.0.1:11434`, model discovery via `/api/tags`, `"think": false` sent for thinking models, plus streaming-safe `<think>...</think>` stripping.
- **OpenAI-Compatible / Generic REST:** Set `Bearer Env Var` (default `XRAI_AI_BEARER_TOKEN`); credentials are never serialized into Unity assets or logs.

## 6. RAG Configuration
- Supports **Lexical** (`InMemoryKnowledgeProvider`), **Semantic Vector** (`OllamaEmbeddingProvider` / `OpenAiEmbeddingProvider` + `VectorKnowledgeIndex`), **Hybrid**, and **External RAG**.
- Compressed/scanned PDFs without extractable text streams are explicitly reported as unsupported.

## 7. Scene Context Binding
- Drag any `GameObject` into the `Scene Context` node Inspector or `AiSceneObserverComponent`.
- Only explicitly approved safe properties (`bool`, `int`, `float`, `string`, `enum`, `Vector2`, `Vector3`) are exposed.

## 8. Voice Configuration (STT & TTS)
- `AiMicrophoneRecorder` discovers devices via `Microphone.devices`, checks permissions, measures RMS, and encodes PCM16 WAV.
- `RestSpeechToTextProvider` and `RestTextToSpeechProvider` connect to external HTTP STT/TTS services without simulating audio.

## 9. UI Prefab Library
- All 12 prefabs live in `Packages/com.xrai.toolkit.core/Prefabs/` and are accessible from `Tools > XR AI Toolkit > UI Prefab Library`.

## 10. Optional VR Builder Integration
- `com.xrai.vrbuilder.toolkit` adds VR Builder behaviors, conditions, and `VrProcedureHookRegistrar` without coupling `com.xrai.toolkit.core` to VR Builder.

## 11. Troubleshooting
- **Ollama connection error:** Ensure `ollama serve` is running and the model is pulled (`ollama list`). No silent fallback to Mock occurs.
- **No microphone:** `AiMicrophoneRecorder` reports `NO_MICROPHONE_AVAILABLE` cleanly when no capture device exists.
