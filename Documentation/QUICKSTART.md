# XR AI Studio Quickstart

The instructions below originally target the protected developer-preview tag. For the current development implementation, install the actual local tarball and follow [Runtime integration](RUNTIME_INTEGRATION.md). The final production release is not approved yet.

## 1. Basic AI Chatbot (5 Minutes)
1. Install `com.xrai.toolkit.core` via **Window > Package Manager > + > Add package from git URL...**:
   `https://github.com/Livesh-L-28/xr-ai-studio.git?path=Packages/com.xrai.toolkit.core#v0.1.0`
2. Start **Ollama** locally (`ollama serve`) and ensure a generation model is pulled (e.g., `ollama pull qwen3:4b`).
3. Open **Tools > XR AI Toolkit > XR AI Studio**.
4. Drag **Text Input**, **LLM**, and **Chat Output** from the left Component Library onto the canvas.
5. Select the **LLM** node, choose `ollama`, endpoint `http://127.0.0.1:11434`, and click **Discover Models** (or select `qwen3:4b`).
6. Connect `Text Input (Text)` → `LLM (Query)` and `LLM (Text)` → `Chat Output (Text)`.
7. Click **Doctor** to validate, then click **Run** (or type a question in the bottom **Playground** and click **Send**).

---

## 2. Additional Workflow Examples

### RAG Knowledge Assistant
- Add a **RAG** node and connect `Text Input (Text)` → `RAG (Query)` and `RAG (Evidence)` → `LLM (Evidence)`.
- In the **RAG** Inspector, choose `lexical`, `semantic` (`all-minilm:22m`), or `hybrid`, browse/ingest `.txt`/`.md`/`.json`/`.csv` files, and click **Test Retrieval**.

### Scene-Aware Assistant
- Add a **Scene Context** node and connect `Scene Context (Context)` → `LLM (Context)`.
- Drag a scene `GameObject` into the **Scene Context** Inspector property picker and click **Test Context**.

### Memory-Enabled Assistant
- Add a **Memory** node, connect `Memory (History)` → `LLM (History)` and `LLM (Text)` → `Memory (Response)`.
- Configure `MaxRetainedTurns` and `HistoryTokenBudget` (or assign a `MemoryProfileAsset`).

### Voice Assistant (Faster Whisper + Kokoro)
- Start `Services/VoiceServices/voice_server.py`.
- Connect `Microphone (Audio)` → `Speech to Text (Audio)` → `Input Router (Voice Query)` → `LLM (Query)` → `Text to Speech (Text)` → `Audio Output (Audio)`.
- Use **Tools > XR AI Toolkit > Management Hub > 8. Voice Configuration** to test `/stt` and `/tts`.

### Structured Validation & Approved Actions
- Add **Structured Validation** (`StructuredSchemaAsset`), connect `LLM (Text)` → `Structured Validation (Input)`, and connect validated output to **Approved Action** (`AiActionRegistry`).
