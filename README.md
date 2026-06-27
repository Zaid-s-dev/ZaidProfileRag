# GetToKnowZaid

Portfolio site and AI assistant for Zaid Sanaullah, built with ASP.NET Core, static `wwwroot` frontend, local profile RAG, SQLite, and OpenAI chat completions.

## Features

- Static portfolio served from `wwwroot`
- Streaming chat endpoint at `POST /api/about/ask`
- Profile-grounded answers for questions about Zaid
- Scope guardrails that block unrelated general-purpose queries
- Rate limiting, health checks, and production security headers
- Azure App Service deployment via GitHub Actions

## Local setup

1. Install the .NET SDK for the target framework in `GetToKnowZaid.csproj`.
2. Copy `appsettings.example.json` to `appsettings.json`.
3. Set `OpenAI:ApiKey` in `appsettings.json`.
4. Run the app:

```bash
dotnet run
```

5. Open `http://localhost:5169`.

## Configuration

Use `appsettings.example.json` as the template.

| Setting | Purpose |
| --- | --- |
| `OpenAI:ApiKey` | OpenAI API key for chat and embeddings |
| `AllowedHosts` | Hostnames allowed in production |
| `RateLimiting:Chat:PermitLimit` | Max chat requests per IP per window |
| `RateLimiting:Chat:WindowSeconds` | Rate limit window in seconds |
| `Storage:DataPath` | Writable runtime data directory. Leave empty to use `~/data` on Azure/Linux or `Data/` locally |
| `PromptLogging:Enabled` | Enable markdown prompt logs. Keep `false` in production |
| `ChatGuardrails:Enabled` | Block general-purpose queries unrelated to the portfolio. Keep `true` in production |

## API

### Health check

```bash
curl http://localhost:5169/health
```

### Ask endpoint

```bash
curl -X POST "http://localhost:5169/api/about/ask" \
  -H "Content-Type: application/json" \
  -d '{"question":"Who is Zaid?"}'
```

Blank questions return `400 Bad Request`.

## Smoke tests

```bash
chmod +x scripts/smoke-test.sh
./scripts/smoke-test.sh http://localhost:5169
```

Set `OPENAI_API_KEY` in the environment to include a live chat smoke test.

## Chatbot evaluation

Manual responsible-AI and behavior checks live in [tests/chatbot-eval-prompts.md](tests/chatbot-eval-prompts.md).

## Azure deployment

### 1. Create Azure resources

1. Create an Azure App Service (Linux) running .NET 10.
2. Choose a globally unique app name, for example `get-to-know-zaid`.
3. Download the App Service publish profile from the Azure portal.

### 2. Configure GitHub secrets

Add this repository secret:

- `AZURE_WEBAPP_PUBLISH_PROFILE`: contents of the downloaded publish profile

Update `AZURE_WEBAPP_NAME` in [.github/workflows/azure-webapps-deploy.yml](.github/workflows/azure-webapps-deploy.yml) if your app name differs.

### 3. Configure Azure App Settings

In Azure App Service > Configuration > Application settings, add:

| Name | Example |
| --- | --- |
| `OpenAI__ApiKey` | your OpenAI key |
| `AllowedHosts` | `your-domain.com;*.azurewebsites.net` |
| `Storage__DataPath` | `/home/data` |
| `PromptLogging__Enabled` | `false` |
| `ChatGuardrails__Enabled` | `true` |
| `RateLimiting__Chat__PermitLimit` | `10` |
| `RateLimiting__Chat__WindowSeconds` | `60` |

Do not commit secrets to git.

### 4. Deploy

Push to `main`. GitHub Actions builds, publishes, and deploys the app to Azure App Service.

### 5. Post-deploy checks

```bash
./scripts/smoke-test.sh https://your-app-name.azurewebsites.net
```

Review the chatbot cases in [tests/chatbot-eval-prompts.md](tests/chatbot-eval-prompts.md).

## Optional next steps

- Add a custom domain and managed certificate in Azure
- Enable Application Insights for diagnostics and cost monitoring
- Add Azure AI Content Safety as a pre-check before chat model calls

## Python comparison examples

The `examples/python-comparison` folder contains LangChain/LangGraph reference sketches. They are not part of the running ASP.NET app.
