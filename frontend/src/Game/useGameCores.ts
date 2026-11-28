import { useQueryClient } from '@tanstack/react-query';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';

export interface GameCore {
  name: string;
  platforms: string[];
  installed: boolean;
  size?: number;
  downloaded?: string;
  needsGpu: boolean;
}

export interface StreamStatus {
  available: boolean;
  coresFolder: string;
  systemFolder: string;
}

const NO_CORES: GameCore[] = [];

// The libretro cores the platforms use for streaming, and which are downloaded.
export const useGameCores = () => {
  const result = useApiQuery<GameCore[]>({ path: '/game/cores' });

  return { ...result, data: result.data ?? NO_CORES };
};

// Whether the game streamer (cinnabarr-play) is installed, and its folders.
export const useStreamStatus = () =>
  useApiQuery<StreamStatus>({ path: '/game/stream/status' });

// Downloads one core from the libretro buildbot (the owner's choice: Cinnabarr ships no cores).
export const useDownloadCore = (name: string) => {
  const queryClient = useQueryClient();

  return useApiMutation<void, void>({
    path: `/game/cores/${encodeURIComponent(name)}/download`,
    method: 'POST',
    mutationOptions: {
      onSuccess: () => {
        queryClient.invalidateQueries({ queryKey: ['/game/cores'] });
      },
    },
  });
};
