# GetToKnowZaid

ASP.NET Core API that answers questions about Zaid using local profile text, embeddings, SQLite, and OpenAI chat completions.

## Setup

1. Install the .NET SDK for the target framework in `GetToKnowZaid.csproj`.
2. Copy `appsettings.example.json` to `appsettings.json`.
3. Set `OpenAI:ApiKey` in `appsettings.json`.
4. Run the API:

```bash
dotnet run
```

## Ask Endpoint

```bash
curl -X POST "http://localhost:5169/api/about/ask" \
  -H "Content-Type: application/json" \
  -d '{"question":"Who is Zaid?"}'
```
