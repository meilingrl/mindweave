namespace Mindweave.Core.Models;

/// <summary>
/// What a saved model is for (requirements §10.11.3, item 1; architecture §7.5): a chat model answers and does background
/// work; an embedding model turns text into vectors for search by meaning, and is never asked a question.
/// </summary>
public enum ModelKind
{
    Chat,

    Embedding,
}
