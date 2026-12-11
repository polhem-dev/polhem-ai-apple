# 變更紀錄

[English](CHANGELOG.md) | **繁體中文**

Polhem.AI.Apple 套件的重要變更，每個版本幾行。每個版本都連到
[`docs/zh-TW/changelogs/`](docs/zh-TW/changelogs/) 底下的版本說明，完整描述每項變更。格式依循 [Keep a Changelog](https://keepachangelog.com/zh-TW/1.1.0/)，
版號依循[語意化版本](https://semver.org/lang/zh-TW/)。

## [Unreleased]

## [0.5.0] - 2026-12-11

明細：[docs/zh-TW/changelogs/0.5.0.md](docs/zh-TW/changelogs/0.5.0.md)

- iOS 與 iPadOS：套件現在附帶裝置與模擬器用的原生橋接層 framework，以 `net10.0-ios` 為目標的 App 可在 iOS 26 以上使用
  模型。在 iOS 上，要求呼叫工具與圖片需要 iOS 27，和 Mac 上需要 macOS 27 一樣（#21）。

## [0.4.1] - 2026-12-08

明細：[docs/zh-TW/changelogs/0.4.1.md](docs/zh-TW/changelogs/0.4.1.md)

- 串流的回應在最後一段送出後被模型修改時，現在以新種類 `AppleIntelligenceErrorKind.StreamRevised` 的
  `AppleIntelligenceException` 結束；先前會以已送出的文字正常完成，而那與模型的回應不同。這種情形下 `GetResponseAsync`
  回傳最終的回應（#18）。
- 串流遇到與前一個字元結合的片段（例如組合重音符號、emoji 序列的下一部分）時，不再停止送出文字。

## [0.4.0] - 2026-12-07

明細：[docs/zh-TW/changelogs/0.4.0.md](docs/zh-TW/changelogs/0.4.0.md)

- 使用者訊息中的圖片：`image/*` 的 `DataContent` 會以圖片交給模型，需要 macOS 27 以上。
  `AppleIntelligenceChatClient.SupportsImages()` 回報模型能否讀圖；不能時，帶圖片的請求擲出 `NotSupportedException`。
  使用者訊息現在可以只有圖片。
- 使用者訊息中的文字檔（`text/*`、`application/json`）以 UTF-8 讀取，包在 `file` 元素中以文字送出。其他檔案與以網址提供的內容
  （`UriContent`）擲出 `NotSupportedException`；先前檔案會被默默略過。
- 重寫 nuget.org 頁面與 repo 的 README：特色、需求、可用性檢查、相依性注入、錯誤處理、功能支援表、部署，以及與
  Microsoft.Maui.Essentials.AI 的比較。套件 README 不再誤寫為不支援工具與結構化輸出。

## [0.3.3] - 2026-12-06

明細：[docs/zh-TW/changelogs/0.3.3.md](docs/zh-TW/changelogs/0.3.3.md)

- 帶工具的請求超出模型的 context 時，與不帶工具時一樣以 `AppleIntelligenceErrorKind.ContextSizeExceeded` 失敗。
  在 macOS 27.2 上，框架以一個未公開型別的錯誤回報這種情況，client 原本回報成 `Failed`。需要能計算 token 數的 macOS 26.4 以上。

## [0.3.2] - 2026-12-06

明細：[docs/zh-TW/changelogs/0.3.2.md](docs/zh-TW/changelogs/0.3.2.md)

- 回應結束時若已記下工具呼叫，不論它是怎麼結束的，都會回報這些呼叫。回應能停在工具呼叫，靠的是框架在工具擲出錯誤時結束回應，
  但框架並沒有保證這一點；萬一它改成讓模型繼續生成，這些呼叫原本會被默默丟掉。

## [0.3.1] - 2026-12-05

明細：[docs/zh-TW/changelogs/0.3.1.md](docs/zh-TW/changelogs/0.3.1.md)

- `GetStreamingResponseAsync` 在呼叫當下就讀取對話與選項，遇到無法送出的（包括 null 的對話）就在那時擲出例外，
  而不是等到第一次讀取更新時。`GetResponseAsync` 仍回傳失敗的 task。
- README：安裝、工具與結構化輸出的範例、發佈，以及如何用好小模型。

## [0.3.0] - 2026-12-05

明細：[docs/zh-TW/changelogs/0.3.0.md](docs/zh-TW/changelogs/0.3.0.md)

- schema 的每個屬性都以必填送出。屬性都是選填的物件陣列會讓模型一直生成不停，直到 macOS 以記憶體壓力拒絕所有模型請求。
- **行為變更**：模型會為每個屬性給值，所以參數的預設值不會用到，可為 null 的值也不會是 null。以 `$ref` 參照型別的屬性維持
  schema 原本的設定。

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
