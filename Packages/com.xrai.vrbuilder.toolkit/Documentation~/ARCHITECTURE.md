# Architecture

```
Unity Scene / VR Builder Process
  -> XRAI.Toolkit.VRBuilder.Runtime (Behaviors, Conditions, SemanticSceneObject, AiToolkitRuntimeRegistry)
  -> XRAI.Toolkit.Runtime (Zero VR Builder dependencies: Contracts, Providers, Knowledge, Context, Evaluation, Voice, Memory, Diagnostics)
  -> Provider Adapters (Mock, Generic REST, or private domain adapters outside the package)
```
