"""
LangGraph sketch equivalent of AboutService.GetChatAnswerAsync.

Same pipeline as the C# service, but expressed as an explicit state graph:
ensure_conversation -> retrieve_context -> load_history -> call_llm -> save_messages
"""

from __future__ import annotations

import os
from pathlib import Path
from typing import TypedDict

from langchain_core.messages import AIMessage, HumanMessage, SystemMessage
from langchain_openai import ChatOpenAI, OpenAIEmbeddings
from langgraph.graph import END, START, StateGraph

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


class ChatState(TypedDict):
    question: str
    conversation_id: str | None
    context: str
    history: list[tuple[str, str]]
    answer: str


def build_graph():
    conn = connect(DB_PATH)
    ensure_schema(conn)
    embeddings = OpenAIEmbeddings(model="text-embedding-3-small")
    llm = ChatOpenAI(model="gpt-4o-mini", temperature=0)

    def ensure_conversation_node(state: ChatState) -> ChatState:
        return {
            **state,
            "conversation_id": ensure_conversation(conn, state.get("conversation_id")),
        }

    def retrieve_context_node(state: ChatState) -> ChatState:
        query_vector = embeddings.embed_query(state["question"])
        context = "\n\n".join(get_top_chunks(conn, query_vector, top_n=3))
        return {**state, "context": context}

    def load_history_node(state: ChatState) -> ChatState:
        history = load_history(conn, state["conversation_id"])
        return {**state, "history": history}

    def call_llm_node(state: ChatState) -> ChatState:
        messages = [
            SystemMessage(content=SYSTEM_PROMPT),
            HumanMessage(
                content=f"Use the following profile context when answering:\n\n{state['context']}"
            ),
        ]

        for role, content in state["history"]:
            if role == "user":
                messages.append(HumanMessage(content=content))
            else:
                messages.append(AIMessage(content=content))

        messages.append(HumanMessage(content=state["question"]))
        response = llm.invoke(messages)
        return {**state, "answer": response.content.strip()}

    def save_messages_node(state: ChatState) -> ChatState:
        save_message(conn, state["conversation_id"], "user", state["question"])
        save_message(conn, state["conversation_id"], "assistant", state["answer"])
        return state

    graph = StateGraph(ChatState)
    graph.add_node("ensure_conversation", ensure_conversation_node)
    graph.add_node("retrieve_context", retrieve_context_node)
    graph.add_node("load_history", load_history_node)
    graph.add_node("call_llm", call_llm_node)
    graph.add_node("save_messages", save_messages_node)

    graph.add_edge(START, "ensure_conversation")
    graph.add_edge("ensure_conversation", "retrieve_context")
    graph.add_edge("retrieve_context", "load_history")
    graph.add_edge("load_history", "call_llm")
    graph.add_edge("call_llm", "save_messages")
    graph.add_edge("save_messages", END)

    return graph.compile()


def get_chat_answer(question: str, conversation_id: str | None = None) -> dict[str, str]:
    app = build_graph()
    result = app.invoke(
        {
            "question": question,
            "conversation_id": conversation_id,
            "context": "",
            "history": [],
            "answer": "",
        }
    )
    return {
        "conversationId": result["conversation_id"],
        "answer": result["answer"],
    }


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
