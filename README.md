<div align="center">

# XR AI Studio

**Build intelligent Unity experiences. Visually.**

A reusable visual AI workflow toolkit for Unity and XR applications.

[![Version](https://img.shields.io/badge/version-v0.2.0-7047BA?style=flat-square)](https://github.com/Livesh-L-28/xr-ai-studio/releases/tag/v0.2.0)
[![Unity](https://img.shields.io/badge/Unity-6%20(6000.3.5f2)-222222?style=flat-square&logo=unity)](https://unity.com/)
[![C#](https://img.shields.io/badge/C%23-.NET-239120?style=flat-square)](https://learn.microsoft.com/en-us/dotnet/csharp/)
[![Python](https://img.shields.io/badge/Python-3.11-3776AB?style=flat-square&logo=python&logoColor=white)](Services/VoiceServices/README.md)
[![License](https://img.shields.io/badge/License-Apache--2.0-blue?style=flat-square)](LICENSE)
[![Status](https://img.shields.io/badge/Release-v0.2.0-34D399?style=flat-square)](KNOWN_LIMITATIONS.md)

**[Install Now](#installation) | [Quickstart](#quickstart--your-first-ai-workflow) | [Features](#core-ai-capabilities) | [Documentation](#documentation) | [Releases](https://github.com/Livesh-L-28/xr-ai-studio/releases/tag/v0.2.0)**

</div>

---

## Installation

Install XR AI Studio directly into any compatible Unity project using **Unity Package Manager** — no full repository clone required.

### Requirements
- **Unity 6000.3.5f2** (tested editor version)
- **Git** installed and available in system `PATH`
- A configured AI provider (such as local **Ollama**) for live inference
- **Zero VR Builder dependency** for the core package (`com.xrai.toolkit.core`)

### Install in Three Steps

**Step 1 — Open Unity Package Manager**  
Navigate to `Window → Package Management → Package Manager` (or `Window → Package Manager`).

**Step 2 — Install from Git URL**  
Click the **`+`** button, select **Install package from git URL...** (or **Add package from git URL...**), and paste:

```text
https://github.com/Livesh-L-28/xr-ai-studio.git?path=Packages/com.xrai.toolkit.core#v0.2.0
```

**Step 3 — Open XR AI Studio**  
In the Unity menu bar, open:

`Tools → XR AI Toolkit → XR AI Studio`

### Alternative Downloads (`v0.2.0` Release Assets)

Verified downloadable packages are attached to the [v0.2.0 Release](https://github.com/Livesh-L-28/xr-ai-studio/releases/tag/v0.2.0):

| Asset | Purpose | Download |
|---|---|---|
| `com.xrai.toolkit.core-0.2.0.tgz` | Standalone core UPM tarball (`com.xrai.toolkit.core`) | [Download](https://github.com/Livesh-L-28/xr-ai-studio/releases/download/v0.2.0/com.xrai.toolkit.core-0.2.0.tgz) |
| `com.xrai.xrit.toolkit-0.2.0.tgz` | Optional XR Interaction Toolkit `3.0.11` adapter tarball | [Download](https://github.com/Livesh-L-28/xr-ai-studio/releases/download/v0.2.0/com.xrai.xrit.toolkit-0.2.0.tgz) |
| `com.xrai.vrbuilder.toolkit-0.2.0.tgz` | Optional VR Builder `5.9.0` adapter tarball | [Download](https://github.com/Livesh-L-28/xr-ai-studio/releases/download/v0.2.0/com.xrai.vrbuilder.toolkit-0.2.0.tgz) |
| `optional-services.zip` | Optional Python AI services (Voice, Vector, Rerank, Processing, Setup scripts) | [Download](https://github.com/Livesh-L-28/xr-ai-studio/releases/download/v0.2.0/optional-services.zip) |
| `XRAI_Studio_QuestTest.apk` | Android ARM64 IL2CPP test build (compilation/packaging verified) | [Download](https://github.com/Livesh-L-28/xr-ai-studio/releases/download/v0.2.0/XRAI_Studio_QuestTest.apk) |
| `SHA256SUMS.txt` | SHA-256 verification checksums | [Download](https://github.com/Livesh-L-28/xr-ai-studio/releases/download/v0.2.0/SHA256SUMS.txt) |

<details>
<summary><strong>Optional XR Interaction Toolkit Integration</strong> (not required for the core toolkit)</summary>

Install after `com.xrai.toolkit.core`:

```text
https://github.com/Livesh-L-28/xr-ai-studio.git?path=Packages/com.xrai.xrit.toolkit#v0.2.0
```

**Required Dependencies:**
- `com.unity.xr.interaction.toolkit` (`3.0.11`)

</details>

<details>
<summary><strong>Optional VR Builder Integration</strong> (not required for the core toolkit)</summary>

If your project uses MindPort VR Builder, you can install the optional adapter package after installing `com.xrai.toolkit.core`:

```text
https://github.com/Livesh-L-28/xr-ai-studio.git?path=Packages/com.xrai.vrbuilder.toolkit#v0.2.0
```

**Required Dependencies (installed separately):**
- `co.mindport.vrbuilder.core` (`5.9.0`)
- `co.mindport.processengine` (`1.0.0`)
- `com.unity.nuget.newtonsoft-json` (`3.2.1`)

XR AI Studio is an independent project and is not officially endorsed by Unity Technologies or MindPort.

</details>

---

## Quickstart — Your First AI Workflow

Go from zero to a working local AI workflow in five minutes.

### 1. Start a Local AI Model

```bash
ollama pull qwen3:4b
ollama serve
```

> If Ollama is already running in the background on your machine, you do not need to start a second `ollama serve` process.

### 2. Create Your First Workflow

1. Open **XR AI Studio** (`Tools → XR AI Toolkit → XR AI Studio`).
2. Drag **Text Input** from the Component Library into the workspace.
3. Drag the **LLM** component onto the canvas.
4. Select **Ollama** as the provider.
5. Set the endpoint URL to `http://127.0.0.1:11434`.
6. Select `qwen3:4b` (or click **Discover Models**).
7. Add **Chat Output** to the canvas.
8. Connect the typed ports as shown below.
9. Click **Doctor** to validate, then click **Run** (or type a question in the Playground such as *"How do I safely inspect the equipment?"* and click **Send**).

```mermaid
flowchart LR
    A[Text Input] --> B[LLM]
    B --> C[Chat Output]
```

For RAG, Scene Context, Memory, Voice, and Approved Action setups, see [Documentation/QUICKSTART.md](Documentation/QUICKSTART.md).

---

## What We Built

XR AI Studio is a reusable visual AI development environment that lets Unity developers integrate language models, knowledge retrieval, scene context, conversation memory, speech pipelines, structured validation, and controlled scene actions using modular components.

Designed to work across diverse Unity and XR projects rather than a single hardcoded training app, it provides:

- **Visual drag-and-drop workflow development** with typed ports and live graph validation
- **Direct Unity component integration** via quick MonoBehaviours and runtime prefabs
- **Reusable configuration profiles** (`ScriptableObject` assets with override resolution)
- **Provider-independent AI integration** (Ollama, OpenAI-compatible, generic REST, custom adapters)
- **Standalone core architecture** with zero mandatory VR Builder dependency
- **Optional VR Builder integration** via `com.xrai.vrbuilder.toolkit`

## Why XR AI Studio?

Building AI features in Unity typically forces teams to repeatedly wire HTTP clients, streaming parsers, document chunking, vector/lexical retrieval, conversation state, scene property bindings, audio recording/playback, and action safety checks directly into scene scripts.

XR AI Studio encapsulates these building blocks into composable nodes, reusable `ScriptableObject` profiles, and pre-bound UI prefabs—so developers can assemble, inspect, test, and reuse AI workflows across scenes and projects without rewriting boilerplate integration code.

---

## Product Overview

XR AI Studio centers on four integrated editor workspaces (`Tools → XR AI Toolkit → XR AI Studio`):

### Visual Workflow Studio
- Searchable component library organized by category
- Drag-and-drop nodes with Neutral Slate styling and minimap
- Typed input/output ports with connection compatibility checks
- **Workflow Doctor** validation and graph auto-arrangement
- Graph serialization (`WorkflowAsset`) and runtime execution

### Component Inspector
- Context-sensitive configuration for every workflow node
- Clean **Basic** view with an **Advanced Mode** toggle for fine-grained parameters
- Unified **Reusable Profile** bar (`New`, `Save Node as Profile`, `Duplicate`, `Edit Asset`, `Update Profile`, `Override Profile`, `Reset Overrides`, `Preview Effective Config`)
- Independent node-scoped testing (`Test Inference`, `Test Retrieval`, `Test Context`, `Test Validation`, `Test STT`, `Test TTS`)

### Management Hub

Open via **Managers** in the Studio toolbar or `Tools → XR AI Toolkit → Management Hub`:

| # | Tool | Purpose |
|---|---|---|
| M01 | **AI Model Manager** | Select saved provider/model profiles, authenticated discovery, and runtime inference |
| M02 | **Provider Manager** | Create/edit/duplicate LLM & embedding profiles, route chains, quality/latency/cost profiles |
| M03 | **Knowledge Base & RAG Manager** | Configure ingestion, chunking, OCR runtime binding, vector backends, and retrieval checks |
| M04 | **Agent Manager** | Configure roles, budgets, reusable agent templates, and sequential/supervisor orchestration |
| M05 | **Tools & MCP Manager** | Inspect tool registry, allowlists, per-call approval, dry-run/execute, and audit logs |
| M06 | **Scene & XR Context Manager** | Manage scene profiles, context captures, and optional XR adapter bindings |
| M07 | **Memory Manager** | Inspect, edit, redact, export, and delete session or persistent conversation stores |
| M08 | **Voice & Audio Manager** | Manage STT/TTS/voice profiles, microphone enumeration, and endpoint checks |
| M09 | **Vision & Multimodal Manager** | Configure vision/OCR provider profiles, camera capture attachment, and image inference |
| M10 | **System Prompt & Structured Output Manager** | Manage prompt templates and structured JSON schema assets with live validation |
| M11 | **Evaluation Manager** | Run semantic RAG & dataset evaluations against saved workflows and export reports |
| M12 | **Monitoring & Diagnostics Manager** | Inspect diagnostic events, token/cost tracking, and Ollama inference phase timings |
| M13 | **Deployment Manager** | Configure environment endpoint overrides (`Development`, `Staging`, `Quest`) |
| M14 | **AI Service Manager** | Manage local Python service lifecycle, port conflicts, readiness, and health checks |
| M15 | **Workflow & Template Manager** | Preview, validate, and open all 13 registered application templates |
| M16 | **Reusable Configuration Profile Manager** | CRUD/duplicate reusable `ScriptableObject` profiles across all subsystems |
| M17 | **Security & Governance Manager** | Explicit tool allowlists, prompt-injection scanning/wrapping, audits, and approval status |

### Runtime Playground
- Interactive **Playground** chat interface with streaming responses
- **Execution Trace** inspection
- **Knowledge** retrieval inspection
- **Scene Context** snapshot viewer
- **Memory** turn inspection
- **Raw Response** and **Console** diagnostics

---

## Core AI Capabilities

| Component | Capability | Practical Use |
|---|---|---|
| **LLM** | Streaming & non-streaming inference, `think: false`, sampling controls | Power conversational assistants, Q&A, and reasoning steps |
| **RAG** | Fixed, sentence, and paragraph chunking; lexical, semantic, and hybrid search | Ground answers in manuals, SOPs, and project documentation |
| **System Prompt** | Role, instructions, templates, and untrusted-data framing | Standardize assistant behavior and mitigate prompt injection |
| **Scene Context** | GameObject property bindings and `SemanticSceneObject` snapshots | Make AI aware of live object states, values, and scene targets |
| **Memory** | Per-node isolated `SessionMemoryStore` and optional disk persistence | Maintain multi-turn context within configurable token budgets |
| **Structured Validation** | `StructuredSchemaAsset` & `SchemaValidatorEngine` checks | Enforce valid JSON fields, types, ranges, and enums before actions |
| **Approved Action** | Allowlisted `AiActionRegistry` with single-execution locking & confirmation | Safely trigger Unity behaviors from validated AI outputs |
| **Microphone** | Device discovery, sample rate, max duration, VAD/silence trim | Capture push-to-talk audio in Unity scenes |
| **Speech to Text** | `RestSpeechToTextProvider` JSON/WAV transcription | Transcribe speech via Faster Whisper or compatible REST STT |
| **Text to Speech** | `RestTextToSpeechProvider` with sentence splitting | Synthesize natural speech via Kokoro ONNX or compatible REST TTS |
| **Audio Output** | Main-thread WAV decoding & `AudioSource` playback controls | Play, pause, stop, replay, and configure 2D/3D spatial audio |

Workflows also include **Input Router** (automatic/text-only/voice-only routing), control-flow nodes (**Branch**, **Text Template**, **JSON Parser**, **Fallback**), and runtime extensibility via `XraiProviderRegistry`.

---

## Reusable UI Prefabs

Generate or update all twelve runtime UI prefabs via `Tools → XR AI Toolkit → Rebuild 12 UI Prefabs`:

| Category | Prefabs | Intended Usage |
|---|---|---|
| **Voice & Audio** | **Voice Orb**, **Microphone Button**, **Audio Waveform**, **Audio Player** | Push-to-talk capture, animated voice state feedback, and TTS playback |
| **Conversation** | **Chat Panel**, **Floating Assistant**, **Chat Bubble** | Screen-space or world-space chat interfaces with Send/Stop/Copy controls |
| **Spatial & Training** | **Object Highlight**, **Spatial Tooltip**, **Training Panel** | Target highlighting, contextual world-space labels, and guided training HUDs |
| **Status** | **Loading Indicator**, **Status Indicator** | Request progress spinners and provider connection/status pills |

---

## Architecture

```mermaid
flowchart TB
    App["Unity / XR Application"] --> Studio["Visual Workflow Studio & RuntimeWorkflowRunner"]
    Profiles["Reusable Profiles & XraiConfigResolver"] -.-> Studio
    Studio --> Engine["Workflow Execution Engine"]
    Engine --> Core["LLM | RAG | System Prompt | Scene Context | Memory | Voice | Validation"]
    Core --> Out["Chat Output | Audio Output | Approved Unity Actions"]
    Adapter["Optional: com.xrai.vrbuilder.toolkit (VR Builder 5.9.0)"] -.-> Engine
```

---

## Example Workflows

### Knowledge Assistant
```mermaid
flowchart LR
    T[Text Input] --> R[RAG]
    T --> L[LLM]
    R -->|Evidence| L
    L --> C[Chat Output]
```

### Context-Aware Assistant
```mermaid
flowchart LR
    T[Text Input] --> L[LLM]
    S[Scene Context] --> L
    P[System Prompt] --> L
    L --> C[Chat Output]
```

### Voice Assistant
```mermaid
flowchart LR
    M[Microphone] --> STT[Speech to Text]
    STT --> LLM[LLM]
    LLM --> TTS[Text to Speech]
    TTS --> AO[Audio Output]
```

### Controlled Scene Interaction
```mermaid
flowchart LR
    L[LLM] --> V[Structured Validation]
    V -->|Valid + Policy Confirmation| A[Approved Action]
```

---

## Supported AI Providers

| Integration | Status | Notes |
|---|---|---|
| **Ollama** | Implemented & **Live Verified** | Tested with `qwen3:4b` & `llama3.2:3b` (chat, streaming, `think: false`, discovery, phase timings, native tools) |
| **Local Embeddings** | Implemented & **Live Verified** | Tested with Ollama `all-minilm:22m` (384-dim) |
| **Vector Stores** | Implemented & **Live Verified** | FAISS, ChromaDB, Qdrant, and pgvector (Python + Unity live integration, filters, deletion, concurrency) |
| **Cross-Encoder Reranker** | Implemented & **Live Verified** | Optional ONNX pairwise reranking service with auth, bounds, and cancellation |
| **Faster Whisper & Kokoro ONNX** | Implemented & **Live Verified** | Isolated local CPU HTTP services (`/stt`, `/tts`) with strict WAV validation and restart tests |
| **OpenAI-Compatible & vLLM** | Implemented Adapter | Supports `/v1/chat/completions`, streaming SSE, discovery, and opt-in native tool calling |
| **Gemini, Claude & Azure OpenAI** | Protocol-Verified Adapters | Dedicated native HTTP/SSE adapters; live cloud account keys not exercised during release verification |
| **OpenAI Image Generation** | Protocol-Verified Adapter | `gpt-image` adapter with bounded PNG validation; live key not exercised during release verification |
| **Custom Providers** | Implemented Extensibility | Register custom LLM/STT/TTS/RAG/OCR/Image providers via registries |

---

## Application Domains

- **Included Sample Scenes (`UnityProject/Assets/Examples`):**
  - **Industrial Equipment Training** (`EquipmentAssistantDemo.unity`)
  - **Printer Troubleshooting** (`PrinterAssistantDemo.unity`)
  - **Intelligent NPC Interaction** (`NpcAssistantDemo.unity`)
- **Potential Applications:** Interactive educational labs, simulation coaching, virtual assistants, and guided XR maintenance procedures.

> *Note on Visuals:* Because interactive desktop Unity screenshots could not be captured in headless batchmode acceptance runs, screenshots are omitted from this release in favor of verified Mermaid diagrams rather than synthetic mockups.

---

## Testing and Validation

| Validation | Result |
|---|---|
| EditMode (clean UPM `v0.2.0` install) | **349/349 passed** (`0` failed, `0` skipped) |
| PlayMode (clean UPM `v0.2.0` install) | **12/12 passed** (`0` failed, `0` skipped) |
| Python Services (`test-python`) | **35 tests** (`34` passed, `1` pgvector skipped without DSN; `35/35` passed with isolated pgvector cluster) |
| Live Unity Service Acceptance | **9/9 passed** (Ollama `qwen3:4b` + `all-minilm:22m`, FAISS, Chroma, Qdrant, pgvector, Kokoro, Whisper, DOCX/HTML/PDF) |
| XR Interaction Toolkit Adapter (`3.0.11`) | **10/10 passed** (software PlayMode integration) |
| Windows x64 Build | **Passed** (`XRAI_Studio_Examples.exe`) |
| Android ARM64 IL2CPP Build | **Passed** (build/CRC/native libs verified; physical device execution not verified) |
| UI Prefabs | **12 checked**, zero missing scripts |
| Physical Quest / Audio Hardware | Not verified in this headless release environment |

---

## Documentation

- [Quickstart Guide](Documentation/QUICKSTART.md) — Step-by-step workflow examples
- [Core Package User Guide](Packages/com.xrai.toolkit.core/Documentation~/USER_GUIDE.md) — Core runtime & studio guide
- [VR Builder Integration Guide](Packages/com.xrai.vrbuilder.toolkit/Documentation~/VRBUILDER_INTEGRATION.md) — Optional VR Builder `5.9.0` setup
- [Voice Services Setup](Services/VoiceServices/README.md) — Faster Whisper & Kokoro ONNX installation
- [Known Limitations](KNOWN_LIMITATIONS.md) — Full Developer Preview scope & constraints
- [Security Policy](SECURITY.md) — Secret management & reporting
- [Contributing](CONTRIBUTING.md) — Development & PR guidelines
- [Changelog](CHANGELOG.md) — Release history
- [Third-Party Notices](THIRD_PARTY_NOTICES.md) — Dependency attributions

## Known Limitations

- **Cloud Credentials:** Live OpenAI, Gemini, Claude, Azure OpenAI, image generation, and external OCR API keys were not available during release verification; adapters are protocol-verified.
- **Physical XR / Android / Audio Hardware:** Android ARM64 IL2CPP compilation and APK packaging succeeded, but on-device Meta Quest/Android execution and physical microphone/speaker testing were not performed.
- **Optional VR Builder Adapter:** Requires licensed MindPort packages (`co.mindport.vrbuilder.core` `5.9.0`, `co.mindport.processengine` `1.0.0`) installed separately.
- **Interactive Desktop GUI Inspection:** Automated UI tests pass; manual mouse-driven desktop Editor screenshots were not captured in this headless run.

See [KNOWN_LIMITATIONS.md](KNOWN_LIMITATIONS.md) for complete details.

---

## License and Author

- **License:** [Apache License 2.0](LICENSE)
- **Author:** Livesh L ([Livesh-L-28](https://github.com/Livesh-L-28))
- **Issues & Contributions:** [Open an Issue](https://github.com/Livesh-L-28/xr-ai-studio/issues) | [Contributing Guide](CONTRIBUTING.md)
