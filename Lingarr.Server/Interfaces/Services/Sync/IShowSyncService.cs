using Lingarr.Core.Entities;
using Lingarr.Server.Models.Integrations;

namespace Lingarr.Server.Interfaces.Services.Sync;

public interface IShowSyncService
{
    /// <summary>
    /// Synchronizes multiple shows from Sonarr
    /// </summary>
    /// <param name="shows">The list of Sonarr shows to sync</param>
    /// <param name="defaultInclude">Whether new shows should be included in translation by default; new seasons and episodes inherit from their show and season</param>
    /// <param name="excludeUnmonitoredEpisodes">Whether unmonitored episodes should be excluded from synchronization</param>
    /// <returns>A task representing the asynchronous operation</returns>
    Task SyncShows(List<SonarrShow> shows, bool defaultInclude, bool excludeUnmonitoredEpisodes = false);

    /// <summary>
    /// Synchronizes a single show from Sonarr
    /// </summary>
    /// <param name="show">The show to sync</param>
    /// <param name="defaultInclude">Whether new shows should be included in translation by default; new seasons and episodes inherit from their show and season</param>
    /// <param name="excludeUnmonitoredEpisodes">Whether unmonitored episodes should be excluded from synchronization</param>
    /// <returns>A task representing the asynchronous operation</returns>
    Task<Show> SyncShow(SonarrShow show, bool defaultInclude, bool excludeUnmonitoredEpisodes = false);

    /// <summary>
    /// Removes shows that no longer exist in Sonarr
    /// </summary>
    /// <param name="existingSonarrIds">The set of currently existing Sonarr show IDs</param>
    /// <returns>A task representing the asynchronous operation</returns>
    Task RemoveNonExistentShows(HashSet<int> existingSonarrIds);
}