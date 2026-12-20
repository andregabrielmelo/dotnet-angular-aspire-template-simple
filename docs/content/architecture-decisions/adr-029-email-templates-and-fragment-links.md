---
title: "ADR 029: Email templates in Liquid, with codes in the link fragment"
weight: 290
---

# ADR 029: Email templates in Liquid, with codes in the link fragment

## Status
Accepted (2026-12-20). Amends [ADR 013]({{< relref "adr-013-user-management-aspnetcore-identity" >}}): the account emails no longer go through Identity's `IEmailSender<TUser>`, and their codes move from the query string to the fragment.

## Context
The account emails were plain-text strings in C# (`AccountEmailSender`), with the confirmation and reset codes in the link's query string. Three problems:

- **Wording lived in code.** Changing a sentence meant changing a class, and an HTML version would have meant concatenating markup by hand, where one forgotten encoding lets user input (a name) write markup into the email.
- **Codes in the query string leak.** The browser sends the query string to the server that serves the page: it lands in access logs, in proxies and CDNs, and in the `Referer` of any request the page makes. A reset code there is a password reset for whoever reads the log.
- **No login for SMTP.** The sender connected without credentials, so a real provider (Resend, SES, Postmark) needed code changes first.

## Decision
- **An email is data.** A record implementing Core's `IEmail` (`string To`) carries names, ids and codes, never links or wording (`EmailConfirmationEmail`, `PasswordResetEmail`). `IEmailSender.SendAsync<TEmail>(email, cancellationToken)` sends one; `SendAsync(to, from, subject, textBody, htmlBody)` sends a message given whole, for the rare one without a template.
- **Its wording is Liquid.** Each email is a folder `Infrastructure/Email/Templates/<Name>/`: its `IEmailTemplate<TEmail>` (the folder's name and the values the files read besides the record, such as its link) and `Subject.liquid`, `Text.liquid` and `Html.liquid`, embedded in the assembly. `Shared/` holds the layout (tables and inline styles, which email clients render) and the `Button` and `Footer` partials. [Fluid](https://github.com/sebastienros/fluid) renders them (`LiquidEmailRenderer`), with strict variables and filters, so a misspelled name fails the send instead of leaving a blank.
- **Encoding is the renderer's, never a template's.** The HTML is rendered with an HTML encoder (every value encoded, accented letters kept readable), the subject and text without one, and the body enters the layout already rendered. No template uses `raw`, and a test checks that.
- **Codes and tokens go in the fragment.** `WebAppSettings.LinkWithFragment` builds `/auth/confirm-email#userId=…&code=…` and `/auth/reset-password#email=…&code=…`. Browsers never send the fragment, so the code stays out of every log, proxy and `Referer`. The pages read it once with `takeFragmentParams` (`frontend/src/app/core/router`), which also clears it from the address bar and history.
- **SMTP logs in only over TLS.** `Mailserver:Username` and `Password` (both or neither) turn on a login, and startup validation then requires `Mailserver:Security` to be `SslOnConnect` or `StartTls`, never `Auto`, `None` or `StartTlsWhenAvailable`, which fall back to plain text when a server (or anyone in between) offers no STARTTLS.
- **Every email is sent with both bodies** (`multipart/alternative`), and the sender logs only the email's kind, never its address, subject, link or code.

## Consequences
- A new email is a record, a template class, three Liquid files and one registration line in `InfrastructureServiceExtensions`. `LiquidEmailRendererRender` fails if an `IEmail` has no registered template or a Liquid file doesn't parse.
- Tests read the real emails: `FakeEmailSender` (functional) and `RecordingEmailSender` (integration) render templated emails with the real renderer and record them instead of sending. `MimeKitEmailSenderSend` delivers to a real Mailpit (Testcontainers), including the refusal to send a password where the server offers no TLS.
- Links copied from an old email (with the code in the query string) no longer work; they expire within a day anyway.
- The template has no provider-hosted templates and no localization: one language, in files next to the code. A project that needs either adds it behind `IEmailTemplate<TEmail>`.

## Alternatives considered
- **Razor views** (Razor's `HtmlRenderer`): typed, but they need a Razor component per email and the ASP.NET Core rendering stack, and a C# change for every sentence.
- **Provider-hosted templates** (Resend, SendGrid): the wording leaves the repository, tests can't read it, and the app is tied to one provider.
- **Keeping codes in the query string with `Referrer-Policy: no-referrer`:** it covers `Referer` only, not access logs or proxies.
