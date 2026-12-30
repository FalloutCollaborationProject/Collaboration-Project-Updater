namespace FCPModUpdater.Services;

public sealed record CommitDifferenceResult(int Behind, int Ahead)
{
    public string? Error { get; init; }

    public static CommitDifferenceResult Failed(string error) => new(0, 0) { Error = error };
}
