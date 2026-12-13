using System.Collections.Concurrent;
using Mindweave.Application.Ai;
using Mindweave.Core.Models;

namespace Mindweave.Testing;

/// <summary>
/// An embedding service for tests (search by meaning, requirements §10.11.3). A text's vector has one dimension per group of
/// words that mean the same (<see cref="Meanings"/>), set when the text holds any of them, and a last dimension that is
/// always set a little: texts with no word in common but the same meaning come out close, as a real model's would. It
/// records every request, and fails or waits when told to.
/// </summary>
public sealed class FakeEmbeddingClient : IEmbeddingClient
{
    /// <summary>Groups of words with one meaning; a test may add its own before anything is embedded.</summary>
    public List<string[]> Meanings { get; } =
    [
        ["铁路", "火车", "列车", "railway", "train"],
        ["蒸汽机", "瓦特", "steam"],
        ["猫", "小猫", "cat", "kitten"],
        ["天气", "下雨", "weather", "rain"],
    ];

    private readonly ConcurrentQueue<ChatClientException> _failures = new();
    private TaskCompletionSource? _gate;

    /// <summary>Every request: the model, the key sent and the texts.</summary>
    public ConcurrentQueue<(ModelSnapshot Model, string Key, IReadOnlyList<string> Texts)> Requests { get; } = new();

    /// <summary>All texts sent so far, in order.</summary>
    public IEnumerable<string> Texts => Requests.SelectMany(r => r.Texts);

    /// <summary>Set to return vectors of another length (another model's), or to return none (a broken service).</summary>
    public int? Dimensions { get; set; }

    /// <summary>The next <paramref name="count"/> requests fail with <paramref name="failure"/>.</summary>
    public void FailNext(ChatClientException failure, int count = 1)
    {
        for (var i = 0; i < count; i++)
        {
            _failures.Enqueue(failure);
        }
    }

    /// <summary>The service cannot be reached for the next <paramref name="count"/> requests.</summary>
    public void Unreachable(int count = 1) =>
        FailNext(new ChatClientException(Core.Conversations.GenerationErrorKind.Network, "Connection refused (embed.example)"), count);

    /// <summary>The service asks to slow down for the next request.</summary>
    public void RateLimited(TimeSpan? retryAfter = null) =>
        FailNext(new ChatClientException(Core.Conversations.GenerationErrorKind.QuotaOrRateLimited, "Too many requests", httpStatus: 429) { RetryAfter = retryAfter });

    /// <summary>Set to refuse every request whose texts it returns a failure for (a service that refuses some text every time).</summary>
    public Func<IReadOnlyList<string>, ChatClientException?>? Refuse { get; set; }

    /// <summary>Requests wait until the returned source is completed.</summary>
    public TaskCompletionSource Hold() => _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task<EmbeddingResult> EmbedAsync(ModelSnapshot model, IReadOnlyList<string> inputs, string apiKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        Requests.Enqueue((model, apiKey, [.. inputs]));
        if (_gate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        if (_failures.TryDequeue(out var failure))
        {
            throw failure;
        }

        if (Refuse?.Invoke(inputs) is { } refused)
        {
            throw refused;
        }

        return new EmbeddingResult([.. inputs.Select(Vector)], inputs.Sum(t => t.Length), 200, null);
    }

    /// <summary>The vector this fake gives <paramref name="text"/>, unnormalized.</summary>
    public float[] Vector(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var length = Dimensions ?? Meanings.Count + 1;
        var vector = new float[length];
        for (var i = 0; i < Math.Min(Meanings.Count, length); i++)
        {
            if (Meanings[i].Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase)))
            {
                vector[i] = 1;
            }
        }

        if (length > 0)
        {
            vector[^1] = 0.1f;
        }

        return vector;
    }
}
