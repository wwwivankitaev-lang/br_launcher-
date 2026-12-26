namespace Bloodrusher.Application.Navigation;

/// <summary>
/// Serializes page transitions, cancels in-flight page lifetimes as soon as a
/// newer route or shutdown supersedes them, and prevents stale requests from activation.
/// </summary>
public sealed class PageLifecycleCoordinator
{
    private readonly SemaphoreSlim transitionGate = new(1, 1);
    private IPageLifecycle? activePage;
    private CancellationTokenSource? activeLifetime;
    private long requestVersion;
    private bool disposed;

    public async Task<bool> NavigateAsync(IPageLifecycle nextPage, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(nextPage);
        var request = Interlocked.Increment(ref requestVersion);
        if (!ReferenceEquals(Volatile.Read(ref activePage), nextPage))
            CancelLifetime(Volatile.Read(ref activeLifetime));

        await transitionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (request != Volatile.Read(ref requestVersion)) return false;
            if (ReferenceEquals(activePage, nextPage)) return true;

            var previousPage = activePage;
            var previousLifetime = activeLifetime;
            activePage = null;
            activeLifetime = null;
            CancelLifetime(previousLifetime);

            if (previousPage is not null)
            {
                try
                {
                    await previousPage.OnNavigatedFromAsync(previousLifetime?.Token ?? cancellationToken)
                        .ConfigureAwait(false);
                }
                finally { previousLifetime?.Dispose(); }
            }
            else previousLifetime?.Dispose();

            if (request != Volatile.Read(ref requestVersion) || disposed) return false;

            var nextLifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            activePage = nextPage;
            activeLifetime = nextLifetime;
            try
            {
                await nextPage.OnNavigatedToAsync(nextLifetime.Token).ConfigureAwait(false);
                return request == Volatile.Read(ref requestVersion);
            }
            catch
            {
                if (ReferenceEquals(activePage, nextPage))
                {
                    activePage = null;
                    activeLifetime = null;
                }
                nextLifetime.Cancel();
                nextLifetime.Dispose();
                throw;
            }
        }
        finally { transitionGate.Release(); }
    }

    private static void CancelLifetime(CancellationTokenSource? lifetime)
    {
        if (lifetime is null)
            return;

        try { lifetime.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    public async Task DisposeAsync()
    {
        Interlocked.Increment(ref requestVersion);
        CancelLifetime(Volatile.Read(ref activeLifetime));
        await transitionGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (disposed) return;
            disposed = true;
            var previousPage = activePage;
            var previousLifetime = activeLifetime;
            activePage = null;
            activeLifetime = null;
            CancelLifetime(previousLifetime);

            if (previousPage is not null)
            {
                try
                {
                    await previousPage.OnNavigatedFromAsync(previousLifetime?.Token ?? CancellationToken.None)
                        .ConfigureAwait(false);
                }
                finally { previousLifetime?.Dispose(); }
            }
            else previousLifetime?.Dispose();
        }
        finally { transitionGate.Release(); }
    }
}
