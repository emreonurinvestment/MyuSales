using System.Windows;
using MyuSales.Data;

namespace MyuSales
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            Database.Initialize();
            BackupService.CheckAndCreateBackup();
        }
    }
}