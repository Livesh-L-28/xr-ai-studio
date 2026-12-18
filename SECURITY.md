# Security Policy

## Credential Handling
- **Never hardcode API keys or bearer tokens** in Unity scenes, `WorkflowAsset` JSON, `ScriptableObject` profiles, or distributed player builds.
- `LlmProviderProfileAsset` and `WorkflowNode` store only an **environment variable name** (default: `XRAI_AI_BEARER_TOKEN`), never raw secrets.
- For distributed desktop/XR builds connecting to commercial LLM/STT/TTS APIs, route requests through a server-side proxy that holds credentials rather than embedding keys in client binaries.
- `ToolkitDiagnosticRegistry.RedactSensitive` redacts bearer tokens from diagnostic logs.

## Reporting a Vulnerability
Please report security issues privately via GitHub Security Advisories or by contacting the repository maintainer before public disclosure.
