# Python Comparison: LangChain vs LangGraph

Reference sketches for the same RAG + multi-turn chat flow implemented in C# by `Services/AboutService.cs`.

These files are **not** part of the running ASP.NET API. They show how the current pipeline would look in Python.

## Flow mapping

| C# (`AboutService`) | LangChain sketch | LangGraph sketch |
|---|---|---|
| `EnsureConversation` | inline in `get_chat_answer` | `ensure_conversation` node |
| `GenerateEmbeddingAsync` + `GetTopChunks` | `OpenAIEmbeddings` + `get_top_chunks` | `retrieve_context` node |
| `GetConversationHistory` | `load_history` | `load_history` node |
| `CompleteChatAsync` | `ChatOpenAI.invoke` | `call_llm` node |
| `SaveMessage` | `save_message` | `save_messages` node |

## Run

```bash
cd examples/python-comparison
python -m venv .venv
source .venv/bin/activate
pip install -r requirements.txt
export OPENAI_API_KEY=your_key_here

python langchain_rag_chat.py
python langgraph_rag_chat.py
```

Both scripts reuse the existing SQLite database at `Data/embeddings.db`, including `PolicyChunks` and conversation tables.

## When to choose which

- **LangChain**: best when you want a simple chain and less boilerplate.
- **LangGraph**: best when you expect branching, tool loops, retries, or human approval steps later.
- **Semantic Kernel** (C#): see [`../semantic-kernel-comparison/`](../semantic-kernel-comparison/) for the same linear flow in .NET with Kernel + `ChatHistory`. Prefer SK if you stay on .NET and may add plugins/agents later.

For the current linear `AboutService` pipeline, LangChain (Python) or Semantic Kernel (C#) is the closer match. LangGraph becomes more useful if you add agent behavior later.
