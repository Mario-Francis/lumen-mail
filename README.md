# lumen-mail

A small, standalone SMTP-relay API. It accepts a send request over HTTP (API-key
authenticated) and delivers it via SMTP. Built as one of the pluggable email
transports for [LumenCharge](https://github.com/Mario-Francis/lumen-charge) — used
when routing outbound mail through our own infrastructure is preferable to a
third-party provider (SES, direct SMTP), but it doesn't depend on LumenCharge and
can be used standalone.

## Requirements

- .NET 10 SDK

## Configuration

Set via `appsettings.json`, environment variables (`Smtp__Host`, `LumenMail__ApiKey`,
etc.), or user-secrets.

| Key | Description |
|---|---|
| `Smtp:Host` | SMTP server hostname |
| `Smtp:Port` | SMTP port (587 = STARTTLS, 465 = implicit TLS, default 587) |
| `Smtp:Username` / `Smtp:Password` | SMTP credentials |
| `Smtp:AuthenticateMail` | Set `false` for an unauthenticated relay (skips `Username`/`Password`) |
| `Smtp:FromAddress` / `Smtp:FromName` | Default From header, overridable per-request |
| `LumenMail:ApiKey` | Shared secret callers must present — see Authentication below |

The service **fails fast on startup** if `Smtp` or `LumenMail:ApiKey` is incomplete,
rather than accepting requests it can't deliver.

## Running

```sh
dotnet run
```

## Logging

Serilog writes to the console and to a rolling daily file at
`logs/lumen-mail-<date>.clef` (CLEF — one JSON object per event; open it with Seq,
`clef-tool`, or any JSON log viewer). The 14 most recent files are kept. Each HTTP
request is logged as a single summary line. Minimum log levels come from the `Serilog`
section of `appsettings.json`:

```json
"Serilog": {
  "MinimumLevel": {
    "Default": "Information",
    "Override": { "Microsoft.AspNetCore": "Warning" }
  }
}
```

## API

### Authentication

All endpoints except `/health` require:

```
Authorization: ApiKey <your-api-key>
```

### `POST /api/mail/send`

```json
{
  "messageId": "b3b1e2b0-1234-4a5b-9c1d-000000000000",
  "to": "someone@example.com",
  "subject": "Hello",
  "textBody": "Hello there",
  "htmlBody": "<p>Hello there</p>",
  "fromName": "Optional override",
  "fromAddress": "Optional override",
  "attachments": [
    { "fileName": "invoice.pdf", "contentType": "application/pdf", "contentBase64": "..." }
  ]
}
```

At least one of `textBody` / `htmlBody` is required. `attachments` is optional.

Response:

```json
{ "providerMessageId": "..." }
```

Failure modes: `401` (missing/invalid API key), `400` (missing required fields),
`502` (SMTP send failed).

### `GET /health`

Unauthenticated liveness check — `{ "status": "ok" }`.

## Deployment

This service is deployed independently of LumenCharge, in its own environment.
There is no Docker/CI wiring in this repo yet — build and deploy it however fits
your target environment (e.g. `dotnet publish`).
