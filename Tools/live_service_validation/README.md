# Independent Unity live service acceptance

`run_live_services.py` creates a new Unity project whose only framework dependency is a copied, SHA256-verified release core `.tgz`. It copies no development project Assets, Library or settings. The separate test assembly invokes real shipped providers, workflow methods and ordinary Unity components against actual local services. It never substitutes mocks or fixture endpoints.

Prerequisites are Unity 6000.3.5f2, the optional vector Python environment, the separately provisioned voice environment/models, an isolated PostgreSQL installation created by `Services/PgvectorValidation/setup_isolated_pgvector.ps1`, and a running local Ollama instance already containing `all-minilm:22m` and `llama3.2:3b`. No models or dependencies are installed by this test command. Run Unity validation jobs serially.

```powershell
& Services/.venv-vector/Scripts/python.exe Tools/live_service_validation/run_live_services.py --repository . --core-package ReleaseValidation/current/packages/com.xrai.toolkit.core-0.1.0.tgz --expected-package-sha256 <actual-reviewed-sha256> --vector-python Services/.venv-vector/Scripts/python.exe --voice-python <isolated-voice-python> --voice-models <provisioned-model-directory> --postgres-root <isolated-postgres-root> --output ReleaseValidation/current/LiveServiceAcceptance
```

Choose a new empty output directory for each run. The command creates an owned PostgreSQL data directory and random SCRAM credential, then starts four token-protected vector services and one voice service on unused loopback ports. Credentials reach child processes through environment variables and never enter JSON configuration/evidence. Only owned processes and the owned database cluster are stopped. Existing Ollama and installed database services are preserved.

Each vector case performs real Ollama embeddings, SDK indexing/retrieval, source metadata checks, filtering before top-k, document deletion, upsert/reindex, client reconnection, authorization rejection, backend identity rejection and cancellation. It also runs the shipped workflow document-index/retrieval methods and an ordinary assistant component backed by actual vector retrieval and actual Ollama generation. Voice cases synthesize with Kokoro and recognize with Faster Whisper through the Unity REST adapters, then exercise malformed input, pre-cancelled requests and recovery. The generated WAV contains original spoken text. Three further cases create original DOCX, HTML and valid text PDF documents and execute real processing-service extraction through the shipped HTTP parser and workflow vector-ingestion/retrieval path; they also verify authentication and cancellation. The orchestrator starts the optional processing service on its own loopback port.

`evidence/live-service-acceptance.json` binds package/test/orchestrator hashes, process result and test XML totals. Missing XML, any failed/skipped test or an unexpected test count fails the command. Per-case JSON, Unity XML/logs, original generated speech and service logs remain in the same evidence directory.

These checks do not establish physical-device execution, microphone capture, speaker playback, perceptual audio quality, production database authorization or sustained workload limits. Passing them does not mark the framework production-ready.
