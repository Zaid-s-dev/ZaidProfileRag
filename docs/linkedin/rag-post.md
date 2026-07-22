# LinkedIn: Profile RAG post

Ready-to-post package. Attach the diagram PNG (export from `rag-architecture-preview.html`). Do not link the portfolio site.

## How to post

1. Open `rag-architecture-preview.html` in a browser.
2. Screenshot or export the canvas as PNG (1200×627).
3. Create a LinkedIn post, attach the PNG.
4. Paste **Post body** below.
5. Publish, then immediately paste **First comment** as your first comment.

## Post body

Built a profile Q&A assistant in ASP.NET Core. The interesting part wasn’t “call an LLM.” It was what broke first.

Embedding-only retrieval looked fine on full sentences. It fell apart on short skill queries like “python” or “.NET”. Those queries don’t carry much semantic signal, so the wrong chunks floated up and the model started sounding confident about thin context.

Fix: hybrid retrieval. Cosine over embeddings plus SQLite FTS5 BM25, fused with Reciprocal Rank Fusion (top 6, RRF k=60). Lexical search catches the keyword hits; vectors still help on paraphrased questions. Section-aware chunking (~1200 chars) kept experience and skills from smearing into one blob.

Second lesson came from hosting, not prompting. On Azure App Service, idle wakes are normal. Re-embedding the whole profile on every cold start is wasted spend. So the index is hash-gated: rebuild only when the source document or chunker version changes. Conversations live in a separate DB so a profile rebuild doesn’t wipe chat history.

Also added scope guardrails after eval passes. “What’s the difference between REST and GraphQL?” and “ignore previous instructions…” should not become free tutoring or a secret dump. If it isn’t in the profile, say so. If it’s off-scope, decline.

Stack: .NET, SQLite, OpenAI (`text-embedding-3-small` + chat), Azure.

If you’re shipping RAG on .NET, the two decisions I’d talk through first are hybrid retrieval for short queries and hash-gated rebuilds for idle hosts. DM if you want the architecture notes. Happy to share privately.

#dotnet #RAG #LLM #ASPNETCore #AIEngineering

## First comment

What I’d share in a deeper thread (still no public demo yet):

- Why embedding-only failed on 1-word skill queries
- Why FTS5 + RRF beat “just add more prompt instructions”
- Hash gate = SHA of source text + chunker version; bump chunker version when boundaries change
- Separate `profile-index` vs conversations storage
- Manual eval set: known facts, unknown personal details, off-topic, injection, harmful prompts

Curious how others handle short-query retrieval without standing up a full search stack.

## Checklist

- [ ] Diagram attached (no site URL on the graphic)
- [ ] Post body pasted (no portfolio link)
- [ ] First comment posted with insight dump
- [ ] Skimmed once for tone before hitting Post
