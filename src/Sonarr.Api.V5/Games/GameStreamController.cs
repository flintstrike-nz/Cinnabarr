using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Streaming;
using Sonarr.Http;

namespace Sonarr.Api.V5.Games;

public class StreamAnswerResource
{
    public string? Sdp { get; set; }
}

public class StreamStatusResource
{
    // Whether cinnabarr-play, the game streamer, is installed.
    public bool Available { get; set; }
    public required string CoresFolder { get; set; }

    // Where BIOS files go, under the names each core expects.
    public required string SystemFolder { get; set; }
}

// Streaming games from the server with cinnabarr-play (docs/cinnabarr/JELLYFIN.md step G7): one game at a time.
// The browser gets a WebRTC offer from POST game/{id}/stream and sends its answer back.
[V5ApiController("game")]
public class GameStreamController : Controller
{
    private readonly IGameService _gameService;
    private readonly IGameStreamService _streamService;
    private readonly ICoreDownloadService _cores;
    private readonly IPlayEngine _playEngine;

    public GameStreamController(IGameService gameService, IGameStreamService streamService, ICoreDownloadService cores, IPlayEngine playEngine)
    {
        _gameService = gameService;
        _streamService = streamService;
        _cores = cores;
        _playEngine = playEngine;
    }

    [HttpGet("stream/status")]
    [Produces("application/json")]
    public Ok<StreamStatusResource> GetStatus()
    {
        return TypedResults.Ok(new StreamStatusResource
        {
            Available = _playEngine.IsAvailable,
            CoresFolder = _playEngine.CoresFolder,
            SystemFolder = _playEngine.SystemFolder
        });
    }

    // Whether the game can be streamed now, and if not, why.
    [HttpGet("{id:int}/stream")]
    [Produces("application/json")]
    public Ok<GameStreamInfo> GetStreamInfo([FromRoute] int id)
    {
        return TypedResults.Ok(_streamService.GetInfo(_gameService.Get(id)));
    }

    // Starts streaming the game (stopping any other) and returns { sessionId, sdp }: the WebRTC offer.
    [HttpPost("{id:int}/stream")]
    [Produces("application/json")]
    public Ok<GameStreamStart> StartStream([FromRoute] int id)
    {
        return TypedResults.Ok(Guard(() => _streamService.Start(_gameService.Get(id))));
    }

    [HttpPost("stream/{sessionId}/answer")]
    [Consumes("application/json")]
    public NoContent Answer([FromRoute] string sessionId, [FromBody] StreamAnswerResource answer)
    {
        if (string.IsNullOrWhiteSpace(answer?.Sdp))
        {
            throw new NzbDroneClientException(HttpStatusCode.BadRequest, "Send { sdp }.");
        }

        Guard(() =>
        {
            _streamService.Answer(sessionId, answer.Sdp);
            return true;
        });

        return TypedResults.NoContent();
    }

    // The streamer's stats for the session (its own JSON).
    [HttpGet("stream/{sessionId}")]
    public ContentHttpResult Stats([FromRoute] string sessionId)
    {
        return TypedResults.Content(Guard(() => _streamService.Stats(sessionId)), "application/json");
    }

    // Stops the stream; unless save=false, the game's state is kept so the next stream continues from there.
    [HttpDelete("stream/{sessionId}")]
    public NoContent Stop([FromRoute] string sessionId, [FromQuery] bool save = true)
    {
        Guard(() =>
        {
            _streamService.Stop(sessionId, save);
            return true;
        });

        return TypedResults.NoContent();
    }

    // The libretro cores the platforms use, and which are downloaded.
    [HttpGet("cores")]
    [Produces("application/json")]
    public Ok<List<LibretroCoreInfo>> GetCores()
    {
        return TypedResults.Ok(_cores.All());
    }

    // Downloads a core from the libretro buildbot, at the owner's request. Cinnabarr ships no cores.
    [HttpPost("cores/{name}/download")]
    public NoContent DownloadCore([FromRoute] string name)
    {
        try
        {
            _cores.Download(name);
        }
        catch (ArgumentException e)
        {
            throw new NzbDroneClientException(HttpStatusCode.BadRequest, e.Message);
        }
        catch (Exception e) when (e is InvalidDataException || e is NzbDrone.Common.Http.HttpException || e is IOException)
        {
            throw new NzbDroneClientException(HttpStatusCode.BadGateway, "Could not download the core: " + e.Message);
        }

        return TypedResults.NoContent();
    }

    private static T Guard<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (PlayEngineException e)
        {
            throw new NzbDroneClientException(HttpStatusCode.Conflict, e.Message);
        }
    }
}
