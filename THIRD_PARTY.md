# Dependency and distribution inventory

The DROIDLINK sources are Apache-2.0. No third-party NuGet, Gradle, npm or Maven library is referenced by the product. The desktop uses Windows fonts by family name. The mark and demo are original.

| Component | Role and terms | Distribution |
| --- | --- | --- |
| [.NET 10](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT) and [WPF](https://github.com/dotnet/wpf/blob/main/LICENSE.TXT) | MIT, with [runtime notices](https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT). The platform apphost is produced by the SDK. | Windows MSI and portable Windows ZIP include 10.0.16, the runtime pack licenses and notices under `licenses/`. The managed CLI ZIP uses your local runtime. See [MIT text](licenses/dotnet.txt). |
| [Android SDK](https://developer.android.com/studio/terms), Platform Tools, AAPT2, D8, zipalign, apksigner, emulator | Google SDK terms apply to downloaded packages. [AOSP adb](https://android.googlesource.com/platform/packages/modules/adb/) is primarily Apache-2.0. | No Google tools, SDK, platform image or device drivers bundled. Android APIs are platform-provided. |
| [Temurin 17](https://adoptium.net/temurin/releases/) | OpenJDK GPLv2 with Classpath Exception. | Build tool only. |
| [scrcpy](https://github.com/Genymobile/scrcpy) | Apache-2.0. Standalone upstream distributions have additional terms for SDL, libusb and FFmpeg. | Optional external process, no binaries bundled. |
| [WiX 3.14.1](https://github.com/wixtoolset/wix3/blob/master/LICENSE.TXT) | Microsoft Reciprocal License. See the [toolset's output exception](https://github.com/wixtoolset/wix3/blob/master/src/chm/documents/main/license.html.md). | Unmodified build tools, stock MSI UI, no custom action DLL. |
| [PowerShell](https://github.com/PowerShell/PowerShell/blob/master/LICENSE.txt), [Node.js](https://github.com/nodejs/node/blob/main/LICENSE) | MIT and linked notices. | Build and test tools only. |
| [Codex CLI](https://github.com/openai/codex), other MCP clients | Optional client programs, separate client and provider terms. | No credentials, models or clients bundled. |

Use official upstream releases. No Android or OpenAI affiliation is implied. Review the dependency graph and distribution payload on every release. This is a technical inventory, not legal advice.
