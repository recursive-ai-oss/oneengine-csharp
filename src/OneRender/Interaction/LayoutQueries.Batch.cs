namespace OneRender.Interaction;

public sealed partial class LayoutQueries
{
    /// <summary>
    /// Starts a batch of questions that only read the page, such as the intersections of every observed element. Until the batch is
    /// disposed, what elements share (the transforms and the clips of their ancestors) is worked out once. The answers are those given
    /// without a batch.
    /// </summary>
    /// <remarks>Pending changes are applied first. Do not change or scroll the page inside a batch. Batches do not nest.</remarks>
    /// <returns>The batch; dispose it to end it.</returns>
    public ReadBatch BeginBatch()
    {
        Sync();
        _hits.RememberTransforms(true);
        RememberClips(true);
        return new ReadBatch(this);
    }

    /// <summary>A batch of reads, ended by <see cref="Dispose"/>.</summary>
    public readonly struct ReadBatch : System.IDisposable, System.IEquatable<ReadBatch>
    {
        private readonly LayoutQueries? _queries;

        internal ReadBatch(LayoutQueries queries) => _queries = queries;

        /// <summary>Ends the batch.</summary>
        public void Dispose()
        {
            _queries?._hits.RememberTransforms(false);
            _queries?.RememberClips(false);
        }

        /// <inheritdoc />
        public bool Equals(ReadBatch other) => ReferenceEquals(_queries, other._queries);

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is ReadBatch other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => _queries?.GetHashCode() ?? 0;

        /// <summary>Equality.</summary>
        public static bool operator ==(ReadBatch left, ReadBatch right) => left.Equals(right);

        /// <summary>Inequality.</summary>
        public static bool operator !=(ReadBatch left, ReadBatch right) => !left.Equals(right);
    }
}
