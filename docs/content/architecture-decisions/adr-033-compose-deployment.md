---
title: "ADR 033: Production is an Aspire-published Docker Compose file behind a YARP gateway"
weight: 330
---

# ADR 033: Production is an Aspire-published Docker Compose file behind a YARP gateway

## Status
Accepted. Decided on 2026-12-20, after a project built on this template (Cartly) went live this way. Supersedes in part [ADR 002]({{< relref "architecture-decisions/adr-002-aspire-orchestration" >}}), which used Aspire for local orchestration only.

## Context
ADR 002 adopted Aspire for running the app locally and left production to "however you'd normally deploy". A project going live on one server needs a deployment that:
- runs the same services, wired the same way, as development, so the two can't drift;
- keeps secrets out of the repository and the images;
- can be rolled back to a known release;
- exposes as little as possible: TLS, the security headers the API leaves to its host ([ADR 014]({{< relref "architecture-decisions/adr-014-rate-limiting-and-security-headers" >}})), and one origin for the app and `/api` ([ADR 015]({{< relref "architecture-decisions/adr-015-cookie-sessions-aspnetcore-identity" >}})).

Aspire 17 publishes an app model to Docker Compose, pushes images to a registry, and has a YARP container for an edge.

Alternatives considered:
- **A hand-written Compose file or Kubernetes manifests.** A second description of the topology, kept in step with `AppHost.cs` by hand.
- **A platform service** (Azure Container Apps, which Aspire also publishes to). More moving parts and cost than one small app needs; still open to a project that wants it.
- **nginx in place of the gateway,** proxying straight to `web` and `angular`. One proxy less, but the routes, the SPA fallback and the security headers would move out of the AppHost into a file on the server, and both containers would need a host port.
- **The gateway terminating TLS itself** on 443. Then nothing else on the server can use 443, and the certificate's renewal has to reach into the Compose deployment.

## Decision
**`AppHost.cs` describes production too.** `AddDockerComposeEnvironment("compose")` makes `aspire publish` write a Compose file and a `.env`, and what differs between running and publishing is chosen by `builder.ExecutionContext.IsRunMode`, inline or in `AppHost/Extensions/`.
- **Images:** `aspire do push` builds `web`, `migrations` and `angular` and pushes them to the registry in the `registry-endpoint`/`registry-repository` parameters, tagged with `Deployment:ImageTag`, the commit SHA, which publish mode requires. `publish.yml` does this on every push to `main` and uploads the Compose file and a blank `env.template` as an artifact.
- **The app:** `angular` is the `ng build` output in Aspire's static-site container.
- **The gateway** is Aspire's YARP container (`AppHost/Extensions/GatewayExtensions.cs`), the only service with a fixed host port: plain HTTP on `127.0.0.1:8080` (`PublishOnLoopback`). It routes `/api` (stripped, with `X-Forwarded-Prefix: /api`) to `web`, gives the API reference (`/api/scalar/`) a route with its own CSP, sends everything else to `angular` with the SPA fallback for extensionless paths, and sets the security headers on every response.
- **The edge** is a reverse proxy on the host, such as nginx ([`deploy/nginx/`](https://github.com/andregabrielmelo/dotnet-angular-aspire-template-simple/tree/main/deploy/nginx) has an example), shared with any other site on the server: it owns 80 and 443, terminates TLS with certbot's certificates, and proxies the host name to the gateway.
- **Forwarded headers:** the reverse proxy overwrites `X-Forwarded-For` with the client's address and sends `X-Forwarded-Proto: https`; it reaches the gateway through Docker's port mapping, from the Compose network's gateway address. The gateway appends its peer and scheme. The API trusts only the Compose network (`compose-subnet`, `ForwardedHeaders:KnownNetworks`), walks back through every trusted hop (`ForwardLimit = null`) to the client, and takes the prefix as its `PathBase`; the session and antiforgery cookies keep `Path=/`. Aspire's `ASPNETCORE_FORWARDEDHEADERS_ENABLED`, which would trust every peer, is removed.
- **Settings:** only what depends on the deployment is a parameter (the mail server, `webapp-url`, the registry, the subnet), and secrets (`jwt-signing-key`, `mailserver-password`, the generated database and Redis passwords) go into `.env`, never into the repository or an image.
- **The server** runs only Docker Compose and the reverse proxy. Deploying a release is `deploy/server/deploy.sh <sha>`, which `publish.yml`'s `Deploy` job runs over SSH with a key that can run nothing else; a topology change means copying the new Compose file and setting `.env` by hand ([Deploying]({{< relref "guides/deploying#automatic-deploys" >}})).

## Consequences
- One topology for development and production; a new service or setting is added once.
- A release is an image tag, so rolling back is deploying the previous SHA.
- The gateway is declared next to the services it routes to and finds them by name, so no host ports need keeping in step.
- Aspire's Compose publisher, YARP and registry APIs are new and partly experimental (suppressed diagnostics), and an Aspire upgrade can change the published file, which `deploy.sh` then refuses until it's copied by hand; review its diff.
- The Aspire dashboard is published on a host port Docker picks, on every interface, and Docker's published ports bypass ufw, so the hosting provider's firewall must keep it private; it's reached through an SSH tunnel.
- Anything on the host can reach the gateway on `127.0.0.1:8080` and claim any client address. A request that bypasses the reverse proxy reaches the API as plain HTTP, so antiforgery won't issue tokens to it; check a deployment through the proxy.
- A project that deploys elsewhere ignores the publish branch: [Deploying]({{< relref "guides/deploying#any-other-platform" >}}) lists what any host needs.
