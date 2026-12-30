using Lingarr.Core.Entities;

namespace Lingarr.Server.Services.Subtitle;

public static class EpisodeTitle
{
    /// <summary>
    /// Formats an episode as "Show S01E02 Title". The season and show must be loaded.
    /// </summary>
    public static string Format(Episode episode)
    {
        var season = episode.Season;
        var show = season?.Show?.Title;
        var code = $"S{season?.SeasonNumber ?? 0:00}E{episode.EpisodeNumber:00}";
        return show == null ? $"{code} {episode.Title}" : $"{show} {code} {episode.Title}";
    }
}
