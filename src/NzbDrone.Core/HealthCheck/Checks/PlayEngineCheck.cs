using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.Games;
using NzbDrone.Core.Games.Streaming;
using NzbDrone.Core.Localization;

namespace NzbDrone.Core.HealthCheck.Checks
{
    // Only speaks up when the library has games that can only be streamed (PS2, GameCube, Wii, Wii U) and the
    // streamer is missing; without such games cinnabarr-play is optional.
    public class PlayEngineCheck : HealthCheckBase
    {
        private readonly IPlayEngine _playEngine;
        private readonly IGameService _gameService;

        public PlayEngineCheck(IPlayEngine playEngine, IGameService gameService, ILocalizationService localizationService)
            : base(localizationService)
        {
            _playEngine = playEngine;
            _gameService = gameService;
        }

        public override HealthCheck Check()
        {
            if (_playEngine.IsAvailable)
            {
                return new HealthCheck(GetType());
            }

            var streamOnly = _gameService.GetAll()
                .Select(g => GamePlatforms.Get(g.PlatformKey))
                .Where(p => p != null && p.Play == GamePlayMode.Stream)
                .Select(p => p.Name)
                .Distinct()
                .ToList();

            if (streamOnly.Count == 0)
            {
                return new HealthCheck(GetType());
            }

            return new HealthCheck(GetType(),
                HealthCheckResult.Notice,
                HealthCheckReason.PlayEngineNotFound,
                _localizationService.GetLocalizedString("PlayEngineNotFoundHealthCheckMessage", new Dictionary<string, object>
                {
                    { "platforms", string.Join(", ", streamOnly) }
                }));
        }
    }
}
