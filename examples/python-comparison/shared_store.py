"""SQLite helpers mirroring AboutService.cs persistence."""

from __future__ import annotations

import sqlite3
import struct
import uuid
from datetime import datetime, timezone
from pathlib import Path

MAX_HISTORY_MESSAGES = 20


def connect(db_path: Path) -> sqlite3.Connection:
    return sqlite3.connect(db_path)


def ensure_schema(conn: sqlite3.Connection) -> None:
    conn.executescript(
        """
        CREATE TABLE IF NOT EXISTS Conversations (
            Id TEXT PRIMARY KEY,
            CreatedAt TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS ConversationMessages (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            ConversationId TEXT NOT NULL,
            Role TEXT NOT NULL,
            Content TEXT NOT NULL,
            CreatedAt TEXT NOT NULL,
            FOREIGN KEY (ConversationId) REFERENCES Conversations(Id)
        );
        """
    )
    conn.commit()


def ensure_conversation(conn: sqlite3.Connection, conversation_id: str | None) -> str:
    if conversation_id:
        row = conn.execute(
            "SELECT COUNT(*) FROM Conversations WHERE Id = ?",
            (conversation_id,),
        ).fetchone()
        if row and row[0] > 0:
            return conversation_id

    new_id = str(uuid.uuid4())
    conn.execute(
        "INSERT INTO Conversations (Id, CreatedAt) VALUES (?, ?)",
        (new_id, datetime.now(timezone.utc).isoformat()),
    )
    conn.commit()
    return new_id


def load_history(conn: sqlite3.Connection, conversation_id: str) -> list[tuple[str, str]]:
    rows = conn.execute(
        """
        SELECT Role, Content FROM ConversationMessages
        WHERE ConversationId = ?
        ORDER BY Id DESC
        LIMIT ?
        """,
        (conversation_id, MAX_HISTORY_MESSAGES),
    ).fetchall()
    rows.reverse()
    return [(role, content) for role, content in rows]


def save_message(conn: sqlite3.Connection, conversation_id: str, role: str, content: str) -> None:
    conn.execute(
        """
        INSERT INTO ConversationMessages (ConversationId, Role, Content, CreatedAt)
        VALUES (?, ?, ?, ?)
        """,
        (conversation_id, role, content, datetime.now(timezone.utc).isoformat()),
    )
    conn.commit()


def cosine_similarity(left: list[float], right: list[float]) -> float:
    dot = sum(a * b for a, b in zip(left, right))
    mag_left = sum(a * a for a in left) ** 0.5
    mag_right = sum(b * b for b in right) ** 0.5
    return dot / (mag_left * mag_right)


def bytes_to_floats(blob: bytes) -> list[float]:
    count = len(blob) // 4
    return list(struct.unpack(f"{count}f", blob))


def get_top_chunks(conn: sqlite3.Connection, query_embedding: list[float], top_n: int = 3) -> list[str]:
    rows = conn.execute("SELECT Text, Embedding FROM PolicyChunks").fetchall()
    scored = [
        (text, cosine_similarity(bytes_to_floats(blob), query_embedding))
        for text, blob in rows
    ]
    scored.sort(key=lambda item: item[1], reverse=True)
    return [text for text, _ in scored[:top_n]]
