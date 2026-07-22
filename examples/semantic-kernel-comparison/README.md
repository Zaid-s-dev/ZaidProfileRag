# Semantic Kernel Comparison

Reference sketch for the same RAG + multi-turn chat flow implemented in C# by `Services/AboutService.cs`, using [Microsoft Semantic Kernel](https://learn.microsoft.com/en-us/semantic-kernel/overview/).

This project is **not** part of the running ASP.NET API. It sits beside `examples/python-comparison/` so you can compare LangChain, LangGraph, and Semantic Kernel against the same simplified pipeline.

## Flow mapping

| C# (`AboutService`) | LangChain sketch | SK sketch |
|---|---|---|
| `GenerateEmbeddingAsync` | `OpenAIEmbeddings` | `IEmbeddingGenerator` via `AddOpenAIEmbeddingGenerator` |
| `GetTopChunks` (cosine-only in sketches) | `get_top_chunks` | `SharedStore.GetTopChunks` |
| `GetConversationHistory` | `load_history` | `SharedStore.LoadHistory` |
| `CompleteChatAsync` | `ChatOpenAI.invoke` | `IChatCompletionService` + `ChatHistory` |
| `SaveMessage` | `save_message` | `SharedStore.SaveMessage` |

## What this sketch does

1. Ensure conversation + load last 20 messages from SQLite
2. Embed the question with `text-embedding-3-small`
3. Cosine top-3 over `PolicyChunks` (not hybrid RRF)
4. Build `ChatHistory` (system + context + history + question)
5. Complete with `gpt-4o-mini`
6. Persist user/assistant turns

Production `AboutService` uses hybrid RRF (cosine + FTS5 BM25), scope guards, query rewrite, streaming, and split DBs (`profile-index.db` / `conversations.db`). This sketch intentionally matches the simpler Python examples and reads `Data/embeddings.db`.

## Run

```bash
cd examples/semantic-kernel-comparison
export OPENAI_API_KEY=your_key_here
dotnet run
```

Requires an existing `Data/embeddings.db` with a `PolicyChunks` table (same as the Python sketches). Warm the production app once if you need the index populated, or copy a local embeddings DB into `Data/`.

## When to choose SK

- **Semantic Kernel**: natural fit if you stay in .NET and want Kernel/plugins/agents later without leaving C#.
- **LangChain**: closest Python match for this linear retrieve-then-generate flow.
- **LangGraph**: better when you expect branching, tool loops, or approval steps.

For the current linear `AboutService` pipeline, Semantic Kernel and LangChain are the closer matches. Keep hybrid retrieval custom either way.
