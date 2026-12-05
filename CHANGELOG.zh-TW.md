# 變更紀錄

[English](CHANGELOG.md) | **繁體中文**

Polhem.AI.Apple 套件的重要變更，每個版本幾行。格式依循 [Keep a Changelog](https://keepachangelog.com/zh-TW/1.1.0/)，
版號依循[語意化版本](https://semver.org/lang/zh-TW/)。

## [Unreleased]

- `AppleIntelligenceChatClient`：Apple 裝置端 Foundation Models 的 `IChatClient`。支援文字對話（串流或一次取得）、
  指示、`Temperature`、`MaxOutputTokens` 與取消。`GetAvailability()` 回報模型能否使用、不能用的原因，
  `GetContextSize()` 以 token 數回報模型的 context。失敗時擲出 `AppleIntelligenceException`，`Kind` 說明原因。
