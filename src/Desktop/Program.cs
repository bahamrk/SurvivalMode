using System.Diagnostics;

namespace SurvivalMode;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        bool smoke = args is ["--smoke-test"];
        if (args is not ([] or ["--recover"] or ["--smoke-test"])) return 2;
        try
        {
            using var gate = LocalData.Acquire();
            var engine = new Engine(new WindowsPlans(), LocalData.Journal);
            if (args is ["--recover"]) { engine.Restore(); return 0; }
            var controller = new Controller(engine, Battery.Read, Battery.CanHibernate, Hibernate);
            using var window = new Dashboard(controller, smoke);
            if (smoke) return window.SmokeTest();
            try { Application.Run(window); }
            finally
            {
                // Only a session this process started can be automatically restored here.
                if (engine.HasSession) controller.Stop();
            }
            return 0;
        }
        catch (Exception ex)
        {
            if (!smoke)
                MessageBox.Show("تعذّر تشغيل البرنامج. تأكّد من إغلاق النسخة الأخرى بجانب الساعة، أو جرّب استعادة الخطة.\n\n" +
                     ex.Message, "Survival Mode", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }

    private static void Hibernate()
    {
        // Do not force apps to close. Windows may reject the request.
        if (!Application.SetSuspendState(PowerState.Hibernate, false, false))
            throw new InvalidOperationException("Windows declined hibernation.");
    }
}
