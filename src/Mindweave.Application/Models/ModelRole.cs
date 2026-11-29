namespace Mindweave.Application.Models;

/// <summary>
/// Which saved model a task uses (requirements §10.11.2, §10.11.3; architecture §7.5): answers and summaries the current
/// model; titles and names, compression, attachment digests, recommendations, link suggestions and recaps the model for
/// background work, which is the current model while none is chosen; embedding the model for search by meaning.
/// </summary>
public enum ModelRole
{
    Current,
    Background,
    Embedding,
}
