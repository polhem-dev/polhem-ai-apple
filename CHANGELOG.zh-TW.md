# 變更紀錄

[English](CHANGELOG.md) | **繁體中文**

Polhem.AI.Apple 套件的重要變更，每個版本幾行。每個版本都連到
[`docs/zh-TW/changelogs/`](docs/zh-TW/changelogs/) 底下的版本說明，完整描述每項變更。格式依循 [Keep a Changelog](https://keepachangelog.com/zh-TW/1.1.0/)，
版號依循[語意化版本](https://semver.org/lang/zh-TW/)。

## [Unreleased]

## [0.2.0] - 2026-12-05

明細：[docs/zh-TW/changelogs/0.2.0.md](docs/zh-TW/changelogs/0.2.0.md)

- 工具：模型可以呼叫 `ChatOptions.Tools` 中的函式，由 `UseFunctionInvocation()` 執行，與其他 client 相同。
  要求模型一定要呼叫需要 macOS 27 以上。
- 結構化輸出：帶 schema 的 `ChatResponseFormatJson`，包括 `GetResponseAsync<T>`。

## [0.1.0] - 2026-12-05

明細：[docs/zh-TW/changelogs/0.1.0.md](docs/zh-TW/changelogs/0.1.0.md)

- 第一版。`AppleIntelligenceChatClient`：Apple 裝置端 Foundation Models 的 `IChatClient`。支援文字對話（串流或一次取得）、
  指示、`Temperature`、`MaxOutputTokens` 與取消。`GetAvailability()` 回報模型能否使用、不能用的原因，
  `GetContextSize()` 以 token 數回報模型的 context。失敗時擲出 `AppleIntelligenceException`，`Kind` 說明原因。
