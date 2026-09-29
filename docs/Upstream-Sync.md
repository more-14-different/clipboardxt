# Upstream Sync Ledger

- Upstream: https://github.com/chaojimct/clipboardx
- History mode: content import; no Git merge base
- Approximate imported baseline: v1.9.5 (`01eff27272d764a564f2900ef3b8173dbf6b1cbf`)
- Last reviewed: v1.9.12 (`d7c08573cdb325955dd646b36f2b6a95f4fefbd3`)
- Product tags: ClipboardXt only; a tag such as `v2.0.0` does not identify upstream coverage
- Upstream review tag: not created by this review

| Upstream | Status | Local commit | Verification |
|---|---|---|---|
| v1.9.6 `291465f73b4501386454fe465a50c5d0919fc2f9` | adapted | `31784a2bf23b7ecba00f8996e19b37d521647dae` | popup placement tests |
| v1.9.7 `1045fa2cc2716c61ecf19517ed298082581cae61` | adapted | `31784a2bf23b7ecba00f8996e19b37d521647dae` | startup tests |
| v1.9.8 `0a1ee78d99b8f6c33392516e9bf7b502b673f633` | adapted | `7f9b5d7b636c92113f7d5fcee849577655e1b227`<br>`b571227d891d115c023ac8ed13b1f769b06e5d2f`<br>`13c40c35b5ff28ddf142a302362ecfaedd18a20a`<br>`ff4b7407fd1436f62d8ef81cfa1e3874b8f4714f`<br>`390fc526092bf483e8043baeef8385f2a5c6fb6e`<br>`f93e0e11b03df8f80712a14f6509732455cbd064`<br>`cf13674422502e8bd028b519b07140f10ad1bdc3`<br>`98516a360de9b11a7e684dee0b9c432ac7786330` | navigation-intent, WPS/manual-fallback, native-injection, and startup tests |
| v1.9.8 background folder capture | superseded | `ca4e6e1a019bc222f1c77bf9f304d736a79d7c0c`<br>`27f053f9edd87242f6554cd1c581918b93b88232`<br>`01e80f1ac772cfc6884d149964dbcb39fd35c888`<br>`eba6c66649d8a75481486d3a6415cbf2b7970895`<br>`213250511d2c4e77ed7788872b5c6b193b304eba` | folder-resolution worker/coordinator tests |
| v1.9.8 `_Dev` task name | not-applicable | `6cd5ef15e6b25333b82e3c51b2bd4c21bc89df50` | `ManagesStartupRegistration_OnlyInReleaseBuilds` |
| v1.9.9 `91fd11d809a169b25ec33893ba252dc0b35cf59c` | adapted | `418b890b62ff9397973bf5b42832bb3c483402a3`<br>`39f0934c8f53afe304fd44c2da9e7e6841e5cea3` | Explorer Quick Find tests |
| v1.9.10 migrator `599b45470700a7c5e6ed778a16a1b0f16332d2b3` | not-applicable | — | Upstream now uses its legacy update channel to move users to `chaojimct/clipx`; ClipboardXt remains an independently released product and must not disable its own startup registration or replace itself with another application |
| v1.9.10 migration release `5e01344efa10422254811c5366e3b16e37aba29b` | adapted (package validation only); migration workflow not-applicable | `0a964b736d201e8448c6201bf31d6ffc67be9600` | The ClipboardXt release workflow now reopens every flavor/runtime zip and verifies its expected executable is at the archive root; its normal product release workflow remains in place |
| v1.9.10 single-entry zip check `28a6573b4f3f9129b7b4fbf882fc0c0cf165cf7b` | adapted | `0a964b736d201e8448c6201bf31d6ffc67be9600` | A real one-entry ClipboardOnly FDD package passed the array-preserving `@(...)` validation; workflow YAML parsed successfully |
| v1.9.11 migrator DPI layout `dbe733eb2b820b8ef5991f8aed2a23c34d249289` | not-applicable | — | Fixes the new upstream WinForms migrator only; ClipboardXt does not contain that migrator and its WPF application already declares PerMonitorV2 |
| `.workbuddy/` ignore `c494b486cc7dbbf0f5ad2c7b7bf085e6c7a84635` | not-applicable | — | Host-specific upstream tooling directory is not used by this repository |
| v1.9.12 migrator diagnostics `881c494e13371b6daadc9f08293117c1feed385d` | not-applicable | — | Changes only the upstream migrator's WinForms DPI self-check and simulated-scale diagnostics |
| v1.9.12 release metadata `d7c08573cdb325955dd646b36f2b6a95f4fefbd3` | not-applicable | — | Version and documentation update for the upstream-only migrator |

## Manual verification not performed

- Live WPS Open/Save dialogs: WPS is not installed in the verification environment, so live smoke testing was not performed.
- WPS Qt manual keyboard fallback: when native focus or a child input HWND cannot be verified, the safety policy aborts before sending input; without a live WPS check, this fallback may be unavailable for some dialogs.
