# Polhem.AI.Apple

[English](README.md) | **繁體中文**

[![Build CI](https://github.com/polhem-dev/polhem-ai-apple/actions/workflows/build-ci.yml/badge.svg)](https://github.com/polhem-dev/polhem-ai-apple/actions/workflows/build-ci.yml)
[![Quality Gate Status](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=alert_status)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![Bugs](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=bugs)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![Vulnerabilities](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=vulnerabilities)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![Code Smells](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=code_smells)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![Coverage](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=coverage)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![NuGet](https://img.shields.io/nuget/v/Polhem.AI.Apple.svg)](https://www.nuget.org/packages/Polhem.AI.Apple)

Apple 裝置端 Foundation Models（Apple Intelligence 背後的模型）的
[Microsoft.Extensions.AI](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai) `IChatClient` 實作。
模型在裝置上執行：不需要金鑰、不需要伺服器，也不會把任何資料送上網路。

Apple 只以 Swift API 提供這個模型，所以套件附帶一個小型原生橋接層
（[native/AppleIntelligenceBridge.swift](native/AppleIntelligenceBridge.swift)），再透過 P/Invoke 呼叫。
不需要 MAUI、不需要平台專屬的目標框架，也不需要本機伺服器：一般的 `net10.0` 應用程式（例如 Avalonia 桌面 app）就能使用。

套件目前是 0.x：次版號仍可能變更 API。

## 安裝

```bash
dotnet add package Polhem.AI.Apple
```

## 需求

- .NET 10。
- Apple Silicon 上的 macOS 26 或更新版本，並開啟 Apple Intelligence、模型已下載完成。
- 在其他環境中，套件仍可載入，並回報模型不可用。應用程式可以在所有平台參考它，只在能用的地方提供這個模型。

## 範例

串流的對話：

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

工具，由 `UseFunctionInvocation()` 執行，與其他 client 相同：

```csharp
using var apple = new AppleIntelligenceChatClient();
using var client = apple.AsBuilder().UseFunctionInvocation().Build();

var weather = AIFunctionFactory.Create(
    (string city) => $"Sunny and 31°C in {city}.", "get_weather", "Gets the current weather for a city.");
var response = await client.GetResponseAsync(
    "台北現在天氣如何？", new ChatOptions { Tools = [weather] });
Console.WriteLine(response.Text);
```

結構化輸出，直接取得型別：

```csharp
var review = await client.GetResponseAsync<Review>("用一句話評論小說《沙丘》，並給 1 到 5 分。");
Console.WriteLine($"{review.Result.Score}: {review.Result.Summary}");

record Review(string Summary, int Score);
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

工具參數與回應格式都是 JSON Schema，模型只讀其中一部分：

- **支援**：物件、字串、數字、布林、陣列、字串 enum、巢狀物件與參照定義。可為 null 的型別以它的非 null 型別送出。
- **擲出 `NotSupportedException`**：多選一（`oneOf`、`allOf`、一個值有多種型別）與沒有型別的值。`pattern` 與 `minLength`
  這類限制不會強制。
- **每個屬性都以必填送出**，因為選填屬性可能讓模型一直生成不停。模型會為每個屬性給值，所以參數的預設值不會用到，可為 null
  的值也不會是 null；需要「可以不給」的值時，改為接受空值。以 `$ref` 參照型別的屬性維持 schema 原本的設定，自我參照的型別才能結束。

尚未支援：圖片與 iOS。這些會擲出 `NotSupportedException`，不會被默默忽略。

## 用好小模型

模型很小，context 也小：`GetContextSize()` 以 token 數回報。

- 送選取範圍或摘要，而不是整份長文件。放不下的請求會以 `AppleIntelligenceErrorKind.ContextSizeExceeded` 失敗。
- 工具要少，名稱與說明要清楚。模型有時該呼叫工具時，卻直接用文字回答。
- 讓使用者確認模型做了什麼，不要直接相信它的回覆，例如修改只是提出，它卻說已經接受。
- 適合短小的工作：摘要、針對文字的提問、小範圍修改、擷取幾個欄位。

## 發佈

套件的原生橋接層 `libPolhemAppleIntelligence.dylib` 是 `osx-arm64` 版。單一檔案發佈（`PublishSingleFile`）不會把它包進執行檔，
而是另一個檔案，必須和執行檔放在一起，例如 `.app` 的 `Contents/MacOS` 資料夾。少了它，請求會擲出
`AppleIntelligenceException`，說明無法載入原生橋接層。要把它包進執行檔，發佈時加上 `-p:IncludeNativeLibrariesForSelfExtract=true`。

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
