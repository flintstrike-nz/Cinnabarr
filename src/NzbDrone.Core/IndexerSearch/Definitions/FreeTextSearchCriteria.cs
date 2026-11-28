using System.Collections.Generic;

namespace NzbDrone.Core.IndexerSearch.Definitions
{
    // A search for whatever the user typed, not tied to a series or movie in the library.
    public class FreeTextSearchCriteria : SearchCriteriaBase
    {
        public string Query { get; set; }

        // Newznab/Torznab categories to search in (games search uses the console ones); empty searches every category.
        public List<int> Categories { get; set; } = new List<int>();

        public FreeTextSearchCriteria()
        {
            SceneTitles = new List<string>();
            UserInvokedSearch = true;
            InteractiveSearch = true;
        }

        public override string ToString()
        {
            return $"[{Query}]";
        }
    }
}
