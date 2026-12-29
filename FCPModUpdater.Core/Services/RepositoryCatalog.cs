using FCPModUpdater.Models;

namespace FCPModUpdater.Services;

public enum CatalogState
{
    Complete,
    Stale,
    Incomplete,
    Unavailable
}

public sealed record RepositoryCatalog(IReadOnlyList<RemoteRepo> Repositories, CatalogState State = CatalogState.Complete);
