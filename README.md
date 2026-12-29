<div align="center">

# XR AI Studio

**A modular, reusable AI development framework for Unity, VR, AR, MR, games, and simulations.**

[![Version](https://img.shields.io/badge/version-v0.2.0-7047BA?style=flat-square)](https://github.com/Livesh-L-28/xr-ai-studio/releases/tag/v0.2.0)
[![Unity](https://img.shields.io/badge/Unity-6%20(6000.3.5f2)-222222?style=flat-square&logo=unity)](https://unity.com/)
[![C%23](https://img.shields.io/badge/C%23-.NET-239120?style=flat-square)](https://learn.microsoft.com/en-us/dotnet/csharp/)
[![Python](https://img.shields.io/badge/Python-3.11-3776AB?style=flat-square&logo=python&logoColor=white)](https://github.com/Livesh-L-28/xr-ai-studio/blob/v0.2.0/Services/VoiceServices/README.md)
[![License](https://img.shields.io/badge/License-Apache--2.0-blue?style=flat-square)](LICENSE)
[![Status](https://img.shields.io/badge/Release-v0.2.0-34D399?style=flat-square)](https://github.com/Livesh-L-28/xr-ai-studio/blob/v0.2.0/KNOWN_LIMITATIONS.md)

**[Install](#installation) · [Quickstart](#tutorials) · [Screenshots](#visual-gallery) · [Capabilities (124)](#all-124-capabilities) · [Templates (13)](#application-templates-13) · [Managers (17)](#management-interfaces-17) · [SDK Examples](#c-sdk-examples) · [Releases](https://github.com/Livesh-L-28/xr-ai-studio/releases/tag/v0.2.0)**

<br />

<img src="docs/images/studio-overview.png" alt="XR AI Studio v0.2.0 main workspace inside Unity 6000.3.5f2" width="100%" />

*Genuine screenshot captured inside Unity 6000.3.5f2 with the published `com.xrai.toolkit.core#v0.2.0` package installed directly from GitHub.*

</div>

---

## Overview

**XR AI Studio** is a reusable, domain-independent AI development framework for Unity, VR, AR, MR, games, and simulations—not a single hardcoded demo app. Developers can build, configure, validate, inspect, and extend AI applications using:

- **Provider-independent architecture** — local Ollama, OpenAI-compatible/vLLM, Gemini, Claude, Azure OpenAI, and custom registered providers.
- **Standalone core package** — zero mandatory VR Builder dependency, zero mandatory cloud provider, zero mandatory GPU for lightweight workflows.
- **Shared runtime engine** — Quick Builder, Visual Workflow Studio, Direct Unity Components, and the C# SDK all execute on the same runtime infrastructure.
- **Optional external services** — Faster Whisper STT, Kokoro ONNX TTS, FAISS/Chroma/Qdrant/pgvector, ONNX cross-encoder reranking, DOCX/HTML/PDF document parsing, and YOLO vision.
- **Optional XR adapters** — `com.xrai.xrit.toolkit` (XR Interaction Toolkit `3.0.11`) and `com.xrai.vrbuilder.toolkit` (VR Builder `5.9.0`).

---

## System Requirements

| Requirement | Supported / Verified |
|---|---|
| **Unity Editor** | **Unity 6000.3.5f2** (standard Unity 6 templates include `com.unity.modules.animation`) |
| **Git** | Installed and available in system `PATH` (for Unity Package Manager Git URLs) |
| **Core Package Dependencies** | `com.unity.nuget.newtonsoft-json` `3.2.1`, `com.unity.ugui` `2.0.0` (resolved automatically) |
| **Local LLM (optional)** | [Ollama](https://ollama.com/) (`qwen3:4b`, `llama3.2:3b`, `all-minilm:22m` verified locally) |
| **Optional Python Services** | Python **3.11** in isolated virtual environments (excluded from core UPM package) |
| **GPU** | Optional for lightweight/CPU workflows; verified locally on NVIDIA RTX 5060 Laptop GPU (8 GB VRAM) |

---

## Installation

### Option 1 — Unity Package Manager (Recommended)

1. Open **Unity 6000.3.5f2** → `Window → Package Management → Package Manager`.
2. Click **`+`** → **Install package from git URL...**
3. Paste the core package URL:

```text
https://github.com/Livesh-L-28/xr-ai-studio.git?path=Packages/com.xrai.toolkit.core#v0.2.0
```

4. Open **XR AI Studio** from the menu bar:
   `Tools → XR AI Toolkit → XR AI Studio`

### Option 2 — Optional XR Adapters

Install **after** `com.xrai.toolkit.core`:

- **XR Interaction Toolkit Adapter** (requires `com.unity.xr.interaction.toolkit` `3.0.11`):
  ```text
  https://github.com/Livesh-L-28/xr-ai-studio.git?path=Packages/com.xrai.xrit.toolkit#v0.2.0
  ```
- **VR Builder Adapter** (requires licensed MindPort `co.mindport.vrbuilder.core` `5.9.0` & `co.mindport.processengine` `1.0.0`):
  ```text
  https://github.com/Livesh-L-28/xr-ai-studio.git?path=Packages/com.xrai.vrbuilder.toolkit#v0.2.0
  ```

### Option 3 — Release Downloads (`v0.2.0`)

All release archives are available on the [v0.2.0 GitHub Release](https://github.com/Livesh-L-28/xr-ai-studio/releases/tag/v0.2.0):

| Asset | Size | Purpose | Download |
|---|---:|---|---|
| `com.xrai.toolkit.core-0.2.0.tgz` | 0.38 MB | Standalone core UPM tarball | [Download](https://github.com/Livesh-L-28/xr-ai-studio/releases/download/v0.2.0/com.xrai.toolkit.core-0.2.0.tgz) |
| `com.xrai.xrit.toolkit-0.2.0.tgz` | 0.01 MB | Optional XRIT `3.0.11` adapter tarball | [Download](https://github.com/Livesh-L-28/xr-ai-studio/releases/download/v0.2.0/com.xrai.xrit.toolkit-0.2.0.tgz) |
| `com.xrai.vrbuilder.toolkit-0.2.0.tgz` | 0.11 MB | Optional VR Builder `5.9.0` adapter tarball | [Download](https://github.com/Livesh-L-28/xr-ai-studio/releases/download/v0.2.0/com.xrai.vrbuilder.toolkit-0.2.0.tgz) |
| `optional-services.zip` | 0.06 MB | Optional Python services & setup scripts | [Download](https://github.com/Livesh-L-28/xr-ai-studio/releases/download/v0.2.0/optional-services.zip) |
| `XRAI_Studio_QuestTest.apk` | 27.10 MB | Android ARM64 IL2CPP test APK (build/CRC verified) | [Download](https://github.com/Livesh-L-28/xr-ai-studio/releases/download/v0.2.0/XRAI_Studio_QuestTest.apk) |
| `SHA256SUMS.txt` | — | SHA-256 verification checksums | [Download](https://github.com/Livesh-L-28/xr-ai-studio/releases/download/v0.2.0/SHA256SUMS.txt) |

### Optional Local AI Services Setup

Python virtual environments, model weights, local databases, and credentials are intentionally excluded from release packages. Provision only what you need:

```bash
# Local LLM & Embeddings (recommended starting point)
ollama pull qwen3:4b
ollama pull all-minilm:22m

# Optional Voice Services (Faster Whisper STT + Kokoro ONNX TTS)
# Extract optional-services.zip and run:
python Services/VoiceServices/setup_voice.py

# Optional Cross-Encoder Reranking Service
python Services/setup_rerank.py
```

For full vector database setup (FAISS, ChromaDB, Qdrant, pgvector), see [`Services/VECTOR_SERVICE.md`](https://github.com/Livesh-L-28/xr-ai-studio/blob/v0.2.0/Services/VECTOR_SERVICE.md) and [`Services/PgvectorValidation/README.md`](https://github.com/Livesh-L-28/xr-ai-studio/blob/v0.2.0/Services/PgvectorValidation/README.md).

---

## Visual Gallery

All screenshots below are **genuine captures from Unity 6000.3.5f2** running the published `com.xrai.toolkit.core#v0.2.0` package installed directly from GitHub in an isolated clean project. No artificial mockups or edited images were used.

### 1. Visual Workflow Studio
Connected RAG workflow (`System Prompt`, `Text Input`, `RAG Retrieval`, `LLM` using `qwen3:4b`, and `Chat Output`) with typed ports and minimap.

<img src="docs/images/visual-workflow.png" alt="Visual Workflow Studio with connected RAG workflow" width="100%" />

### 2. Quick Builder & Application Templates
Create reusable AI applications from natural-language prompts or the 13 registered templates (`Tools → XR AI Toolkit → Quick Builder (2.0)`).

<img src="docs/images/quick-builder.png" alt="XR AI Studio Quick Builder" width="100%" />

### 3. Management Hub (17 Interfaces & 13 Templates)
Unified management window exposing all 17 management interfaces in the left sidebar and all 13 registered workflow templates.

<img src="docs/images/management-hub.png" alt="XR AI Studio Management Hub showing 17 interfaces and 13 workflow templates" width="100%" />

### 4. LLM Provider Manager & Routing Profiles
Configure `LlmProviderProfileAsset` instances including routing quality score, expected latency, cost per 1K tokens, tool-calling capability, and task types.

<img src="docs/images/llm-provider.png" alt="LLM Provider Manager with Ollama qwen3:4b routing profile" width="100%" />

### 5. Knowledge Base & RAG Manager
Manage `KnowledgeBaseProfileAsset` profiles, lexical/semantic/hybrid retrieval, document ingestion, and external vector collection indexing.

<img src="docs/images/rag-manager.png" alt="Knowledge Base and RAG Manager" width="100%" />

### 6. Agent Manager & Tools / MCP Manager
| Agent Manager | Tools & MCP Manager |
|---|---|
| ![Agent Manager](docs/images/agent-manager.png) | ![Tools and MCP Manager](docs/images/tools-mcp.png) |

### 7. Voice & Audio Manager and Vision & Multimodal Manager
| Voice & Audio Manager (real detected microphones) | Vision & Multimodal Manager |
|---|---|
| ![Voice and Audio Manager](docs/images/voice-manager.png) | ![Vision and Multimodal Manager](docs/images/vision-manager.png) |

### 8. AI Service Manager (Hardware Detection & Local Lifecycle)
Real-time hardware detection (`Intel Core i9-14900HX`, `16087 MB RAM`, `NVIDIA GeForce RTX 5060 Laptop GPU`, `7899 MB VRAM`), Ollama discovery, and managed Python service lifecycle.

<img src="docs/images/service-manager.png" alt="AI Service Manager with live hardware detection" width="100%" />

### 9. Direct Unity GameObject Components
Attach `AiAssistantComponent`, `AiKnowledgeAssistantComponent`, `AiSceneObserverComponent`, and other runtime components directly to any GameObject alongside the Studio workspace.

<img src="docs/images/unity-components.png" alt="Direct Unity GameObject component Inspector alongside XR AI Studio" width="100%" />

> **Screenshot capture note:** All 12 Editor screenshots above were captured directly from Unity 6000.3.5f2 running `com.xrai.toolkit.core#v0.2.0`. Separate PlayMode runtime captures (`chatbot-demo.png`, `rag-demo.png`, `voice-demo.png`, `xr-demo.png`), `prefab-library.png`, and a live-populated `runtime-playground.png` were not captured in this automated Editor pass and are omitted rather than fabricated. PlayMode runtime behavior is covered by automated Unity PlayMode tests (`12/12` passed directly from the GitHub-installed `v0.2.0` package).

---

## Architecture

```mermaid
flowchart TB
    subgraph Dev["4 Development Approaches"]
        QB["Quick Builder"]
        VS["Visual Workflow Studio"]
        DC["Direct Unity Components"]
        SDK["C# SDK & NL Generator"]
    end

    subgraph Runtime["Shared Runtime Infrastructure"]
        WR["WorkflowRunner / RuntimeWorkflowRunner"]
        Disp["WorkflowRuntimeServiceDispatcher"]
        Router["LlmRouterAndFallbackService"]
        Auth["ActionAuthorizationService (Single-Use Tokens)"]
    end

    subgraph Subsystems["Core AI Subsystems"]
        LLM["LLMs (Ollama / OpenAI / Gemini / Claude / Azure)"]
        RAG["RAG (Local / OCR / Vector Stores / Rerank / Graph)"]
        AG["Agents, Native Tools & MCP"]
        MM["Vision, Camera & Voice Services"]
        MEM["Memory, Context & Safety Guardrails"]
        EVAL["Semantic Eval & Monitoring"]
    end

    Dev --> Runtime
    Runtime --> Subsystems
    XR["Optional Adapters: XRIT 3.0.11 / VR Builder 5.9.0"] -.-> Runtime
```

---

## Four Development Approaches

| Approach | Entry Point | Description |
|---|---|---|
| **Quick Builder** | `Tools → XR AI Toolkit → Quick Builder (2.0)` | Generate reusable `XraiApplicationAsset` apps from the 13 registered templates with minimal setup. |
| **Visual Workflow Studio** | `Tools → XR AI Toolkit → XR AI Studio` | Drag-and-drop node graph with typed ports, configuration Inspector, Workflow Doctor, persistence, and trace inspection. |
| **Direct Unity Components** | `Add Component → XR AI Toolkit` | Attach `AiAssistantComponent`, `AiKnowledgeAssistantComponent`, `AiNpcControllerComponent`, `AiSceneObserverComponent`, etc. directly to existing GameObjects. |
| **Developer SDK & NL Generation** | `XRAI.Toolkit.Runtime.*` | Public C# APIs for providers, registries, routing, workflows, evaluation, and `NaturalLanguageWorkflowGenerator.ProposeWithLlmAsync`. |

---

## Management Interfaces (17)

All 17 interfaces share `XraiManagementHubWindow` (`Tools → XR AI Toolkit → Management Hub`):

| ID | Interface | Responsibility |
|---|---|---|
| **M01** | **AI Model Manager** | Select saved provider/model profiles, authenticated discovery, runtime inference |
| **M02** | **Provider Manager** | CRUD LLM & embedding profiles, routing quality/latency/cost metadata, load shared route chain |
| **M03** | **Knowledge Base & RAG Manager** | Ingestion, chunking, OCR runtime binding, vector store indexing, retrieval checks |
| **M04** | **Agent Manager** | Roles, budgets, reusable agent templates, sequential/supervisor execution |
| **M05** | **Tools & MCP Manager** | Host tool registry, persisted allowlists, per-call approval, dry-run/execute, audit log |
| **M06** | **Scene & XR Context Manager** | Scene profiles, context captures, optional XR adapter bindings |
| **M07** | **Memory Manager** | Inspect, edit, redact, export, and delete session or persistent memory stores |
| **M08** | **Voice & Audio Manager** | STT/TTS/voice profiles, microphone enumeration, endpoint health checks |
| **M09** | **Vision & Multimodal Manager** | Vision/OCR profiles, camera capture attachment, image inference |
| **M10** | **System Prompt & Structured Output Manager** | Prompt templates and JSON schema assets with live validation |
| **M11** | **Evaluation Manager** | Dataset & semantic RAG evaluation against saved workflows with JSON export |
| **M12** | **Monitoring & Diagnostics Manager** | Diagnostic events, token/cost tracking, Ollama phase timings (`load`/`prompt_eval`/`eval`) |
| **M13** | **Deployment Manager** | Environment endpoint overrides (`Development`, `Staging`, `Quest`) |
| **M14** | **AI Service Manager** | Hardware detection, Ollama discovery, managed Python service startup/shutdown |
| **M15** | **Workflow & Template Manager** | Browse, validate, and open all 13 registered workflow templates |
| **M16** | **Reusable Configuration Profile Manager** | CRUD/duplicate reusable `ScriptableObject` profiles across all subsystems |
| **M17** | **Security & Governance Manager** | Explicit tool allowlists, prompt-injection scanning/wrapping, audits, approval state |

---

## Application Templates (13)

Registered in `ApplicationTemplateRegistry`:

| # | Template ID | Name | Key Capabilities |
|---:|---|---|---|
| 1 | `ai_chatbot` | AI Chatbot | LLM + isolated session memory |
| 2 | `voice_assistant` | Voice Assistant | STT → Router → LLM → TTS → Audio (explicit `TtsOptional` fallback) |
| 3 | `document_assistant` | Document Assistant | RAG retrieval + grounded LLM with citations |
| 4 | `intelligent_npc` | Intelligent NPC | Personality LLM + connected conversation memory |
| 5 | `industrial_training` | Industrial Trainer | RAG + scene context + structured output + approved action |
| 6 | `equipment_troubleshooting` | Troubleshooting Assistant | Manual evidence + multi-object scene context |
| 7 | `vision_assistant` | Vision Assistant | Camera/image vision observation (as untrusted data) + LLM |
| 8 | `multi_agent_assistant` | Multi-Agent System | Connected RAG + bounded multi-agent orchestration |
| 9 | `api_connected_assistant` | API-Connected Assistant | Allowlisted REST/tool execution + LLM |
| 10 | `ai_tutor` | AI Tutor | Curriculum RAG + isolated learner memory |
| 11 | `ar_object_assistant` | AR Object Assistant | Spatial/selected object context + LLM |
| 12 | `event_driven_automation` | AI Automation | Named event trigger + structured output + human-approved action |
| 13 | `scene_voice_knowledge_assistant` | Multimodal Scene Voice Knowledge Assistant | Voice + RAG + scene context + memory + LLM + audio output |

---

## AI Provider Compatibility

| Provider | Support | Verification Status |
|---|---|---|
| **Ollama** | Chat, streaming, `think: false`, discovery, phase timings, native tools | **Live verified** (`qwen3:4b`, `llama3.2:3b`, `all-minilm:22m`) |
| **OpenAI-Compatible / vLLM** | `/v1/chat/completions`, streaming SSE, discovery, opt-in native tools | Protocol-verified adapter |
| **Gemini** | Native HTTP/SSE generation & authenticated discovery | Protocol-verified (live API key absent) |
| **Claude** | Native `/v1/messages` HTTP/SSE & authenticated discovery | Protocol-verified (live API key absent) |
| **Azure OpenAI** | Native deployment chat completions HTTP/SSE & API version | Protocol-verified (live API key absent) |
| **OpenAI Image Generation** | `gpt-image` adapter with PNG/size/MIME validation | Protocol-verified (live API key absent) |
| **Faster Whisper / Kokoro ONNX** | Isolated local CPU HTTP services (`/stt`, `/tts`) | **Live verified** via HTTP WAV tests |
| **FAISS / Chroma / Qdrant / pgvector** | External vector store adapters with caller permissions | **Live verified** (Python + Unity 9/9) |
| **ONNX Cross-Encoder Reranker** | Pairwise reranking service with auth & bounds | **Live verified** (CPU ONNX) |
| **Custom Providers** | `XraiProviderRegistry`, `ImageGenerationProviderRegistry`, `OcrProviderRegistry` | Extensible public C# API |

---

## C# SDK Examples

### Constrained Provider Routing & Fallback

```csharp
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Workflow;

public static class RoutingExample
{
    public static async Task<LlmRoutedResponse> RunAsync(
        IAiAssistantProvider fastLocalProvider,
        IAiAssistantProvider cloudProvider,
        CancellationToken ct)
    {
        var router = new LlmRouterAndFallbackService();
        router.AddProvider(fastLocalProvider, new LlmProviderRouteProfile
        {
            QualityScore = 3.8,
            ExpectedLatencyMs = 800,
            CostPer1KTokens = 0.0,
            SupportsToolCalling = true,
            TaskTypes = new List<string> { "chat", "rag" }
        });
        router.AddProvider(cloudProvider, new LlmProviderRouteProfile
        {
            QualityScore = 4.7,
            ExpectedLatencyMs = 1500,
            CostPer1KTokens = 0.5,
            SupportsVision = true,
            TaskTypes = new List<string> { "chat", "rag", "inspection" }
        });

        var request = new AiQueryRequest
        {
            Question = "Summarize the pre-inspection safety check.",
            Routing = new AiRoutingHints
            {
                TaskType = "rag",
                Objective = "lowestcost",
                MaximumCostPer1KTokens = 1.0
            }
        };

        return await router.ExecuteWithFallbackAsync(request, ct);
    }
}
```

### Execute a Registered Application Template

```csharp
using System.Threading.Tasks;
using XRAI.Toolkit.Runtime.Templates;
using XRAI.Toolkit.Runtime.Workflow;

public static class TemplateExample
{
    public static async Task<WorkflowExecutionResult> AskAsync(string question)
    {
        WorkflowGraph graph = ApplicationTemplateRegistry.Build("document_assistant");
        return await WorkflowRunner.ExecuteAsync(graph, question);
    }
}
```

---

## Tutorials

### Tutorial 1 — Beginner Chatbot (2 Minutes)
1. Start Ollama locally with `ollama pull qwen3:4b`.
2. Open `Tools → XR AI Toolkit → Quick Builder (2.0)` → select **AI Chatbot**.
3. Set Provider to **Ollama**, endpoint `http://127.0.0.1:11434`, model `qwen3:4b`.
4. Create the application asset, open it in **XR AI Studio**, and press **Run** or type in **Playground**.

### Tutorial 2 — Grounded RAG Assistant
1. Open **Knowledge Base & RAG Manager** (`Tools → XR AI Toolkit → Management Hub → 3. Knowledge Base & RAG`).
2. Create a `KnowledgeBaseProfileAsset` and point it at a local `.txt`, `.md`, `.csv`, or `.json` file (or configure an external parser for `.docx`/`.html`/compressed `.pdf`).
3. Open **XR AI Studio**, load the **Document Assistant** template, link your document to the **RAG Retrieval** node, and press **Run**.
4. Inspect retrieved evidence and citations in the **Knowledge** and **Execution Trace** tabs.

### Tutorial 3 — Voice Assistant
1. Start the optional voice services from `Services/VoiceServices/` (Faster Whisper on `8781`, Kokoro ONNX on `8782`).
2. Open **Voice & Audio Manager** (`8. Voice & Audio`) and verify microphone enumeration and STT/TTS health checks.
3. Load the **Voice Assistant** template and bind an `AudioSource` (or enable `TtsOptional` for explicit text-only fallback).

### Tutorial 4 — Computer Vision Assistant
1. Configure an `XraiVisionManagerProfileAsset` pointing to an HTTPS or loopback HTTP vision endpoint.
2. In **Vision & Multimodal Manager** (`9. Vision & Multimodal`), select your Vision profile and saved `WorkflowAsset`.
3. Click **Attach Vision Workflow, Provider and Camera to Selected GameObject** to wire `UnityCameraVisionCapture` to `RuntimeWorkflowRunner`.

### Tutorial 5 — Agents & Approved Tools
1. Open **Agent Manager** (`4. Agent Manager`), create an `XraiAgentManagerProfileAsset`, and add reusable roles from `AgentTemplateRegistry`.
2. Open **Tools & MCP Manager** (`5. Tools & MCP`), configure an explicit allowlist policy (`XraiToolPolicyProfileAsset`), and verify dry-run invocation.
3. For structured side-effect actions, supply a host `WorkflowRunner.ActionApprovalHandler` returning single-use tokens from `AuthorizationService`.

### Tutorial 6 — XR & Scene-Aware Integration
1. Install the optional XRIT adapter (`com.xrai.xrit.toolkit#v0.2.0`) alongside `com.unity.xr.interaction.toolkit` `3.0.11`.
2. Attach `AiSceneObserverComponent` to your interactive scene objects.
3. Load **AR Object Assistant** or **Industrial Trainer** so live hover/selection/grab state flows into the prompt as untrusted scene context.

---

## All 124 Capabilities

Statuses are generated directly from [`Documentation/CURRENT_ACCEPTANCE.json`](https://github.com/Livesh-L-28/xr-ai-studio/blob/v0.2.0/Documentation/CURRENT_ACCEPTANCE.json) on the published `v0.2.0` release:

- **✅ `VERIFIED`:** `7/124` (full derived obligation verified with mapped exact-package evidence)
- **🟡 `PARTIAL`:** `74/124` (implemented with partial or scoped live/unit evidence, or external prereq remaining)
- **🔵 `IMPLEMENTED_UNVERIFIED`:** `43/124` (implemented in `v0.2.0`; per-ID release acceptance mapping pending)

<details>
<summary><strong>Expand full 124-capability matrix (A01–J12)</strong></summary>

| ID | Requirement | Status |
|---|---|---|
| `A01` | Local LLM: Ollama, llama.cpp, LM Studio | 🟡 `PARTIAL` |
| `A02` | Cloud providers: OpenAI, Gemini, Claude, Azure OpenAI | 🟡 `PARTIAL` |
| `A03` | Inference servers: vLLM & OpenAI-compatible | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `A04` | Model discovery & capability detection | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `A05` | Model routing (task/quality/latency/cost) | 🟡 `PARTIAL` |
| `A06` | Multi-model workflows | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `A07` | JSON & structured schema enforcement | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `A08` | Native provider function calling | 🟡 `PARTIAL` |
| `A09` | Streaming text generation | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `A10` | Provider-specific reasoning controls | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `A11` | Complete model parameter configuration | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `A12` | Retries, timeouts, cancellation & fallback | 🟡 `PARTIAL` |
| `A13` | Externally fine-tuned models & adapters | 🟡 `PARTIAL` |
| `A14` | Token tracking, cost budgets & request limits | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `A15` | Prompt caching where supported | 🟡 `PARTIAL` |
| `B01` | PDF, TXT, CSV, JSON, DOCX, Markdown, HTML ingestion | 🟡 `PARTIAL` |
| `B02` | File, folder, website, API, database sources | 🟡 `PARTIAL` |
| `B03` | OCR for scanned documents | 🟡 `PARTIAL` |
| `B04` | Fixed, recursive, sentence, semantic, parent-child chunking | 🟡 `PARTIAL` |
| `B05` | Local & cloud embedding providers | 🟡 `PARTIAL` |
| `B06` | FAISS, Chroma, Qdrant, pgvector adapters | 🟡 `PARTIAL` |
| `B07` | Dense, sparse, lexical & hybrid retrieval | 🟡 `PARTIAL` |
| `B08` | Cross-encoder & provider-based reranking | 🟡 `PARTIAL` |
| `B09` | Query rewriting, expansion & decomposition | 🟡 `PARTIAL` |
| `B10` | Context compression | 🟡 `PARTIAL` |
| `B11` | Metadata & permission filtering | 🟡 `PARTIAL` |
| `B12` | Agentic RAG | 🟡 `PARTIAL` |
| `B13` | Graph RAG | 🟡 `PARTIAL` |
| `B14` | KB import, update, delete, versioning, reindexing | 🟡 `PARTIAL` |
| `B15` | Citations, evidence grounding & abstention | 🟡 `PARTIAL` |
| `B16` | Retrieval relevance, recall & faithfulness evaluation | 🟡 `PARTIAL` |
| `C01` | Goal-driven single agents | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `C02` | Specialized multi-agent systems | 🟡 `PARTIAL` |
| `C03` | Supervisor agents | 🟡 `PARTIAL` |
| `C04` | Bounded multi-step planning | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `C05` | Registered tool calling | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `C06` | Agent-specific memory | 🟡 `PARTIAL` |
| `C07` | Human approval | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `C08` | Structured agent communication | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `C09` | Iteration, time, token & cost limits | 🟡 `PARTIAL` |
| `C10` | Agent execution tracing | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `C11` | Real MCP integration | 🟡 `PARTIAL` |
| `C12` | Reusable agent templates | 🟡 `PARTIAL` |
| `D01` | Vision-language model reasoning over actual image inputs | 🟡 `PARTIAL` |
| `D02` | Unity Camera capture with lifecycle and permission handling | 🟡 `PARTIAL` |
| `D03` | Texture2D/image ingestion and supported format validation | 🟡 `PARTIAL` |
| `D04` | Actual YOLO object detection with confidence and labels | 🟡 `PARTIAL` |
| `D05` | Actual image classification | 🟡 `PARTIAL` |
| `D06` | Actual segmentation with usable masks | 🟡 `PARTIAL` |
| `D07` | OCR on real image/scanned input | 🟡 `PARTIAL` |
| `D08` | Spatial grounding | 🟡 `PARTIAL` |
| `D09` | Gesture, Image Generation, Video frame understanding | 🟡 `PARTIAL` |
| `D10` | Gesture, Image Generation, Video frame understanding | 🟡 `PARTIAL` |
| `D11` | Gesture, Image Generation, Video frame understanding | 🟡 `PARTIAL` |
| `E01` | Local/cloud STT & TTS | 🟡 `PARTIAL` |
| `E02` | Local/cloud STT & TTS | 🟡 `PARTIAL` |
| `E03` | Streaming voice interaction with bounded buffering | 🟡 `PARTIAL` |
| `E04` | Voice activity detection | 🟡 `PARTIAL` |
| `E05` | Wake-word activation | 🟡 `PARTIAL` |
| `E06` | Audio noise reduction and normalization | 🟡 `PARTIAL` |
| `E07` | Speech interruption and cancellation | 🟡 `PARTIAL` |
| `E08` | Push-to-talk lifecycle | 🟡 `PARTIAL` |
| `E09` | Multilingual speech recognition/synthesis where provider supports it | 🟡 `PARTIAL` |
| `E10` | Spatial audio output | 🟡 `PARTIAL` |
| `E11` | Lip synchronization driven by actual voice output | 🟡 `PARTIAL` |
| `E12` | Voice events and cleanup across recording/recognition/synthesis/playback | 🟡 `PARTIAL` |
| `F01` | Registered scene objects, selection, highlighting | 🟡 `PARTIAL` |
| `F02` | Registered scene objects, selection, highlighting | 🟡 `PARTIAL` |
| `F03` | Spatial relationship reasoning | 🟡 `PARTIAL` |
| `F04` | Grabbed and pointed interaction context | 🟡 `PARTIAL` |
| `F05` | Reusable NPC context and behavior integration | 🟡 `PARTIAL` |
| `F06` | Bounded navigation/NavMesh integration | 🟡 `PARTIAL` |
| `F07` | Reusable training/procedure integration | 🟡 `PARTIAL` |
| `F08` | Adaptive hints grounded in application context | 🟡 `PARTIAL` |
| `F09` | Animator integration | 🟡 `PARTIAL` |
| `F10` | Unity scene event integration | 🟡 `PARTIAL` |
| `F11` | Optional VR Builder and XR Interaction Toolkit integration | 🟡 `PARTIAL` |
| `G01` | Short-term & persistent memory | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `G02` | Short-term & persistent memory | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `G03` | Semantic memory retrieval | 🟡 `PARTIAL` |
| `G04` | Episodic memory retrieval | 🟡 `PARTIAL` |
| `G05` | User profiles with controlled updates | 🟡 `PARTIAL` |
| `G06` | Session/user/application isolation | 🟡 `PARTIAL` |
| `G07` | Conversation summarization | 🟡 `PARTIAL` |
| `G08` | Context token budgeting | 🟡 `PARTIAL` |
| `G09` | Inspect/edit/export/delete memory | ✅ `VERIFIED` |
| `G10` | Interchangeable persistent memory adapters | 🟡 `PARTIAL` |
| `H01` | Allowlisted REST API execution | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `H02` | Custom C# function registration/execution | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `H03` | Unity Event tool adapters | ✅ `VERIFIED` |
| `H04` | Supported read-only database integrations | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `H05` | Authenticated/bounded webhooks | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `H06` | Actual MCP transport/discovery/tool execution | 🟡 `PARTIAL` |
| `H07` | Runtime event triggers | 🟡 `PARTIAL` |
| `H08` | Conditional branches | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `H09` | Switch routing | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `H10` | Bounded loops | ✅ `VERIFIED` |
| `H11` | Parallel workflow branches | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `H12` | Bounded reusable subworkflows | ✅ `VERIFIED` |
| `H13` | Request-bound human approval and denied/revoked execution | ✅ `VERIFIED` |
| `I01` | Input contract/content validation | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `I02` | Output and structured schema validation | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `I03` | Tool/action/endpoint allowlists | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `I04` | Authorization and request-bound permissions | ✅ `VERIFIED` |
| `I05` | Secure environment credential handling | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `I06` | Sensitive information redaction | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `I07` | Auditable security decisions | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `I08` | Evidence grounding and safe abstention | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `I09` | Rate limiting and request budgets | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `I10` | Safe failure/recovery/degradation | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `I11` | Retention and data protection policies | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `I12` | Prompt-injection boundaries and constrained tool execution | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `J01` | Dataset-driven evaluation | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `J02` | Prompt comparison | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `J03` | Model comparison | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `J04` | Retrieval/grounding evaluation | ✅ `VERIFIED` |
| `J05` | Agent execution evaluation | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `J06` | Tool correctness/regression evaluation | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `J07` | Structured execution traces | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `J08` | Latency/throughput monitoring | 🟡 `PARTIAL` |
| `J09` | Token/cost/resource monitoring | 🟡 `PARTIAL` |
| `J10` | Prompt/model/configuration versioning | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `J11` | Regression reports and checks | 🔵 `IMPLEMENTED_UNVERIFIED` |
| `J12` | Deployment profiles and operational limits | 🔵 `IMPLEMENTED_UNVERIFIED` |

</details>

---

## Validation Summary (`v0.2.0`)

| Suite / Gate | Result | Notes |
|---|---|---|
| Clean UPM **EditMode** | **349/349 passed** | `0` failed, `0` skipped (`94.85s`) |
| Clean UPM **PlayMode** | **12/12 passed** | `0` failed, `0` skipped (`9.70s`) |
| **GitHub UPM Install** (`#v0.2.0`) | **12/12 PlayMode passed** | Installed directly from GitHub URL in clean Unity 6000.3.5f2 project |
| **Windows x64 Build** | **Passed** | `XRAI_Studio_Examples.exe` |
| **Android ARM64 IL2CPP Build** | **Passed** | `28,421,566` bytes; CRC & ARM64 native libs verified (device run not performed) |
| **Python Services** | **34/35 passed** | `1` pgvector skip without DSN (`35/35` passed with isolated pgvector cluster) |
| **XRIT Adapter (`3.0.11`)** | **10/10 passed** | Software PlayMode integration |
| **Live Unity Services** | **9/9 passed** | Ollama `qwen3:4b`/`all-minilm:22m`, FAISS, Chroma, Qdrant, pgvector, Kokoro, Whisper, DOCX/HTML/PDF |

---

## Troubleshooting

- **`CS1069: Animator could not be found` on a minimal blank project:** Standard Unity 6 templates already include `com.unity.modules.animation`. If using a stripped-down `manifest.json`, add `"com.unity.modules.animation": "1.0.0"`.
- **Ollama connection refused:** Confirm Ollama is running on `http://127.0.0.1:11434` (`ollama list`) and check port status in **AI Service Manager**.
- **RAG returns grounded failure or abstains:** Verify the document path exists, and use a strong grounding model (`qwen3:4b` passed semantic grounding checks; `llama3.2:3b` exhibited false abstention on the same prompt).
- **Cloud provider returns credential error:** Set the configured environment variable (e.g. `OPENAI_API_KEY`, `XRAI_OPENAI_API_KEY`) in your OS/process environment; raw API keys are never stored inside Unity assets.
- **Git URL install fails in Unity:** Confirm `git` is installed and accessible on `PATH`, then restart Unity Hub / Editor.

---

## Security & Privacy

- **Zero hardcoded secrets:** Credentials are read exclusively from configured environment variables at request time.
- **Single-use request-bound action approval tokens:** Prevents serialized workflow flags or model output from self-authorizing side effects.
- **Endpoint validation:** Remote authenticated endpoints require HTTPS; URLs with embedded credentials or secret query strings are rejected.
- **Prompt-injection framing & PII redaction:** Untrusted evidence and scene context are wrapped as data blocks; email, bearer token, API key, and phone patterns are redacted from logs/exports.
- See [`SECURITY.md`](https://github.com/Livesh-L-28/xr-ai-studio/blob/v0.2.0/SECURITY.md).

---

## Known Limitations

- **Cloud API credentials:** Live OpenAI, Gemini, Claude, Azure OpenAI, OpenAI Image Generation, and external OCR endpoints were not tested with live keys in this release environment.
- **Physical XR / Android / Audio hardware:** Android ARM64 IL2CPP builds compile and pass packaging checks, but on-device Meta Quest/Android execution and physical microphone/speaker testing were not performed.
- **Optional VR Builder adapter:** Requires licensed MindPort packages (`co.mindport.vrbuilder.core` `5.9.0`, `co.mindport.processengine` `1.0.0`) installed separately.
- **Formal acceptance ledger:** `CURRENT_ACCEPTANCE.json` enforces strict per-ID release gating; see [`KNOWN_LIMITATIONS.md`](https://github.com/Livesh-L-28/xr-ai-studio/blob/v0.2.0/KNOWN_LIMITATIONS.md) for full details.

---

## Contributing & License

- **Contributing:** See [`CONTRIBUTING.md`](https://github.com/Livesh-L-28/xr-ai-studio/blob/v0.2.0/CONTRIBUTING.md)
- **Third-Party Notices:** See [`THIRD_PARTY_NOTICES.md`](https://github.com/Livesh-L-28/xr-ai-studio/blob/v0.2.0/THIRD_PARTY_NOTICES.md)
- **Changelog:** See [`CHANGELOG.md`](https://github.com/Livesh-L-28/xr-ai-studio/blob/v0.2.0/CHANGELOG.md)
- **License:** [Apache License 2.0](LICENSE)
- **Author:** Livesh L ([Livesh-L-28](https://github.com/Livesh-L-28))
