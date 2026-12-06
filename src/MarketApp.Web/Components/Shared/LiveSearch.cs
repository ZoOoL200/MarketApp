namespace MarketApp.Web.Components.Shared;

// One instance per search form. Keep the final edit even if a previous request is still running.
internal sealed class LiveSearch
{
    private int revision;

    public void Cancel() => revision++;

    public async Task QueueAsync(Func<Task> search, Func<bool> busy, CancellationToken lifetime)
    {
        var current = ++revision;
        try
        {
            await Task.Delay(280, lifetime);
            while (current == revision && busy())
                await Task.Delay(50, lifetime);

            if (current == revision && !lifetime.IsCancellationRequested)
                await search();
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }
}
