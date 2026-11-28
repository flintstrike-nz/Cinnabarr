import React from 'react';
import { Navigate, Route } from 'react-router-dom';
import Blocklist from 'Activity/Blocklist/Blocklist';
import History from 'Activity/History/History';
import IndexerQueries from 'Activity/IndexerQueries/IndexerQueries';
import Queue from 'Activity/Queue/Queue';
import AddNewSeries from 'AddSeries/AddNewSeries/AddNewSeries';
import ImportSeries from 'AddSeries/ImportSeries/Import/ImportSeries';
import ImportSeriesSelectFolder from 'AddSeries/ImportSeries/SelectFolder/ImportSeriesSelectFolder';
import CalendarPage from 'Calendar/CalendarPage';
import NotFound from 'Components/NotFound';
import GameCores from 'Game/GameCores';
import GameSearch from 'Game/GameSearch';
import GamesIndex from 'Game/GamesIndex';
import PlayGame from 'Game/PlayGame';
import LibraryIndex from 'Library/LibraryIndex';
import AddNewMovie from 'Movie/AddNewMovie';
import Doctor from 'Movie/Doctor';
import ImportExternal from 'Movie/ImportExternal';
import ImportMovies from 'Movie/ImportMovies';
import MovieCalendar from 'Movie/MovieCalendar';
import MovieDetails from 'Movie/MovieDetails';
import MoviesIndex from 'Movie/MoviesIndex';
import OperationsPage from 'Operations/OperationsPage';
import SearchPage from 'Search/SearchPage';
import SeriesDetailsPage from 'Series/Details/SeriesDetailsPage';
import SeriesIndex from 'Series/Index/SeriesIndex';
import CustomFormatSettingsPage from 'Settings/CustomFormats/CustomFormatSettingsPage';
import DownloadClientSettings from 'Settings/DownloadClients/DownloadClientSettings';
import GeneralSettings from 'Settings/General/GeneralSettings';
import ImportListSettings from 'Settings/ImportLists/ImportListSettings';
import IndexerSettings from 'Settings/Indexers/IndexerSettings';
import MediaManagement from 'Settings/MediaManagement/MediaManagement';
import MetadataSettings from 'Settings/Metadata/MetadataSettings';
import MetadataSourceSettings from 'Settings/MetadataSource/MetadataSourceSettings';
import NotificationSettings from 'Settings/Notifications/NotificationSettings';
import Profiles from 'Settings/Profiles/Profiles';
import Quality from 'Settings/Quality/Quality';
import Settings from 'Settings/Settings';
import TagSettings from 'Settings/Tags/TagSettings';
import UISettings from 'Settings/UI/UISettings';
import Statistics from 'Statistics/Statistics';
import Storage from 'Storage/Storage';
import Backups from 'System/Backup/Backups';
import LogsTable from 'System/Events/LogsTable';
import AppLogFiles from 'System/Logs/App/AppLogFiles';
import UpdateLogFiles from 'System/Logs/Update/UpdateLogFiles';
import Status from 'System/Status/Status';
import Tasks from 'System/Tasks/Tasks';
import Updates from 'System/Updates/Updates';
import CutoffUnmet from 'Wanted/CutoffUnmet/CutoffUnmet';
import Missing from 'Wanted/Missing/Missing';

export function appRouteElements() {
  return (
    <>
      {/*
        Home (v5) — TODO: swap to <HomePage /> when the homepage redesign lands.
        Until then, "/" redirects to the Library (series and movies together) and the sidebar's "Home" nav is hidden.
      */}

      <Route path="/" element={<Navigate to="/library" replace={true} />} />

      {/*
        Series
      */}

      <Route path="/library" element={<LibraryIndex />} />

      <Route path="/series" element={<SeriesIndex />} />

      <Route path="/add/new" element={<AddNewSeries />} />

      <Route path="/add/movie" element={<AddNewMovie />} />
      <Route path="/add/import/movie" element={<ImportMovies />} />
      <Route path="/add/import/external" element={<ImportExternal />} />
      <Route path="/doctor" element={<Doctor />} />
      <Route path="/games" element={<GamesIndex />} />
      <Route path="/games/cores" element={<GameCores />} />
      <Route path="/games/search" element={<GameSearch />} />
      <Route path="/games/:id/play" element={<PlayGame />} />
      <Route
        path="/reorganise"
        element={<Navigate to="/doctor" replace={true} />}
      />

      <Route path="/search" element={<SearchPage />} />
      <Route path="/movies" element={<MoviesIndex />} />

      <Route path="/movie/:movieId" element={<MovieDetails />} />

      <Route path="/add/import" element={<ImportSeriesSelectFolder />} />

      <Route path="/add/import/:rootFolderId" element={<ImportSeries />} />

      <Route
        path="/serieseditor"
        element={<Navigate to="/library" replace={true} />}
      />

      <Route
        path="/seasonpass"
        element={<Navigate to="/library" replace={true} />}
      />

      <Route
        path="/series/:titleSlug/:seriesId"
        element={<SeriesDetailsPage />}
      />

      <Route path="/series/:titleSlug" element={<SeriesDetailsPage />} />

      <Route path="/statistics" element={<Statistics />} />

      {/*
        Calendar
      */}

      <Route path="/calendar" element={<CalendarPage />} />

      <Route path="/calendar/movies" element={<MovieCalendar />} />

      {/*
        Activity
      */}

      <Route path="/activity/history" element={<History />} />

      <Route path="/downloads" element={<Queue />} />

      <Route
        path="/activity/queue"
        element={<Navigate to="/downloads" replace={true} />}
      />

      <Route
        path="/activity/movies"
        element={<Navigate to="/activity/history" replace={true} />}
      />
      <Route path="/activity/blocklist" element={<Blocklist />} />
      <Route path="/activity/indexer-queries" element={<IndexerQueries />} />

      {/*
        Wanted
      */}

      <Route path="/wanted/missing" element={<Missing />} />

      <Route
        path="/wanted/movies"
        element={<Navigate to="/wanted/missing" replace={true} />}
      />

      <Route path="/wanted/cutoffunmet" element={<CutoffUnmet />} />

      {/*
        Settings
      */}

      <Route path="/settings" element={<Settings />} />

      <Route path="/settings/mediamanagement" element={<MediaManagement />} />
      <Route path="/settings/storage" element={<Storage />} />

      <Route path="/settings/profiles" element={<Profiles />} />

      <Route path="/settings/quality" element={<Quality />} />

      <Route
        path="/settings/customformats"
        element={<CustomFormatSettingsPage />}
      />

      <Route path="/settings/indexers" element={<IndexerSettings />} />

      <Route
        path="/settings/downloadclients"
        element={<DownloadClientSettings />}
      />

      <Route path="/settings/importlists" element={<ImportListSettings />} />

      <Route path="/settings/connect" element={<NotificationSettings />} />

      <Route path="/settings/metadata" element={<MetadataSettings />} />

      <Route
        path="/settings/metadatasource"
        element={<MetadataSourceSettings />}
      />

      <Route path="/settings/tags" element={<TagSettings />} />

      <Route path="/settings/general" element={<GeneralSettings />} />

      <Route path="/settings/ui" element={<UISettings />} />

      {/*
        System
      */}

      <Route path="/system/status" element={<Status />} />

      <Route path="/operations" element={<OperationsPage />} />

      <Route path="/system/tasks" element={<Tasks />} />

      <Route path="/system/backups" element={<Backups />} />

      <Route path="/system/updates" element={<Updates />} />

      <Route path="/system/events" element={<LogsTable />} />

      <Route path="/system/logs/files" element={<AppLogFiles />} />

      <Route path="/system/logs/files/update" element={<UpdateLogFiles />} />

      {/*
        Not Found
      */}

      <Route path="*" element={<NotFound />} />
    </>
  );
}
