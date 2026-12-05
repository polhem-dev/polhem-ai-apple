# Polhem.AI.Apple

[English](README.md) | **繁體中文**

[![Build CI](https://github.com/polhem-dev/polhem-ai-apple/actions/workflows/build-ci.yml/badge.svg)](https://github.com/polhem-dev/polhem-ai-apple/actions/workflows/build-ci.yml)

Apple 裝置端 Foundation Models（Apple Intelligence 背後的模型）的
[Microsoft.Extensions.AI](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai) `IChatClient` 實作。
模型在裝置上執行：不需要金鑰、不需要伺服器，也不會把任何資料送上網路。

Apple 只以 Swift API 提供這個模型，所以套件附帶一個小型原生橋接層
（[native/AppleIntelligenceBridge.swift](native/AppleIntelligenceBridge.swift)），再透過 P/Invoke 呼叫。
不需要 MAUI、不需要平台專屬的目標框架，也不需要本機伺服器：一般的 `net10.0` 應用程式（例如 Avalonia 桌面 app）就能使用。

套件目前是 0.x：次版號仍可能變更 API。

## 需求

- Apple Silicon 上的 macOS 26 或更新版本，並開啟 Apple Intelligence、模型已下載完成。
- 在其他環境中，套件仍可載入，並回報模型不可用。應用程式可以在所有平台參考它，只在能用的地方提供這個模型。

## 範例

```csharp
using Microsoft.Extensions.AI;
using Polhem.AI.Apple;

using var client = new AppleIntelligenceChatClient();
if (client.GetAvailability() != AppleIntelligenceAvailability.Available)
{
    return; // 改提供其他模型，或告訴使用者原因（未開啟、仍在下載…）。
}

await foreach (var update in client.GetStreamingResponseAsync(
    [new(ChatRole.System, "請用繁體中文回答。"), new(ChatRole.User, "什麼是 Markdown？")]))
{
    Console.Write(update.Text);
}
```

[samples/AppleIntelligenceConsole](samples/AppleIntelligenceConsole) 是一個在終端機裡對話的小程式，可以手動試用。

## 支援範圍

- 文字對話，串流或一次取得。每次請求都帶完整對話，與其他 `IChatClient` 實作相同。
- system 訊息與 `ChatOptions.Instructions` 作為模型的指示；支援 `Temperature` 與 `MaxOutputTokens`。
- 工具：`ChatOptions.Tools` 中的函式。模型呼叫工具時，回應以每個呼叫的 `FunctionCallContent` 結束，
  所以 `UseFunctionInvocation()` 會執行它們並把結果送回，與其他 client 相同。要求模型一定要呼叫
  （`ChatToolMode.RequireAny` 或指定函式）需要 macOS 27 以上。
- 結構化輸出：帶 schema 的 `ChatResponseFormatJson`，包括 `GetResponseAsync<T>`。JSON 在回應完成時一次送出。
- 取消，會讓模型停止生成。
- 失敗時擲出 `AppleIntelligenceException`，`Kind` 說明原因（超出 context、guardrail、不支援的語言…）。

工具參數與回應格式的 schema，模型只讀 JSON Schema 的一部分：物件、字串、數字、布林、陣列、字串 enum、巢狀物件與可為 null 的值。
多選一（`oneOf`、`allOf`、一個值有多種型別）與沒有型別的值會擲出 `NotSupportedException`；`pattern` 與 `minLength`
這類限制不會強制。每個屬性都以必填送出，因為選填屬性可能讓模型一直生成不停：模型會為每個屬性給值，所以參數的預設值不會用到，
可為 null 的值也不會是 null。以 `$ref` 參照型別的屬性維持原樣，自我參照的型別才能結束。

尚未支援：圖片與 iOS。這些會擲出 `NotSupportedException`，不會被默默忽略。

模型的 context 很小，`GetContextSize()` 以 token 數回報。請送選取範圍或摘要，而不是整份長文件。

## 與 Microsoft.Maui.Essentials.AI 的差別

微軟的 [Microsoft.Maui.Essentials.AI](https://learn.microsoft.com/dotnet/maui/ai/chat/apple) 也為這個模型提供
`IChatClient`，支援的功能更多，例如圖片。撰寫本文時，它的 Apple client 只出現在 iOS、Mac Catalyst
與 macOS 的目標框架（`net11.0-ios` 等），而且仍是預覽版。已經以這些目標框架建置的應用程式可以直接用它；本套件給一般的
`net10.0` 應用程式使用。

## 建置

在 macOS 上，使用 [native/build.sh](native/build.sh) 指定的 Xcode：

```bash
dotnet build Polhem.AI.Apple.slnx --configuration Release
dotnet test Polhem.AI.Apple.slnx --configuration Release --no-build
```

建置會自行編譯原生橋接層。在其他平台上程式庫仍可建置、測試也能執行，但無法打包。

## 授權

[MIT](LICENSE)
