# Changelog

**English** | [繁體中文](CHANGELOG.zh-TW.md)

Notable changes to the Polhem.AI.Apple package, a few lines per version. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

- `AppleIntelligenceChatClient`, an `IChatClient` for Apple's on-device Foundation Models: text conversations, streamed
  or whole, with instructions, `Temperature`, `MaxOutputTokens` and cancellation. `GetAvailability()` says whether the
  model can be used and why not, and `GetContextSize()` gives the model's context in tokens. Failures are thrown as
  `AppleIntelligenceException`, whose `Kind` says what went wrong.
