import React, { useCallback, useMemo } from 'react';
import SpinnerButton from 'Components/Link/SpinnerButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import PageToolbarButton from 'Components/Page/Toolbar/PageToolbarButton';
import { icons, kinds } from 'Helpers/Props';
import formatBytes from 'Utilities/Number/formatBytes';
import getErrorMessage from 'Utilities/Object/getErrorMessage';
import translate from 'Utilities/String/translate';
import {
  GameCore,
  useDownloadCore,
  useGameCores,
  useStreamStatus,
} from './useGameCores';
import { useGamePlatforms } from './useGames';
import styles from './GameCores.module.css';

interface GameCoreRowProps {
  core: GameCore;
  platformNames: Record<string, string>;
}

function GameCoreRow({ core, platformNames }: GameCoreRowProps) {
  const { mutate, isPending, error } = useDownloadCore(core.name);

  const handleDownloadPress = useCallback(() => {
    mutate();
  }, [mutate]);

  return (
    <tr>
      <td>
        <span className={styles.name}>{core.name}</span>
        {core.needsGpu ? (
          <span className={styles.gpu}>{translate('GameCoreNeedsGpu')}</span>
        ) : null}
      </td>
      <td>
        {core.platforms.map((key) => platformNames[key] ?? key).join(', ')}
      </td>
      <td>
        {core.installed ? (
          translate('GameCoreDownloaded', {
            date: core.downloaded
              ? new Date(core.downloaded).toLocaleString()
              : '',
            size: formatBytes(core.size ?? 0),
          })
        ) : (
          <span className={styles.notInstalled}>
            {translate('GameCoreNotDownloaded')}
          </span>
        )}
        {error ? (
          <div className={styles.error}>{getErrorMessage(error)}</div>
        ) : null}
      </td>
      <td>
        <SpinnerButton
          kind={core.installed ? kinds.DEFAULT : kinds.PRIMARY}
          isSpinning={isPending}
          onPress={handleDownloadPress}
        >
          {core.installed
            ? translate('GameCoreDownloadAgain')
            : translate('GameCoreDownload')}
        </SpinnerButton>
      </td>
    </tr>
  );
}

// The emulators (libretro cores) the game streamer uses, downloaded from the libretro buildbot when the owner asks.
function GameCores() {
  const { data: cores, isLoading, error } = useGameCores();
  const { data: status } = useStreamStatus();
  const { data: platforms } = useGamePlatforms();

  const platformNames = useMemo(
    () =>
      platforms.reduce<Record<string, string>>((names, platform) => {
        names[platform.key] = platform.name;
        return names;
      }, {}),
    [platforms]
  );

  return (
    <PageContent title={translate('GameCores')}>
      <PageToolbar>
        <PageToolbarButton
          label={translate('Games')}
          iconName={icons.ARROW_LEFT}
          to="/games"
        />
      </PageToolbar>

      <PageContentBody>
        <p className={styles.intro}>{translate('GameCoresHelp')}</p>

        {status ? (
          <div
            className={
              status.available
                ? styles.status
                : `${styles.status} ${styles.missing}`
            }
          >
            {status.available
              ? translate('GameStreamerFound')
              : translate('GameStreamerMissing')}
          </div>
        ) : null}

        {isLoading ? <LoadingIndicator /> : null}
        {error ? <div>{getErrorMessage(error)}</div> : null}

        {cores.length ? (
          <table className={styles.table}>
            <thead>
              <tr>
                <th>{translate('GameCore')}</th>
                <th>{translate('GameCorePlatforms')}</th>
                <th>{translate('Status')}</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {cores.map((core) => (
                <GameCoreRow
                  key={core.name}
                  core={core}
                  platformNames={platformNames}
                />
              ))}
            </tbody>
          </table>
        ) : null}

        {status ? (
          <p className={styles.folder}>
            {translate('GameCoresSystemFolder')}{' '}
            <span className={styles.path}>{status.systemFolder}</span>
          </p>
        ) : null}
      </PageContentBody>
    </PageContent>
  );
}

export default GameCores;
