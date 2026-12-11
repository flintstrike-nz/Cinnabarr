using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    // Other names a series goes by in release names, entered by the user, and their cleaned form for matching.
    [Migration(260)]
    public class series_aliases : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Alter.Table("Series").AddColumn("Aliases").AsString().NotNullable().WithDefaultValue("[]");
            Alter.Table("Series").AddColumn("CleanAliases").AsString().NotNullable().WithDefaultValue("[]");
        }
    }
}
