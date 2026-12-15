using System.Windows;

namespace ControlGastosDiarios
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            this.DispatcherUnhandledException += App_DispatcherUnhandledException;
            System.AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        }

        private void App_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            System.IO.File.WriteAllText("crash.log", e.Exception.ToString());
        }

        private void CurrentDomain_UnhandledException(object sender, System.UnhandledExceptionEventArgs e)
        {
            System.IO.File.WriteAllText("crash2.log", e.ExceptionObject.ToString());
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try
            {
                // Run the backup synchronously before the app fully exits
                System.Threading.Tasks.Task.Run(async () => {
                    await ControlGastosDiarios.Data.DbContext.BackupDatabaseAsync("Cierre_Automatico");
                }).Wait(3000); // Wait up to 3 seconds
            }
            catch { }
            
            base.OnExit(e);
        }
    }
}
