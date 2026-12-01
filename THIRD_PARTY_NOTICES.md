# Third-party notices

## DeepSeek brand artwork

The whale artwork in `deepseek.svg` and `deepseek.ico` is derived from the official DeepSeek logo:

- Source: https://github.com/deepseek-ai/DeepSeek-LLM/blob/main/images/logo.svg
- Brand-use guidance: https://github.com/deepseek-ai/awesome-deepseek-integration/blob/main/docs/_logo%20svg/guidelines.md

The original whale geometry and blue color are retained. The ICO contains rasterized sizes for Windows. The artwork and DeepSeek trademarks remain the property of their respective owners; this project does not grant a trademark license or imply endorsement. The launcher is a community convenience tool, not an official DeepSeek release.

## DeepSeek Harness runtime

DeepSeek Harness is a separate project: https://github.com/deepseek-ai/deepseek-harness . This repository does not redistribute a user's DSH profile, account, API keys, MCP configuration, runtime cache or the DSH npm dependency tree. Install the runtime separately. Refer to its upstream license and notices.

## Windows and Linux platform dependencies

The Windows application uses the installed Microsoft .NET Framework and Windows Forms. Linux service helpers require Bash, Node.js and (for service mode) a working systemd user manager. These platform dependencies are not bundled.
