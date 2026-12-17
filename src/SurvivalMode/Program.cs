namespace SurvivalMode;

static class Program
{
    private const string Help = "SurvivalMode.Cli [--apply [--extreme|--adaptive] [--no-dim] | --recover | --self-test | --probe]";

    static int Main(string[] args)
    {
        if (args is ["--self-test"]) return Tests.Run();
        if (args is ["--help"]) { Console.WriteLine(Help); return 0; }
        bool apply = args.Contains("--apply");
        if ((apply && (args.Any(x => x is not ("--apply" or "--extreme" or "--adaptive" or "--no-dim")) ||
                      args.Distinct().Count() != args.Length || args.Contains("--extreme") && args.Contains("--adaptive"))) ||
            (!apply && args is not ([] or ["--recover"] or ["--probe"])))
        {
            Console.Error.WriteLine(Help); return 2;
        }
        if (!OperatingSystem.IsWindows()) { Console.Error.WriteLine("Live power APIs require Windows."); return 2; }
        try
        {
            var plans = new WindowsPlans();
            if (args is ["--probe"])
            {
                var id = plans.Active();
                Console.WriteLine($"Power: {Battery.Read()} | Hibernation: {Battery.CanHibernate()} | Scheme: {id}");
                return plans.Exists(id) && plans.Name(id).Length != 0 ? 0 : 1;
            }
            using var gate = LocalData.Acquire();
            var engine = new Engine(plans, LocalData.Journal);
            if (args is ["--recover"]) { engine.Restore(); Console.WriteLine("Recovery complete."); return 0; }
            if (engine.HasJournal) { Console.Error.WriteLine("Run --recover first."); return 3; }

            var controller = new Controller(engine, Battery.Read, () => false, () => throw new NotSupportedException());
            var profile = args.Contains("--extreme") ? Profile.Extreme : args.Contains("--adaptive") ? Profile.Adaptive : Profile.Survival;
            var log = new Telemetry(LocalData.Folder);
            Console.WriteLine($"Ctrl+C to stop and restore. CSV: {log.FileName}");
            using var stop = new CancellationTokenSource();
            ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; stop.Cancel(); };
            Console.CancelKeyPress += cancel;
            int result = 0;
            try
            {
                var next = apply ? controller.Start(new(profile, !args.Contains("--no-dim")), Environment.TickCount64)
                                 : controller.Tick(Environment.TickCount64);
                while (true)
                {
                    log.Record(next, DateTimeOffset.UtcNow);
                    Console.WriteLine($"{next.Phase} | {next.Power} | {next.Alert} | {string.Join(", ", next.Skipped)}");
                    if (log.LogError != null) Console.Error.WriteLine(log.LogError);
                    if (next.Error != null) { Console.Error.WriteLine(next.Error); result = 1; break; }
                    if (stop.Token.WaitHandle.WaitOne(TimeSpan.FromSeconds(5))) break;
                    next = controller.Tick(Environment.TickCount64);
                }
            }
            finally
            {
                var final = controller.Stop();
                if (final.Error != null) { Console.Error.WriteLine(final.Error); result = 1; }
                Console.CancelKeyPress -= cancel;
            }
            return result;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
}
