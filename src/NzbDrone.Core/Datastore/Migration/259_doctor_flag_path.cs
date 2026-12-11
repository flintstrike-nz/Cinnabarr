using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    // Doctor flags folders as well as files: a leftover folder is identified by its path.
    [Migration(259)]
    public class doctor_flag_path : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Alter.Table("DoctorFlags").AddColumn("Path").AsString().Nullable();
        }
    }
}
