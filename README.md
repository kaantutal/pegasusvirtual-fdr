# PegasusFDR 0.2.14 Beta — Compatibility review
Windows x64 / .NET 10 / read-only simulation recorder. No real-world aircraft operation. This is a source package, not a certified build.

## Supported booking type identifiers
- XPUIPC: ToLiss A320neo (A20N), A320ceo (A320), A321neo (A21N), Zibo 737-800 (B738), LevelUp 737-800 (B738).
- FSUIPC: FSLabs A321neo (A21N), PMDG 737-800 (B738), existing Fenix A320 (A320).
- Ambiguous aircraft or CEO/NEO variant is rejected; the current Pegasus fleet does not include A321ceo. No new aircraft registrations or API model strings are invented.

## Compatibility policy
Target custom cockpit models use explicit pilot confirmations for parking brake and front door at the stand. This is an attestation, not automatic data detection. Fresh valid position, stationary ground state, two valid engines off, matching booking and server airport checks remain required. Fenix retains its previous checks. No write access to simulator offsets.

For the targeted custom cockpit models, generic switch/engine-system mappings are not proven; automatic door, parking brake, light, stall/overspeed flag, flap/gear, reverse, N1-based taxi, fuel and G-based deductions are therefore not scored. Raw values are still visible in Diagnostics when available. Common flight speed, attitude, altitude and descent/touchdown candidates remain provisional; XPUIPC may not expose all optional channels. Slew and sim-rate disqualification remain active when detected, as do existing server booking/fleet/arrival checks. Altimeter and runway geometry are not implemented. A high score with limited coverage does not demonstrate a penalty-free flight. Synthetic tests do not establish simulator compatibility.

## Build and deployment
Upload source contents to the root of the existing PegasusFDR-beta GitHub repository. If browser upload skips .github, replace the existing .github/workflows/installer.yml from this archive. Actions > PegasusFDR Installer > Run workflow > main. Tests must pass before publishing. Artifact PegasusFDR-0.2.14-Installer contains Setup.exe and its matching version.json (generated with SHA-256 and size). Installer is unsigned. Test it before publishing; upload EXE first, then version.json, to httpdocs/downloads/.

Existing website V2.9.8 with fleet and manifest updates: no SQL/PHP replacement required. Website-Update is a server reference only, not a deployment instruction. Do not overwrite the existing site. Keep previous release files for rollback.

## Validation status
No Windows/.NET runtime or simulator available during this edit. CI regression tests and live per-model validation are mandatory before production. See TEST-PLANI-TR.txt.
