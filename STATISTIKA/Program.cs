namespace Statistika;
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ShowFatal(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            ShowFatal(e.ExceptionObject as Exception ?? new Exception("Неизвестная ошибка запуска."));
        try
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm());
        }
        catch (Exception ex)
        {
            ShowFatal(ex);
        }
    }

    private static void ShowFatal(Exception ex)
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "STATISTIKA");
            Directory.CreateDirectory(dir);
            string log = Path.Combine(dir, "startup-error.log");
            File.AppendAllText(log, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\\r\\n\\r\\n");
            MessageBox.Show("Программа не смогла запуститься. Подробности сохранены в файле:\\n" + log +
                "\\n\\nОшибка: " + ex.Message, "СТАТИСТИКА — ошибка запуска",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch { }
    }
}