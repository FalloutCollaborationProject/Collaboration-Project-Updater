namespace FCPModUpdater.Tests.Services;

public class ModBatchTests
{
    [Theory]
    [InlineData("A", false)]
    [InlineData("b", true)]
    public async Task ConflictingOperationsRunInOrderAndIsolateFailures(string second, bool switchBranches)
    {
        var calls = new List<int>();
        var results = await ModBatch.RunAsync(new[] { "a", second }, path => path, 2, async (path, index) =>
        {
            calls.Add(index);
            await Task.Yield();
            calls.Add(index);
            if (index == 0)
                throw new IOException("locked");
            return ModOperationResult.Done(path);
        }, switchBranches);
        Assert.Equal([0, 0, 1, 1], calls);
        Assert.Equal("locked", results[0].Error);
        Assert.True(results[1].Success);
    }
}
