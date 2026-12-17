using System.Text.Json;
namespace SurvivalMode;

static class Tests
{
    private sealed class FakePlans : IPowerPlans
    {
        public readonly Guid Original = Guid.NewGuid();
        public Guid Current;
        public readonly Dictionary<Guid, string> Plans = [];
        public readonly List<Adjustment> Changes = [];
        public string? Fail;
        public bool IgnoreActivation, ChangeDuringSetup;
        public int Mutations;
        public FakePlans() { Current = Original; Plans.Add(Original, "Balanced"); }
        public Guid Active() => Current;
        public bool Exists(Guid id) => Plans.ContainsKey(id);
        public string Name(Guid id) => Plans[id];
        public void Clone(Guid original, Guid copy)
        {
            if (Fail == "clone") throw new IOException("denied");
            Plans.Add(copy, Plans[original]); Mutations++;
        }
        public void Rename(Guid id, string name)
        {
            Check(id != Original);
            if (Fail == "rename") throw new IOException("cannot name");
            Plans[id] = name; Mutations++;
        }
        public void Set(Guid id, Adjustment s)
        {
            Check(id != Original && id != Current);
            if (Fail == s.Id) throw new NotSupportedException(s.Id);
            if (ChangeDuringSetup) { Manual(); ChangeDuringSetup = false; }
            Changes.Add(s); Mutations++;
        }
        public void Activate(Guid id)
        {
            if (Fail == "restore" && id == Original) throw new IOException("denied");
            Check(Plans.ContainsKey(id));
            if (!IgnoreActivation) Current = id;
            Mutations++;
        }
        public void Delete(Guid id)
        {
            Check(id != Current && id != Original && Name(id).StartsWith("Survival Mode", StringComparison.Ordinal));
            if (Fail == "delete") throw new IOException("denied");
            Plans.Remove(id); Mutations++;
        }
        public void Manual() { Current = Guid.NewGuid(); Plans.Add(Current, "User choice"); }
        public bool Clean => Plans.Count == 1 && Current == Original && Name(Current) == "Balanced";
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly string Dir = Directory.CreateTempSubdirectory("Survival-test-").FullName;
        internal readonly FakePlans P = new();
        internal readonly Engine E;
        internal readonly Controller C;
        internal Snapshot Battery = new(Source.Battery, 54, 11200);
        internal bool Supported = true;
        internal int Sleeps, Reads;
        internal Func<int, Snapshot>? ReadOverride;
        internal string Journal => Path.Combine(Dir, "recovery.json");
        internal Fixture()
        {
            E = new(P, Journal);
            C = new Controller(E, () => { Reads++; return ReadOverride?.Invoke(Reads) ?? Battery; }, () => Supported, () => Sleeps++);
        }
        internal Reading Start(bool hibernate = false, Profile profile = Profile.Extreme) => C.Start(new(profile, true, hibernate), 0);
        internal void Seconds(int end) { for (int i = 5; i <= end; i += 5) C.Tick(i * 1000); }
        public void Dispose() => Directory.Delete(Dir, true);
    }
    private static void Check(bool ok) { if (!ok) throw new Exception("assertion failed"); }
    private static void Throws(Action action)
    {
        try { action(); } catch (Exception) { return; }
        throw new Exception("expected an exception");
    }

    public static int Run()
    {
        int passed = 0, failed = 0;
        void Test(string name, Action<Fixture> body)
        {
            try { using var f = new Fixture(); body(f); Console.WriteLine("PASS " + name); passed++; }
            catch (Exception e) { Console.Error.WriteLine($"FAIL {name}: {e}"); failed++; }
        }
        Test("unknown AC and sentinel readings", _ =>
        {
            Check(Snapshot.Decode(255, 0, 255).Source == Source.Unknown);
            Check(Snapshot.Decode(0, 255, 255).Source == Source.Unknown);
            Check(Snapshot.Decode(1, 255, 255).Percent == null);
            Check(Snapshot.Decode(0, 8, 50).Source == Source.Unknown);
        });
        Test("no battery is distinct from zero percent", _ =>
        {
            Check(Snapshot.Decode(0, 128, 100).Source == Source.NoBattery);
            Check(Snapshot.Decode(0, 4, 0).Percent == 0);
        });
        Test("signed discharge rate and sentinels", _ =>
        {
            Check(Snapshot.Rate(true, -12960) == 12960 && Snapshot.Rate(true, -1) == null && Snapshot.Rate(true, int.MinValue) == null);
            Check(Snapshot.Rate(false, -2000) == null && Snapshot.Rate(true, 3000) == null);
        });
        Test("monitor never changes plans", f =>
        {
            f.Battery = new(Source.Battery, 3); f.Seconds(100); f.C.Stop();
            Check(f.P.Mutations == 0 && f.Sleeps == 0 && !f.E.HasJournal);
        });
        Test("AC waits, unplug applies only once, plug restores", f =>
        {
            f.Battery = new(Source.AC, 100); Check(f.Start().Phase == Phase.Waiting && f.P.Mutations == 0);
            f.Battery = new(Source.Battery, 80); Check(f.C.Tick(1).Phase == Phase.Extreme && f.E.HasJournal);
            int changes = f.P.Mutations; f.Seconds(50); Check(changes == f.P.Mutations);
            f.Battery = new(Source.AC, 79); Check(f.C.Tick(51000).Phase == Phase.Waiting && f.P.Clean && !f.E.HasJournal);
        });
        Test("three policies and conservative bounds", _ =>
        {
            var a = Policy.Settings(Phase.Survival, false).ToDictionary(x => x.Id);
            var b = Policy.Settings(Phase.Extreme, true).ToDictionary(x => x.Id);
            Check(a["PROCTHROTTLEMAX"].Target == 30 && b["PROCTHROTTLEMAX"].Target == 15);
            Check(a["VIDEOIDLE"].Bound(0) == 60 && b["VIDEOIDLE"].Bound(15) == 15);
            Check(a["PROCTHROTTLEMIN"].Bound(0) == 0 && a["PROCTHROTTLEMAX"].Bound(10) == 10);
            Check(!a.ContainsKey("BRIGHTNESS") && b["BRIGHTNESS"].Bound(9) == 9 && b["PERFEPP"].Bound(90) == 100);
        });
        Test("adaptive hysteresis", f =>
        {
            Check(f.Start(profile: Profile.Adaptive).Phase == Phase.Survival);
            f.Battery = new(Source.Battery, 25); Check(f.C.Tick(1000).Phase == Phase.Extreme);
            f.Battery = new(Source.Battery, 27); Check(f.C.Tick(2000).Phase == Phase.Extreme);
            f.Battery = new(Source.Battery, 30); Check(f.C.Tick(3000).Phase == Phase.Survival);
            f.C.Stop(); Check(f.P.Clean);
        });
        Test("unknown source restores", f =>
        {
            f.Start(); f.Battery = new(Source.Unknown, null); f.C.Tick(1000); Check(f.P.Clean);
        });
        Test("battery removal restores", f =>
        {
            f.Start(); f.Battery = new(Source.NoBattery, null); f.C.Tick(2000); Check(f.P.Clean);
        });
        Test("manual scheme is preserved and monitoring disarmed", f =>
        {
            f.Start(); f.P.Manual(); var selected = f.P.Current;
            Check(f.C.Tick(1000).Phase == Phase.Manual);
            f.Seconds(100); Check(f.P.Current == selected && f.P.Plans.Count == 2 && !f.E.HasJournal);
        });
        Test("manual change during setup", f =>
        {
            f.P.ChangeDuringSetup = true; Check(!f.Start().Armed && f.P.Name(f.P.Current) == "User choice" && !f.E.HasJournal);
        });
        Test("AC change during setup", f =>
        {
            f.ReadOverride = n => n == 1 ? f.Battery : new(Source.AC, 54);
            Check(f.Start().Phase == Phase.Waiting && f.P.Clean && !f.E.HasJournal);
        });
        Test("AC change immediately after activation", f =>
        {
            f.ReadOverride = n => n < 3 ? f.Battery : new(Source.AC, 54);
            Check(f.Start().Phase == Phase.Waiting && f.P.Clean);
        });
        Test("unsupported brightness is visible and optional", f =>
        {
            f.P.Fail = "BRIGHTNESS"; var r = f.Start(); Check(r.Phase == Phase.Extreme && r.Skipped.Contains("BRIGHTNESS")); f.C.Stop(); Check(f.P.Clean);
        });
        Test("required setting failure rolls back and stops retries", f =>
        {
            f.P.Fail = "PROCTHROTTLEMAX"; Check(f.Start().Error != null && f.P.Clean && !f.E.HasJournal);
            int n = f.P.Mutations; f.Seconds(50); Check(f.P.Mutations == n);
        });
        Test("clone denied leaves no journal", f =>
        {
            f.P.Fail = "clone"; Check(f.Start().Error != null && !f.E.HasJournal && f.P.Clean);
        });
        Test("unmarked duplicate never gets deleted blindly", f =>
        {
            f.P.Fail = "rename"; Check(f.Start().NeedsRecovery && f.P.Current == f.P.Original);
            Check(f.P.Plans.Count == 2);
        });
        Test("ignored activation rolls back", f =>
        {
            f.P.IgnoreActivation = true; Check(f.Start().Error != null && f.P.Clean && !f.E.HasJournal);
        });
        Test("recovery survives process restart", f =>
        {
            f.Start(); var engine = new Engine(f.P, f.Journal);
            Throws(() => engine.Enter(Phase.Extreme, true, () => true)); engine.Restore(); engine.Restore();
            Check(f.P.Clean && !engine.HasJournal);
        });
        Test("v0.1 journal migration", f =>
        {
            var copy = Guid.NewGuid(); f.P.Plans.Add(copy, "Survival Mode (temporary)"); f.P.Current = copy;
            File.WriteAllText(f.Journal, JsonSerializer.Serialize(new { Original = f.P.Original, Temporary = copy }));
            Check(f.C.Tick(0).NeedsRecovery && f.P.Mutations == 0); f.C.Stop(true); Check(f.P.Clean && !f.E.HasJournal);
        });
        Test("corrupt journal, identical IDs and unrelated plan rejected", f =>
        {
            File.WriteAllText(f.Journal, "{"); Throws(f.E.Restore);
            File.WriteAllText(f.Journal, JsonSerializer.Serialize(new Recovery(f.P.Original, f.P.Original))); Throws(f.E.Restore);
            f.P.Manual();
            File.WriteAllText(f.Journal, JsonSerializer.Serialize(new Recovery(f.P.Original, f.P.Current, 1))); Throws(f.E.Restore);
            Check(f.P.Mutations == 0 && f.E.HasJournal);
        });
        Test("restore failure can be retried", f =>
        {
            f.Start(); f.P.Fail = "restore"; Check(f.C.Stop().NeedsRecovery && f.E.HasJournal);
            f.P.Fail = null; f.C.Stop(true); Check(f.P.Clean && !f.E.HasJournal);
        });
        Test("delete failure retains journal but original is active", f =>
        {
            f.Start(); f.P.Fail = "delete"; Check(f.C.Stop().NeedsRecovery && f.P.Current == f.P.Original);
            f.P.Fail = null; f.C.Stop(true); Check(f.P.Clean && !f.E.HasJournal);
        });
        Test("deleted original never causes active deletion", f =>
        {
            f.Start(); f.P.Plans.Remove(f.P.Original); Check(f.C.Stop().NeedsRecovery && f.P.Plans.Count == 1);
            f.P.Manual(); Check(!f.C.Stop(true).NeedsRecovery && f.P.Name(f.P.Current) == "User choice");
        });
        Test("warning only by default", f =>
        {
            f.Battery = new(Source.Battery, 10); Check(f.Start().Alert == CriticalAction.Warn); f.Seconds(120); Check(f.Sleeps == 0);
        });
        Test("unsupported hibernation warns only", f =>
        {
            f.Supported = false; f.Battery = new(Source.Battery, 8); Check(f.Start(true).Alert == CriticalAction.Warn); f.Seconds(120); Check(f.Sleeps == 0);
        });
        Test("one cancellable minute then one request", f =>
        {
            f.Battery = new(Source.Battery, 10); Check(f.Start(true).Seconds == 60);
            f.Seconds(55); Check(f.Sleeps == 0); f.C.Tick(60000); f.C.Tick(65000); Check(f.Sleeps == 1);
        });
        Test("cancel prevents another request until AC", f =>
        {
            f.Battery = new(Source.Battery, 9); f.Start(true); f.C.CancelCritical(); f.Seconds(100); Check(f.Sleeps == 0);
            f.Battery = new(Source.AC, 8); f.C.Tick(101000); f.Battery = new(Source.Battery, 8);
            Check(f.C.Tick(102000).Alert == CriticalAction.Countdown);
        });
        Test("plug during final check aborts hibernation", f =>
        {
            f.Battery = new(Source.Battery, 9); f.Start(true); f.Seconds(55);
            int final = f.Reads + 2; f.ReadOverride = n => n >= final ? new(Source.AC, 9) : f.Battery;
            f.C.Tick(60000); Check(f.P.Clean && f.Sleeps == 0);
        });
        Test("stale timers restart the countdown", f =>
        {
            f.Battery = new(Source.Battery, 6); f.Start(true); Check(f.C.Tick(70000).Seconds == 60 && f.Sleeps == 0);
        });
        Test("missing charge cannot trigger hibernation", f =>
        {
            f.Battery = new(Source.Battery, null); f.Start(true); f.Seconds(120); Check(f.Sleeps == 0);
        });
        Test("CSV logs, measured mean and split segments", f =>
        {
            var t = new Telemetry(f.Dir); var now = DateTimeOffset.UtcNow; var r = f.C.Tick(0);
            t.Record(r, now); t.Record(r with { Power = new(Source.Battery, 53, 8800) }, now.AddMinutes(1));
            Check(t.MeanWatts == 10 && t.Minutes == 1 && t.Drop == 1);
            t.Record(r with { Phase = Phase.Survival }, now.AddSeconds(65)); Check(t.MeanWatts == null && t.Minutes == 0);
            Check(File.ReadLines(t.FileName).Count() == 4);
        });
        Test("missing discharge rate never estimated from percent", f =>
        {
            var t = new Telemetry(f.Dir); var now = DateTimeOffset.UtcNow; var r = f.C.Tick(0);
            t.Record(r, now); t.Record(r with { Power = new(Source.Battery, 35) }, now.AddSeconds(60));
            Check(t.MeanWatts == null);
        });
        Test("comparable history excludes short and discontinuous sessions", f =>
        {
            var t = new Telemetry(f.Dir); var start = DateTimeOffset.UtcNow; var r = f.C.Tick(0);
            for (int i = 0; i <= 12; i++) t.Record(r with { Power = new(Source.Battery, 80 - i, 10000) }, start.AddMinutes(i));
            t.Record(r with { Power = new(Source.AC, 80) }, start.AddMinutes(13));
            for (int i = 14; i < 20; i++) t.Record(r, start.AddMinutes(i));
            var data = History.Recent(f.Dir);
            Check(data.Length == 1 && data[0].Minutes == 12 && data[0].Drop == 12 && data[0].Watts == 10);
            Check(!History.Segments(File.ReadLines(t.FileName).Where((_, i) => i != 5)).Any());
        });
        Test("repeated plug cycles leak no plans", f =>
        {
            f.Start();
            for (int i = 1; i <= 100; i++)
            {
                f.Battery = new(Source.AC, 80); f.C.Tick(i * 1000); Check(f.P.Clean && !f.E.HasJournal);
                f.Battery = new(Source.Battery, 80); f.C.Tick(i * 1000 + 500); Check(f.E.InControl && f.P.Plans.Count == 2);
            }
            f.C.Stop(); Check(f.P.Clean);
        });
        Console.WriteLine($"{passed} passed, {failed} failed.");
        return failed == 0 ? 0 : 1;
    }
}
