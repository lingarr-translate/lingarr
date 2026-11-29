using System.ComponentModel.DataAnnotations;
using Lingarr.Core.Enum;

namespace Lingarr.Server.Models.Api;

public class ExtractSubtitlesRequest
{
    public required List<int> MediaIds { get; set; }
    [EnumDataType(typeof(MediaType))]
    public required MediaType MediaType { get; set; }
}

public class ExtractSubtitlesResponse
{
    public int Processed { get; set; }
    public int Extracted { get; set; }
}
