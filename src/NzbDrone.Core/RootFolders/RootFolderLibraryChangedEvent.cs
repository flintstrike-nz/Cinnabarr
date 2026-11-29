using NzbDrone.Common.Messaging;

namespace NzbDrone.Core.RootFolders
{
    /// <summary>
    /// A root folder now holds a different kind of library: it was added, removed, or its library was changed. Previous
    /// is null for one just added; Current is null for one removed.
    /// </summary>
    public class RootFolderLibraryChangedEvent : IEvent
    {
        public RootFolder RootFolder { get; }
        public LibraryType? Previous { get; }
        public LibraryType? Current { get; }

        public RootFolderLibraryChangedEvent(RootFolder rootFolder, LibraryType? previous, LibraryType? current)
        {
            RootFolder = rootFolder;
            Previous = previous;
            Current = current;
        }

        public bool Involves(LibraryType library) => Previous == library || Current == library;
    }
}
