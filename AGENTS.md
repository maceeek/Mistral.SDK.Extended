# AGENTS.md

## Scope

These instructions apply to the entire repository.

This project is `Mistral.SDK.Extended`, a community-maintained fork of
[`tghamm/Mistral.SDK`](https://github.com/tghamm/Mistral.SDK). It multi-targets
.NET 8 and .NET 10 and packages the library as version `3.0.3` unless a version
change is explicitly requested.

## Repository Layout

- `Mistral.SDK/` contains the SDK and its public API.
- `Mistral.SDK.Tests/` contains MSTest tests, including both deterministic unit
  tests and older tests that call the live Mistral API.
- `README.md` is also packed into the NuGet package.
- `Mistral.SDK.slnx` is the solution file used for builds.

## Build and Validation

Use the .NET CLI from the repository root:

```powershell
dotnet restore Mistral.SDK.slnx
dotnet build Mistral.SDK.slnx --no-restore
dotnet test Mistral.SDK.Tests\Mistral.SDK.Tests.csproj --no-restore
```

Some legacy tests require a real `MISTRAL_API_KEY` and network access. New tests
must not require either. Prefer a custom `HttpMessageHandler` with captured
requests and deterministic responses. When live tests cannot run, execute the
smallest relevant offline test filter and state the limitation clearly.

Before finishing a change, also run:

```powershell
git diff --check
```

Existing XML-documentation, nullable, and dependency-advisory warnings are not
necessarily caused by the current change. Do not introduce new warnings.

## Engineering Guidelines

- Keep both `net8.0` and `net10.0` building and passing tests. Code must compile
  on the lowest target; do not use APIs or language features unavailable on
  .NET 8 without a preprocessor gate.
- Preserve the public API unless a breaking change is explicitly required.
- Do not change package or assembly versions as a side effect of another task.
- Add XML documentation for every new public type and member.
- Use async APIs throughout, propagate `CancellationToken`, and dispose HTTP
  responses and content streams.
- Reuse `MistralClient.JsonSerializationOptions` for Mistral payloads. Preserve
  unknown provider fields when their round-trip behavior matters.
- Keep endpoint-specific transport logic in endpoint classes and mapping logic
  in the relevant adapter or converter.
- Prefer clear DTOs with explicit `JsonPropertyName` attributes over anonymous
  payload construction.

## `IChatClient` Behavior

- `MistralClient.AsIChatClient()` must return the existing `Completions`
  endpoint; it must not allocate an unrelated client or own disposal.
- `MistralClient.UseOcrEndpoint` affects only calls made through `IChatClient`.
  Direct completion endpoint calls must remain completion calls.
- OCR mode accepts exactly one `DataContent` or `UriContent`. Images are selected
  from their MIME type; other supported content is sent as a document.
- OCR pages are returned as assistant Markdown text, while the provider
  `OCRResponse` remains available through `RawRepresentation`.
- The OCR API is non-streaming. Its streaming `IChatClient` facade therefore
  emits one update after OCR processing completes.
- Preserve normal completion, multimodal, structured-output, tool-calling, and
  reasoning-response behavior when OCR mode is disabled.

## Tests and Documentation

- Add regression tests for both request serialization and response mapping.
- Cover public URLs (`UriContent`) and in-memory/base64 content (`DataContent`)
  when changing document or image support.
- Test cancellation and error behavior when the change affects those paths.
- Update `README.md` for user-facing APIs and examples.
- Update the NuGet description or tags when the package gains a significant
  capability, but keep the fork attribution intact.

## Repository Hygiene

- Preserve unrelated user changes in a dirty worktree.
- Do not commit `bin/`, `obj/`, generated packages, API keys, credentials, or
  local IDE state.
- Do not add network-dependent tests or secrets to source control.
