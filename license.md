# Olmost License Notes

This file is a practical license inventory for deployment and internal review.
It is not legal advice.

## Olmost application code

- Repository: `Olmost`
- Current status: no separate open-source license is granted for the Olmost application code unless the repository owner publishes one later.
- Suggested internal use: treat Olmost source code and installer output as proprietary internal software.

## Third-party components currently used by Olmost

| Component | Version | Usage in Olmost | License |
| --- | --- | --- | --- |
| `NAudio` | `2.3.0` | Audio format conversion before Whisper transcription | MIT |
| `Whisper.net` | `1.9.1-preview1` | .NET binding used to run transcription | MIT |
| `Whisper.net.Runtime` | `1.9.1-preview1` | Native runtime used by `Whisper.net` on Windows | MIT |
| `OpenAI Whisper` model family | model-dependent | Speech-to-text model weights and architecture lineage | MIT |
| `whisper.cpp` lineage | runtime-dependent | Native inference stack used underneath the .NET wrapper/runtime | MIT |

## Practical implications

- The packages currently referenced by Olmost are permissive-license components.
- Nothing in the current direct dependency list appears to require Olmost itself to be relicensed as open source.
- Nothing in the current direct dependency list appears to require a paid commercial runtime license.
- Even with permissive licenses, third-party attribution and notice retention are still recommended when you redistribute installers internally.

## Deployment recommendations

- Ship this `license.md` with the published app or installer.
- Keep the exact package versions used by the build in release notes or deployment records.
- If you redistribute Whisper model files inside the installer, keep the related license notice together with the installer payload.
- Re-check license terms whenever package versions change.

## Sources to review before production release

- `NAudio`: https://www.nuget.org/packages/NAudio/2.3.0
- `Whisper.net`: https://www.nuget.org/packages/Whisper.net
- `Whisper.net.Runtime`: https://www.nuget.org/packages/Whisper.net.Runtime/1.9.1-preview1
- OpenAI Whisper: https://github.com/openai/whisper
- whisper.cpp: https://github.com/ggerganov/whisper.cpp
