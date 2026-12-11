# Polhem.AI.Apple

[English](README.md) | **繁體中文**

[![NuGet](https://img.shields.io/nuget/v/Polhem.AI.Apple.svg)](https://www.nuget.org/packages/Polhem.AI.Apple)
[![Build CI](https://github.com/polhem-dev/polhem-ai-apple/actions/workflows/build-ci.yml/badge.svg)](https://github.com/polhem-dev/polhem-ai-apple/actions/workflows/build-ci.yml)
[![Quality Gate Status](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=alert_status)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![Bugs](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=bugs)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![Vulnerabilities](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=vulnerabilities)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![Code Smells](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=code_smells)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)
[![Coverage](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-ai-apple&metric=coverage)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-ai-apple)

透過標準的 [Microsoft.Extensions.AI](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai) `IChatClient`
抽象，在任何 .NET 應用程式中使用 Apple 裝置端 Foundation Models（Apple Intelligence 背後的模型）。

- **隱私且免費執行。** 模型在使用者的 Mac、iPhone 或 iPad 上執行，不需要 API 金鑰、帳號或伺服器，也沒有按 token 計費，對話內容不會離開裝置。
- **標準的 `IChatClient`。** 串流、工具呼叫、結構化輸出與 `ChatClientBuilder` 管線的用法和其他供應商相同，
  要在這個模型與雲端模型之間切換，只差在建立哪個 client。
- **不需要平台專屬的目標框架。** 一般的 `net10.0` 應用程式（例如 Avalonia 或主控台程式）就能使用，以 `net10.0-ios` 為目標的
  iOS App（例如 iPhone、iPad 上的 Avalonia App）也能用。不需要 MAUI，也不需要本機伺服器。
- **可在任何平台參考。** 在其他平台上套件仍可載入，並回報模型不可用；跨平台應用程式只需一份建置，在能執行的地方才提供這個模型。
- **相容於 Trimming 與 Native AOT。**

Apple 只以 Swift API 提供這個模型，所以套件附帶一個小型原生橋接層
（[native/AppleIntelligenceBridge.swift](native/AppleIntelligenceBridge.swift)），再透過 P/Invoke 呼叫。

## 目錄

- [需求](#需求)
- [安裝](#安裝)
- [快速開始](#快速開始)
- [使用方式](#使用方式)
- [功能支援](#功能支援)
- [用好小模型](#用好小模型)
- [部署](#部署)
- [與 Microsoft.Maui.Essentials.AI 的比較](#與-microsoftmauiessentialsai-的比較)
- [版本](#版本)
- [從原始碼建置](#從原始碼建置)
- [授權](#授權)

## 需求

| | |
|---|---|
| .NET | .NET 10 以上 |
| 執行模型 | Apple Silicon 上的 macOS 26 以上，或支援 Apple Intelligence 的 iPhone、iPad 上的 iOS 26 以上；已在「設定」開啟 Apple Intelligence，且模型已下載完成 |
| 工具模式 `RequireAny` 或指定函式 | macOS 27 或 iOS 27 以上 |
| 其他平台（含 Mac Catalyst） | 套件可載入；`GetAvailability()` 回報模型無法使用的原因，請求則擲出 `AppleIntelligenceException` |

## 安裝

```bash
dotnet add package Polhem.AI.Apple
```

## 快速開始

```csharp
using Microsoft.Extensions.AI;
using Polhem.AI.Apple;

using var client = new AppleIntelligenceChatClient();
if (client.GetAvailability() != AppleIntelligenceAvailability.Available)
{
    Console.WriteLine("這台裝置無法使用 Apple Intelligence。");
    return;
}

await foreach (var update in client.GetStreamingResponseAsync(
    [new(ChatRole.System, "請用繁體中文簡短回答。"), new(ChatRole.User, "什麼是 Markdown？")]))
{
    Console.Write(update.Text);
}
```

[samples/AppleIntelligenceConsole](samples/AppleIntelligenceConsole) 是一個在終端機裡對話的小程式，可以手動試用模型。

## 使用方式

### 檢查可用性

模型能不能用取決於裝置與使用者的設定，而且在應用程式執行期間可能改變：模型可能剛下載完成，使用者也可能剛開啟 Apple Intelligence。
請在要提供模型時呼叫 `GetAvailability()`，不要快取結果；模型無法使用時，告訴使用者該怎麼做：

```csharp
string? reason = client.GetAvailability() switch
{
    AppleIntelligenceAvailability.Available => null,
    AppleIntelligenceAvailability.AppleIntelligenceNotEnabled => "請在「系統設定」開啟 Apple Intelligence。",
    AppleIntelligenceAvailability.ModelNotReady => "模型仍在下載中，請稍後再試。",
    _ => "這台裝置無法執行 Apple Intelligence。",
};
```

### 工具呼叫

`ChatOptions.Tools` 中的函式會提供給模型。模型呼叫工具時，回應以每個呼叫的 `FunctionCallContent` 結束，
`UseFunctionInvocation()` 會執行它們並把結果送回，與其他 client 相同：

```csharp
using var client = new AppleIntelligenceChatClient()
    .AsBuilder()
    .UseFunctionInvocation()
    .Build();

var getWeather = AIFunctionFactory.Create(
    (string city) => $"Sunny and 31°C in {city}.", "get_weather", "Gets the current weather for a city.");

var response = await client.GetResponseAsync(
    "台北現在天氣如何？", new ChatOptions { Tools = [getWeather] });
Console.WriteLine(response.Text);
```

### 結構化輸出

`GetResponseAsync<T>` 要求模型回傳符合 `T` 的 schema 的 JSON，並反序列化成 `T`：

```csharp
var review = await client.GetResponseAsync<BookReview>("用一句話評論小說《沙丘》，並給 1 到 5 分。");
Console.WriteLine($"{review.Result.Score}: {review.Result.Summary}");

record BookReview(string Summary, int Score);
```

JSON 在回應完成時一次送出，串流時也一樣。模型只讀 JSON Schema 的一部分，見 [JSON Schema 支援](#json-schema-支援)。

### 圖片與文字檔

使用者訊息可以用 `DataContent` 夾帶檔案。圖片會以圖片交給模型，需要 macOS 27 或 iOS 27 以上；模型看不到圖片時，帶圖片的請求會擲出
`NotSupportedException`，所以提供附件前先問 `SupportsImages()`：

```csharp
if (client.SupportsImages())
{
    var photo = new DataContent(File.ReadAllBytes("receipt.jpg"), "image/jpeg");
    var response = await client.GetResponseAsync(
        [new(ChatRole.User, [new TextContent("這張收據的總金額是多少？"), photo])]);
    Console.WriteLine(response.Text);
}
```

模型會自行縮小圖片，一張最多約佔 150 個 token 的 context。文字檔（`text/*` 與 `application/json`）以 UTF-8 讀取後以文字送出，
各自包在 `<file name="…">` 元素裡；macOS 26 與 iOS 26 也能用，但會整份計入不大的 context。模型不讀其他檔案，例如 PDF。

### 相依性注入

與其他 `IChatClient` 一樣註冊。`AddChatClient` 來自
[Microsoft.Extensions.AI](https://www.nuget.org/packages/Microsoft.Extensions.AI) 套件：

```csharp
builder.Services
    .AddChatClient(new AppleIntelligenceChatClient())
    .UseFunctionInvocation();
```

要在無法使用 Apple Intelligence 的地方改用其他模型，在應用程式啟動時選擇 client：

```csharp
var apple = new AppleIntelligenceChatClient();
IChatClient client = apple.GetAvailability() == AppleIntelligenceAvailability.Available
    ? apple
    : CreateCloudClient(); // 任何其他 IChatClient
```

### 錯誤處理

請求失敗時擲出 `AppleIntelligenceException`，`Kind` 說明原因，應用程式可以據此給使用者有用的訊息：

```csharp
try
{
    var response = await client.GetResponseAsync(messages);
}
catch (AppleIntelligenceException ex) when (ex.Kind == AppleIntelligenceErrorKind.ContextSizeExceeded)
{
    // 少送一點：送選取範圍或摘要，而不是整份文件。
}
catch (AppleIntelligenceException ex) when (ex.Kind == AppleIntelligenceErrorKind.GuardrailViolation)
{
    // 系統的安全防護擋下了提示或回應。
}
```

所有種類見 `AppleIntelligenceErrorKind`。取消 token 會讓模型停止生成，並擲出 `OperationCanceledException`。

串流時，模型可能修改已經送出的文字。串流送出的文字收不回來，所以回應以這種情形結束時，`GetStreamingResponseAsync`
會在最後一個 update 之後以 `AppleIntelligenceErrorKind.StreamRevised` 擲出例外，而不是以不等於模型回應的文字正常完成。
這種情形下 `GetResponseAsync` 會回傳最終的回應。

## 功能支援

| 功能 | 支援 |
|------|------|
| 文字對話，串流或一次取得 | ✅ 每次請求都帶完整對話，與其他 `IChatClient` 實作相同 |
| system 訊息與 `ChatOptions.Instructions` | ✅ 作為模型的指示 |
| `Temperature`、`MaxOutputTokens` | ✅ |
| 工具（`ChatOptions.Tools` 中的 `AIFunction`） | ✅ `ChatToolMode.RequireAny` 或指定函式需要 macOS 27 或 iOS 27 以上 |
| 結構化輸出（帶 schema 的 `ChatResponseFormatJson`、`GetResponseAsync<T>`） | ✅ JSON Schema 的子集 |
| 取消 | ✅ 讓模型停止生成 |
| 以 `GetService` 取得 `ChatClientMetadata` | ✅ 供應商 `apple`，模型 `apple-on-device` |
| 使用者訊息中的圖片（`image/*` 的 `DataContent`） | ✅ macOS 27 或 iOS 27 以上；先問 `SupportsImages()` |
| 使用者訊息中的文字檔（`text/*`、`application/json`） | ✅ 以文字送出 |
| 其他檔案（PDF…）與以網址提供的內容（`UriContent`） | ❌ 擲出 `NotSupportedException` |
| 不帶 schema 的 JSON 輸出、函式以外的工具 | ❌ 擲出 `NotSupportedException` |
| iOS 與 iPadOS | ✅ 用於以 `net10.0-ios` 為目標的 App |

client 無法送給模型的內容會擲出 `NotSupportedException`，不會被默默丟掉。例外是 assistant 與工具訊息中的檔案，會被略過。

### JSON Schema 支援

工具參數與回應格式都是 JSON Schema，模型只讀其中一部分：

- **支援：** 物件、字串、數字、布林、陣列、字串 enum、巢狀物件與參照定義。可為 null 的型別以它的非 null 型別送出。
- **不支援**，擲出 `NotSupportedException`：多選一（`oneOf`、`allOf`、一個值有多種型別）與沒有型別的值。
- **忽略：** `pattern` 與 `minLength` 這類限制，模型不受它們約束。
- **每個屬性都以必填送出，** 因為選填屬性可能讓模型一直生成不停。模型會為每個屬性給值，所以參數的預設值不會用到，
  可為 null 的值也不會是 null；需要「可以不給」的值時，改為接受空值。以 `$ref` 參照型別的屬性維持 schema 原本的設定，
  自我參照的型別才能結束。

## 用好小模型

裝置端模型很小，context 也小，對話與回應共用同一個 context。`GetContextSize()` 以 token 數回報它的大小。

- **少送一點。** 送選取範圍或摘要，而不是整份長文件。放不下的請求會以 `AppleIntelligenceErrorKind.ContextSizeExceeded` 失敗。
- **工具要少，** 名稱與說明要清楚。模型有時該呼叫工具時，卻直接用文字回答。
- **讓使用者確認，不要直接相信。** 讓使用者檢查模型實際做了什麼，而不是依賴它的說法：例如修改只是提出，它卻可能說已經接受。
- **挑適合的工作：** 摘要、針對文字的提問、短篇改寫、擷取幾個欄位。

## 部署

原生橋接層 `libPolhemAppleIntelligence.dylib` 放在套件的 `runtimes/osx-arm64/native` 下，應用程式執行時由 .NET 找到它，
發佈時也會一併複製。

單一檔案發佈（`PublishSingleFile`）會把它留成獨立的檔案，必須和執行檔放在一起，例如 `.app` 的 `Contents/MacOS` 資料夾。
少了它，`GetAvailability()` 回報 `UnsupportedPlatform`，請求則以 `AppleIntelligenceErrorKind.Unavailable` 失敗。
要把它包進執行檔，發佈時加上 `-p:IncludeNativeLibrariesForSelfExtract=true`。

在 iOS 上，橋接層是 framework（`libPolhemAppleIntelligence.framework`），套件把裝置用的放在 `runtimes/ios/native`、
模擬器用的放在 `runtimes/iossimulator/native`。.NET iOS SDK 會把它放進 App 的 `Frameworks` 資料夾並隨 App 一起簽署，
所以參考套件的 App 不需要額外設定。

## 與 Microsoft.Maui.Essentials.AI 的比較

微軟的 [Microsoft.Maui.Essentials.AI](https://learn.microsoft.com/dotnet/maui/ai/chat/apple) 也為這個模型提供
`IChatClient`。撰寫本文時，它的 Apple client 只出現在 iOS、Mac Catalyst 與 macOS 的目標框架
（`net11.0-ios` 等），而且仍是預覽版。

| | Polhem.AI.Apple | Microsoft.Maui.Essentials.AI |
|---|---|---|
| 目標框架 | `net10.0`，以 `net10.0-ios` 為目標的 iOS App 也能參考 | 平台目標框架（`net11.0-ios`、`net11.0-macos`…） |
| 可用於 Avalonia、主控台等非 MAUI 應用程式 | ✅ | 僅限以這些目標框架建置的應用程式 |
| 圖片 | ✅ macOS 27 或 iOS 27 以上 | ✅ |
| iOS | ✅ | ✅ |
| Mac Catalyst | ❌ | ✅ |

已經以這些目標框架建置的應用程式可以直接用微軟的套件；本套件給一般的 `net10.0` 應用程式，以及不使用 MAUI 的 .NET 10 iOS App 使用。

## 版本

套件依循[語意化版本](https://semver.org/lang/zh-TW/)。目前是 0.x，次版號仍可能變更 API；[CHANGELOG](CHANGELOG.zh-TW.md) 會註明。

## 從原始碼建置

在 macOS 上，使用 [native/build.sh](native/build.sh) 指定的 Xcode：

```bash
dotnet build Polhem.AI.Apple.slnx --configuration Release
dotnet test Polhem.AI.Apple.slnx --configuration Release --no-build
```

建置會自行編譯原生橋接層：macOS 的程式庫，以及裝置與模擬器用的 iOS framework，所以 Xcode 也需要裝好 iOS SDK。在其他平台上程式庫仍可建置、測試也能執行，但無法打包。

歡迎提出 issue 與 pull request，請參考 polhem-dev 的[貢獻指南](https://github.com/polhem-dev/.github/blob/main/CONTRIBUTING.md)。

## 授權

[MIT](LICENSE)
