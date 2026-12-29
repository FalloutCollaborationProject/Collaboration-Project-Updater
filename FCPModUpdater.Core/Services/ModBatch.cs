namespace FCPModUpdater.Services;

public static class ModBatch
{
    public static Task<IReadOnlyList<ModOperationResult>> RunAsync<T>(IReadOnlyList<T> items,
        Func<T, string> target, int configured, Func<T, int, Task<ModOperationResult>> execute,
        bool switchBranches = false)
    {
        bool serialize = switchBranches || items.Select(target)
            .Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Count;
        int limit = serialize ? 1 : ParallelRunner.ResolveParallelism(items.Count, configured);
        return ParallelRunner.RunAsync(items, limit, async (item, index, _) =>
        {
            try
            {
                return await execute(item, index);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return ModOperationResult.Failed(target(item), ex.Message) with { RequiresFullScan = true };
            }
        });
    }
}
