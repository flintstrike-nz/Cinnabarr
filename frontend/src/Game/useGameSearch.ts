import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';

export interface GameRelease {
  guid: string;
  title: string;
  size: number;
  seeders?: number;
  leechers?: number;
  indexerId: number;
  indexer: string;
  publishDate: string;
  infoUrl?: string;
}

export interface GameGrab {
  indexerId: number;
  guid: string;
  platform: string;
  rootFolderId: number;
}

export interface GameSearchTerms {
  query: string;
  platform: string;
}

const NO_RELEASES: GameRelease[] = [];

// Searches the indexers for a platform's games; runs only once a search has been submitted.
export const useGameSearch = (terms: GameSearchTerms | null) => {
  const result = useApiQuery<GameRelease[]>({
    path: '/game/search',
    queryParams: terms
      ? { query: terms.query, platform: terms.platform }
      : undefined,
    queryOptions: {
      enabled: terms != null,
      staleTime: Infinity,
      retry: false,
    },
  });

  return { ...result, data: result.data ?? NO_RELEASES };
};

// Sends a release to the built-in engine, into the platform's folder of a Games root folder.
export const useGrabGame = () =>
  useApiMutation<{ downloadId: string }, GameGrab>({
    path: '/game/search/grab',
    method: 'POST',
  });
