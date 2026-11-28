using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.Download.Engine;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Games.Search;
using Sonarr.Http;

namespace Sonarr.Api.V5.Games;

public class GameGrabResource
{
    public int IndexerId { get; set; }
    public string? Guid { get; set; }
    public string? Platform { get; set; }
    public int RootFolderId { get; set; }
}

public class GameGrabResultResource
{
    public required string DownloadId { get; set; }
}

// Games search (docs/cinnabarr/GAMES.md section 2): search the indexers for a platform's games and send one to the
// built-in engine, which downloads it into the Games library.
[V5ApiController("game/search")]
public class GameSearchController : Controller
{
    private readonly IGameSearchService _gameSearchService;

    public GameSearchController(IGameSearchService gameSearchService)
    {
        _gameSearchService = gameSearchService;
    }

    [HttpGet]
    [Produces("application/json")]
    public async Task<Ok<List<GameRelease>>> Search([FromQuery] string? query, [FromQuery] string? platform)
    {
        try
        {
            return TypedResults.Ok(await _gameSearchService.Search(query ?? string.Empty, platform ?? string.Empty));
        }
        catch (GameSearchException e)
        {
            throw new NzbDroneClientException(HttpStatusCode.BadRequest, e.Message);
        }
    }

    [HttpPost("grab")]
    [Consumes("application/json")]
    [Produces("application/json")]
    public async Task<Ok<GameGrabResultResource>> Grab([FromBody] GameGrabResource grab)
    {
        if (string.IsNullOrWhiteSpace(grab?.Guid) || string.IsNullOrWhiteSpace(grab.Platform))
        {
            throw new NzbDroneClientException(HttpStatusCode.BadRequest, "Send { indexerId, guid, platform, rootFolderId }.");
        }

        try
        {
            return TypedResults.Ok(new GameGrabResultResource
            {
                DownloadId = await _gameSearchService.Grab(grab.IndexerId, grab.Guid, grab.Platform, grab.RootFolderId)
            });
        }
        catch (GameSearchException e)
        {
            throw new NzbDroneClientException(HttpStatusCode.BadRequest, e.Message);
        }
        catch (EngineControlException e)
        {
            throw new NzbDroneClientException(HttpStatusCode.Conflict, "The download engine couldn't add it: " + e.Message);
        }
    }
}
