"""
LangChain sketch equivalent of AboutService.GetChatAnswerAsync.

C# mapping:
- EmbeddingClient.GenerateEmbeddingAsync -> OpenAIEmbeddings.embed_query
- GetTopChunks                         -> shared_store.get_top_chunks
- GetConversationHistory               -> shared_store.load_history
- ChatClient.CompleteChatAsync         -> ChatOpenAI.invoke
- SaveMessage                          -> shared_store.save_message
"""

from __future__ import annotations

import os
from pathlib import Path

from langchain_core.messages import AIMessage, HumanMessage, SystemMessage
from langchain_openai import ChatOpenAI, OpenAIEmbeddings

from shared_store import (
    connect,
    ensure_conversation,
    ensure_schema,
    get_top_chunks,
    load_history,
    save_message,
)

DB_PATH = Path(__file__).resolve().parents[2] / "Data" / "embeddings.db"
SYSTEM_PROMPT = (
    "You are a helpful assistant that answers questions about Zaid Sanaullah. "
    "Use the provided profile context and the conversation history. "
    "If the answer is not in the context, say you do not have that information."
)


def get_chat_answer(question: str, conversation_id: str | None = None) -> dict[str, str]:
    conn = connect(DB_PATH)
    ensure_schema(conn)

    conversation_id = ensure_conversation(conn, conversation_id)

    embeddings = OpenAIEmbeddings(model="text-embedding-3-small")
    query_vector = embeddings.embed_query(question)
    context = "\n\n".join(get_top_chunks(conn, query_vector, top_n=3))
    history = load_history(conn, conversation_id)

    llm = ChatOpenAI(model="gpt-4o-mini", temperature=0)

    messages = [
        SystemMessage(content=SYSTEM_PROMPT),
        HumanMessage(content=f"Use the following profile context when answering:\n\n{context}"),
    ]

    for role, content in history:
        if role == "user":
            messages.append(HumanMessage(content=content))
        else:
            messages.append(AIMessage(content=content))

    messages.append(HumanMessage(content=question))

    response = llm.invoke(messages)
    answer = response.content.strip()

    save_message(conn, conversation_id, "user", question)
    save_message(conn, conversation_id, "assistant", answer)

    return {"conversationId": conversation_id, "answer": answer}


if __name__ == "__main__":
    if not os.getenv("OPENAI_API_KEY"):
        raise SystemExit("Set OPENAI_API_KEY before running this example.")

    first = get_chat_answer("Who is Zaid?")
    print("FIRST:", first)

    follow_up = get_chat_answer(
        "What technologies does he use?",
        conversation_id=first["conversationId"],
    )
    print("FOLLOW_UP:", follow_up)
