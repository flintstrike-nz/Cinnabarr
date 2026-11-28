import React, { useCallback, useMemo, useState } from 'react';
import Button from 'Components/Link/Button';
import Link from 'Components/Link/Link';
import SpinnerButton from 'Components/Link/SpinnerButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import PageToolbarButton from 'Components/Page/Toolbar/PageToolbarButton';
import { icons, kinds } from 'Helpers/Props';
import { useLibraryRootFolders } from 'RootFolder/useRootFolders';
import formatBytes from 'Utilities/Number/formatBytes';
import getErrorMessage from 'Utilities/Object/getErrorMessage';
import translate from 'Utilities/String/translate';
import { useGamePlatforms } from './useGames';
import {
  GameRelease,
  GameSearchTerms,
  useGameSearch,
  useGrabGame,
} from './useGameSearch';
import styles from './GameSearch.module.css';

function formatAge(publishDate: string) {
  const days = Math.floor(
    (Date.now() - new Date(publishDate).getTime()) / 86400000
  );

  return days < 1 ? translate('GameSearchToday') : `${days}d`;
}

interface GameReleaseRowProps {
  release: GameRelease;
  platform: string;
  rootFolderId: number | undefined;
}

function GameReleaseRow({
  release,
  platform,
  rootFolderId,
}: GameReleaseRowProps) {
  const { mutate, isPending, isSuccess, error } = useGrabGame();

  const handleGrabPress = useCallback(() => {
    if (rootFolderId != null) {
      mutate({
        indexerId: release.indexerId,
        guid: release.guid,
        platform,
        rootFolderId,
      });
    }
  }, [mutate, release, platform, rootFolderId]);

  return (
    <tr>
      <td className={styles.title}>
        {release.infoUrl ? (
          <Link to={release.infoUrl}>{release.title}</Link>
        ) : (
          release.title
        )}
        {error ? (
          <div className={styles.error}>{getErrorMessage(error)}</div>
        ) : null}
      </td>
      <td className={styles.nowrap}>{formatBytes(release.size)}</td>
      <td className={styles.nowrap}>
        {release.seeders ?? '?'} / {release.leechers ?? '?'}
      </td>
      <td>{release.indexer}</td>
      <td className={styles.nowrap}>{formatAge(release.publishDate)}</td>
      <td className={styles.nowrap}>
        {isSuccess ? (
          <span className={styles.grabbed}>{translate('GameGrabbed')}</span>
        ) : (
          <SpinnerButton
            kind={kinds.PRIMARY}
            isSpinning={isPending}
            isDisabled={rootFolderId == null}
            onPress={handleGrabPress}
          >
            {translate('Grab')}
          </SpinnerButton>
        )}
      </td>
    </tr>
  );
}

// Search the owner's indexers for a platform's games and download one into the Games library
// (docs/cinnabarr/GAMES.md section 2).
function GameSearch() {
  const { data: platforms } = useGamePlatforms();
  const { data: rootFolders } = useLibraryRootFolders('games');
  const gameRootFolders = useMemo(
    () => rootFolders.filter((r) => r.library === 'games'),
    [rootFolders]
  );

  const [query, setQuery] = useState('');
  const [platform, setPlatform] = useState('snes');
  const [rootFolderId, setRootFolderId] = useState<number | undefined>();
  const [terms, setTerms] = useState<GameSearchTerms | null>(null);

  const { data: releases, isFetching, isFetched, error } = useGameSearch(terms);

  const selectedRootFolderId = rootFolderId ?? gameRootFolders[0]?.id;

  const handleQueryChange = useCallback(
    (event: React.ChangeEvent<HTMLInputElement>) => {
      setQuery(event.target.value);
    },
    []
  );

  const handlePlatformChange = useCallback(
    (event: React.ChangeEvent<HTMLSelectElement>) => {
      setPlatform(event.target.value);
    },
    []
  );

  const handleRootFolderChange = useCallback(
    (event: React.ChangeEvent<HTMLSelectElement>) => {
      setRootFolderId(Number(event.target.value));
    },
    []
  );

  const handleSubmit = useCallback(
    (event: React.FormEvent<HTMLFormElement>) => {
      event.preventDefault();

      if (query.trim()) {
        setTerms({ query: query.trim(), platform });
      }
    },
    [query, platform]
  );

  return (
    <PageContent title={translate('GameSearch')}>
      <PageToolbar>
        <PageToolbarButton
          label={translate('Games')}
          iconName={icons.ARROW_LEFT}
          to="/games"
        />
      </PageToolbar>

      <PageContentBody>
        <p className={styles.intro}>{translate('GameSearchHelp')}</p>

        <form className={styles.form} onSubmit={handleSubmit}>
          <input
            className={styles.query}
            type="search"
            value={query}
            placeholder={translate('GameSearchPlaceholder')}
            aria-label={translate('GameSearchPlaceholder')}
            onChange={handleQueryChange}
          />

          <select
            className={styles.select}
            value={platform}
            aria-label={translate('GameSearchPlatform')}
            onChange={handlePlatformChange}
          >
            {platforms.map((p) => (
              <option key={p.key} value={p.key}>
                {p.name}
              </option>
            ))}
          </select>

          {gameRootFolders.length > 1 ? (
            <select
              className={styles.select}
              value={selectedRootFolderId}
              aria-label={translate('GameSearchRootFolder')}
              onChange={handleRootFolderChange}
            >
              {gameRootFolders.map((r) => (
                <option key={r.id} value={r.id}>
                  {r.path}
                </option>
              ))}
            </select>
          ) : null}

          <Button type="submit" kind={kinds.PRIMARY}>
            {translate('Search')}
          </Button>
        </form>

        {gameRootFolders.length === 0 ? (
          <div className={styles.warning}>
            {translate('GameSearchNoRootFolder')}
          </div>
        ) : null}

        {isFetching ? <LoadingIndicator /> : null}

        {error ? (
          <div className={styles.error}>{getErrorMessage(error)}</div>
        ) : null}

        {!isFetching && isFetched && !error && releases.length === 0 ? (
          <div>{translate('NoResultsFound')}</div>
        ) : null}

        {!isFetching && releases.length && terms ? (
          <table className={styles.table}>
            <thead>
              <tr>
                <th>{translate('Title')}</th>
                <th>{translate('Size')}</th>
                <th>{translate('Peers')}</th>
                <th>{translate('Indexer')}</th>
                <th>{translate('Age')}</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {releases.map((release) => (
                <GameReleaseRow
                  key={`${release.indexerId}-${release.guid}`}
                  release={release}
                  platform={terms.platform}
                  rootFolderId={selectedRootFolderId}
                />
              ))}
            </tbody>
          </table>
        ) : null}
      </PageContentBody>
    </PageContent>
  );
}

export default GameSearch;
