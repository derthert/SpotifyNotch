using System.Threading;
using System.Windows;

namespace SpotifyNotch
{
    public partial class App : Application
    {
        private Mutex _mutex;

        protected override void OnStartup(StartupEventArgs e)
        {
            _mutex = new Mutex(true, "SpotifyNotch_SingleInstance", out bool isNew);
            if (!isNew)
            {
                Shutdown();
                return;
            }

            base.OnStartup(e);
            var w = new MainWindow();
            MainWindow = w;
            w.Show();
        }
    }
}
