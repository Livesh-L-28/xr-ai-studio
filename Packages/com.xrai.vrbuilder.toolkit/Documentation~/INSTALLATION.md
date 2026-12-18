# Installation Guide

1. Ensure Unity `6000.3.5f2` (or compatible Unity 6.0+) is installed.
2. Add the verified baseline dependencies to `Packages/manifest.json` (MindPort packages are resolved directly via Git URLs, not a custom UPM registry, and `co.mindport.processengine` is pinned to `v1.0.0` to prevent accidental resolution to incompatible `1.1.0`):
   - `"co.mindport.processengine": "https://github.com/MindPort-GmbH/VR-Builder-Core-Runtime.git#v1.0.0"`
   - `"co.mindport.vrbuilder.core": "https://github.com/MindPort-GmbH/VR-Builder.git#v5.9.0"`
   - `"com.unity.nuget.newtonsoft-json": "3.2.1"`
   - `"com.unity.localization": "1.5.4"`
   - `"com.unity.ugui": "2.0.0"`
3. Add `"com.xrai.vrbuilder.toolkit"` via UPM local path (`file:...`) or Git URL.
4. Optionally add `"testables": ["com.xrai.vrbuilder.toolkit"]` to run the package's EditMode and PlayMode tests.
5. Verify in `Packages/packages-lock.json` that `co.mindport.vrbuilder.core` resolves to `#v5.9.0` and `co.mindport.processengine` resolves to `#v1.0.0`.
