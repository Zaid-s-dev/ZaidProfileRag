# ZaidProfileRag

Portfolio site and AI assistant for Zaid Sanaullah, built with ASP.NET Core, static `wwwroot` frontend, profile RAG (hybrid cosine + SQLite FTS5 BM25), and OpenAI chat completions.

## Features

- Static portfolio served from `wwwroot`
- Streaming chat endpoint at `POST /api/about/ask`
- Profile-grounded answers for questions about Zaid
- Hybrid retrieval: embedding cosine similarity + FTS5 BM25, fused with Reciprocal Rank Fusion
- Hash-gated profile index rebuild (embeddings + FTS) only when `Data/about.txt` changes
- Separate `profile-index.db` and `conversations.db` under `Storage:DataPath`
- Scope guardrails that block unrelated general-purpose queries
- Rate limiting, health checks, and production security headers
- Azure App Service deployment via GitHub Actions (ReadyToRun `linux-x64` publish)

## Local setup

1. Install the .NET SDK for the target framework in `ZaidProfileRag.csproj`.
2. Copy `appsettings.example.json` to `appsettings.json`.
3. Optionally set `OpenAI:ApiKey` in `appsettings.json` for live chat (not required for static site or offline checks).
4. Run the app:

```bash
dotnet run
```

5. Open `http://localhost:5169`.

Without an API key, `/health` and the portfolio still work. Ask AI needs the key (on Azure this comes from App Settings / Key Vault).

### Offline verification (no OpenAI key)

```bash
dotnet run -- --verify-chunker
```

Checks section-aware chunking, version hash stability, and FTS query tokenization.

## Configuration

Use `appsettings.example.json` as the template.

| Setting | Purpose |
| --- | --- |
| `OpenAI:ApiKey` | OpenAI API key for chat and embeddings |
| `AllowedHosts` | Hostnames allowed in production |
| `RateLimiting:Chat:PermitLimit` | Max chat requests per IP per window |
| `RateLimiting:Chat:WindowSeconds` | Rate limit window in seconds |
| `RateLimiting:Warmup:PermitLimit` | Max warmup requests per IP per window |
| `Storage:DataPath` | Writable runtime data directory. Leave empty to use `~/data` on Azure/Linux or `Data/` locally |
| `ChatGuardrails:Enabled` | Block general-purpose queries unrelated to the portfolio. Keep `true` in production |

### Runtime data files

Under `Storage:DataPath` (Azure: `/home/data`):

| File | Purpose |
| --- | --- |
| `profile-index.db` | Chunk text, embeddings, FTS5 BM25 index |
| `profile-index.version` | Hash of `about.txt` + chunker version; skip rebuild when unchanged |
| `conversations.db` | Chat conversations (not wiped when profile index rebuilds) |

On first Ask AI after a profile change, the app rebuilds the profile index using the Azure/local OpenAI key, then skips corpus embedding on later idle wakes.

## API

### Health check

```bash
curl http://localhost:5169/health
```

### Ask endpoint

Requires an allowed `Origin` or `Referer` (same allowlist as CORS). Missing both returns `403`.

```bash
curl -X POST "http://localhost:5169/api/about/ask" \
  -H "Content-Type: application/json" \
  -H "Origin: http://localhost:5169" \
  -d '{"question":"Who is Zaid?"}'
```

Blank questions return `400 Bad Request`.

## Unit tests

Offline-safe xUnit coverage for chunking, FTS query building, upload/origin validation, client IP resolution, and fixed-window rate limiting:

```bash
dotnet test ZaidProfileRag.sln -c Release
```

CI runs the same suite on every push and pull request to `main` (`.github/workflows/ci.yml`). The Azure deploy workflow also runs tests before publish.

## Smoke tests

```bash
chmod +x scripts/smoke-test.sh
./scripts/smoke-test.sh http://localhost:5169
```

Live chat smoke needs `OPENAI_API_KEY`. Prefer running smoke tests against the Azure deployment where the key already exists.

## Chatbot evaluation

Manual responsible-AI and behavior checks live in [tests/chatbot-eval-prompts.md](tests/chatbot-eval-prompts.md).

## Azure deployment

### 1. Create Azure resources

1. Create an Azure App Service (Linux) running .NET 10.
2. Choose a globally unique app name, for example `get-to-know-zaid`.
3. Download the App Service publish profile from the Azure portal.

### 2. Configure GitHub secrets

The workflow [.github/workflows/main_zaid-s-dev.yml](.github/workflows/main_zaid-s-dev.yml) uses Azure OIDC login and expects the Azure service principal secrets created by the App Service deployment setup. GitHub Actions does **not** need your OpenAI key.

### 3. Configure Azure secrets

Store secrets in Azure, not in git or GitHub Actions. The app reads `OpenAI:ApiKey` from configuration, which maps to the App Service setting `OpenAI__ApiKey`.

In **Azure Portal → App Service → Environment variables**, add:

| Name | Value |
| --- | --- |
| `OpenAI__ApiKey` | your OpenAI key, or a Key Vault reference (see below) |

Use **double underscores** (`__`) in App Service setting names so ASP.NET Core maps them to nested config (`OpenAI__ApiKey` → `OpenAI:ApiKey`). A single underscore such as `OpenAI_ApiKey` does not map automatically, though the app also checks `OPENAI_API_KEY` and `OpenAI_ApiKey` as fallbacks.

| Name | Value |
| --- | --- |
| `Storage__DataPath` | `/home/data` |
| `AllowedHosts` | `*.azurewebsites.net` |
| `ChatGuardrails__Enabled` | `true` |
| `RateLimiting__Chat__PermitLimit` | `10` |
| `RateLimiting__Chat__WindowSeconds` | `60` |
| `RateLimiting__Warmup__PermitLimit` | `10` |
| `RateLimiting__Warmup__WindowSeconds` | `60` |

App Service encrypts application settings at rest. For Key Vault, store the secret in Azure Key Vault and set `OpenAI__ApiKey` to a Key Vault reference such as:

`@Microsoft.KeyVault(SecretUri=https://<vault-name>.vault.azure.net/secrets/<secret-name>/)`

Enable a managed identity on the App Service and grant it **Get** permission on that secret.

### 4. Deploy

Push to `main`. GitHub Actions builds, runs offline chunker verification, publishes ReadyToRun `linux-x64`, and deploys to Azure App Service.

### 5. Post-deploy checks (recommended; keys are on Azure)

Free tier (F1) has no Always On, so cold starts still happen. After deploy:

1. Open the portfolio URL: static page should load without waiting on profile ingest.
2. Ask AI once (may rebuild profile index if `about.txt` changed).
3. Recycle / wait for idle wake, ask again: App Service logs should show `Profile index up to date` (no corpus embedding burst).
4. Lexical checks: credential ID, PSEB registration, SOLID / DI.
5. Semantic check: leadership / MeshLogix experience.
6. Confirm multi-turn chat still works (`conversations.db` preserved).

```bash
./scripts/smoke-test.sh https://your-app-name.azurewebsites.net
```

Review chatbot cases in [tests/chatbot-eval-prompts.md](tests/chatbot-eval-prompts.md).

## Azure Free (F1) notes

- No Always On: the app unloads after idle; cold starts cannot be eliminated on F1.
- Portfolio and `/health` do not construct `AboutService` work beyond DI registration.
- Ask AI lazily initializes OpenAI clients and only rebuilds the profile index when the about.txt hash changes.
- Publish uses ReadyToRun for `linux-x64` to reduce JIT on cold start.

## Optional next steps

- Add a custom domain and managed certificate in Azure
- Enable Application Insights for diagnostics and cost monitoring
- Add Azure AI Content Safety as a pre-check before chat model calls
- Upgrade to Basic (B1+) for Always On if you need fewer cold starts

## Python comparison examples

The `examples/python-comparison` folder contains LangChain/LangGraph reference sketches. They are not part of the running ASP.NET app.
