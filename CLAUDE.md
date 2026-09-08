# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Overview

`lumen-mail` is a standalone SMTP-relay HTTP API: it accepts an API-key-authenticated
send request and delivers it over SMTP via MailKit. It is one of the pluggable email
transports for [LumenCharge](https://github.com/Mario-Francis/lumen-charge) but has no
dependency on it and runs standalone. Single ASP.NET Core project, `LumenMail.Api`,
targeting **.NET 10**.

## Commands

```sh
dotnet run                      # run locally (reads appsettings.json + env + user-secrets)
dotnet build                    # build
dotnet publish -c Release -o publish   # produce deployable output (publish/ is git-ignored)
dotnet user-secrets set "Smtp:Host" "smtp.example.com"   # local secrets without touching appsettings.json
```

There is **no test project** and no Docker/CI wiring in this repo.

## Configuration & fail-fast

All settings bind from the `Smtp` and `LumenMail` config sections (`appsettings.json`,
env vars like `Smtp__Host` / `LumenMail__ApiKey`, or user-secrets). `appsettings.json`
ships with empty strings as placeholders — real values come from env/secrets.

`Program.cs` re-binds both sections at startup and **throws `InvalidOperationException`
before the app starts** if SMTP settings are incomplete (`SmtpSettings.IsConfigured`)
or `LumenMail:ApiKey` is blank. When changing what "configured" means, update
`SmtpSettings.IsConfigured` — the runtime code in `SmtpMailSender` uses `!` null-forgiving
operators that rely on that invariant (`Host!`, `Username!`, `Password!`, `FromAddress!`).

## Architecture

- **`Program.cs`** — minimal-API host, wrapped in a Serilog `try/catch/finally`
  (bootstrap logger → `AddSerilog` → `Log.CloseAndFlush`). A startup exception is
  logged as `Fatal` and **re-thrown**, so fail-fast still exits non-zero. Defines the
  two endpoints inline, does request validation, and owns authentication via the local
  `IsAuthorized` function:
  `Authorization: ApiKey <key>`, compared with `CryptographicOperations.FixedTimeEquals`
  (constant-time; length-checked first). `/health` is unauthenticated; `POST /api/mail/send`
  requires the key. A send exception is logged and returned as `502`.
- **`Services/SmtpMailSender.cs`** (`IMailSender`, registered singleton) — builds the
  MIME message with `BodyBuilder` (text + HTML become multipart/alternative; attachments
  decoded from base64 and appended), then connects/authenticates/sends with a fresh
  MailKit `SmtpClient` per call. TLS mode is chosen from the port: `465` → `SslOnConnect`,
  `587` → `StartTls`, else `Auto`. In the **Development** environment only, the TLS
  certificate revocation check is disabled (`CheckCertificateRevocation = false`, logged
  as a warning) because .NET on macOS can't complete the OCSP/CRL lookup; Production keeps
  full validation. Per-request `FromName`/`FromAddress` override the configured defaults.
- **`Contracts/`** — request/response records. `SendMailRequest.MessageId` is a caller-supplied
  `Guid` used for log correlation and the generated `Message-Id` header
  (`{guid:N}@lumen-mail.local`).
- **`Settings/`** — `SmtpSettings` (the relay it sends through) and `LumenMailSettings`
  (the service's own API key). Each exposes a `const string SectionName`.

## Logging

Serilog, configured in `Program.cs`. Sinks: console (human-readable) and a rolling
daily file at `logs/lumen-mail-<date>.clef` in CLEF (Compact Log Event Format — one
JSON object per line; view with Seq, `clef-tool`, or any JSON log reader), keeping 14
files. `UseSerilogRequestLogging` emits one summary line per HTTP request. Minimum
levels come from the `Serilog` section in `appsettings.json` (`MinimumLevel:Default` /
`MinimumLevel:Override`) — there is no `Logging` section anymore. `logs/` is git-ignored.

## Consistency with LumenCharge

The "mirrors the main LumenCharge backends" comments mark behavior kept deliberately
consistent with LumenCharge's own `SmtpEmailService` / email-delivery settings — keep
them aligned when changing TLS handling or the config-validation approach.
