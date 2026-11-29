namespace MarketApp.Web.Services;

// Scoped to the interactive Blazor circuit (one browser tab), never shared across users.
public sealed class InboxChanges
{
    public event Func<Task>? Changed;
    public Task NotifyAsync() => Task.WhenAll(
        Changed?.GetInvocationList().Cast<Func<Task>>().Select(f => f()) ?? Enumerable.Empty<Task>());
}
