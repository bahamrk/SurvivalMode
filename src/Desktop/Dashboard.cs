using System.Diagnostics;
using System.Globalization;

namespace SurvivalMode;

internal sealed class Dashboard : Form
{
    private readonly Controller controller;
    private readonly Telemetry log = new(LocalData.Folder);
    private readonly bool smoke;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 5000 };
    private readonly NotifyIcon tray = new();
    private readonly ContextMenuStrip menu = new();
    private readonly ToolTip hints = new() { AutoPopDelay = 15000 };
    private readonly ToolStripMenuItem openItem = new(), stopItem = new(), exitItem = new();
    private readonly Gauge gauge;
    private readonly Label slogan, state, source, draw, mean, remaining, caption, note, footer, detail;
    private readonly Button language, main, folder, hide, cancel, info, history;
    private readonly Button[] cards;
    private readonly CheckBox dim, sleep;
    private readonly bool sleepAvailable = Battery.CanHibernate();
    private bool ar = true, busy, closing, canClose, ready, pending, notified, checkingSleep;
    private Profile profile = Profile.Extreme;
    private Reading reading = new(new(Source.Unknown, null), Phase.Preview, CriticalAction.None, 0, false, null, false, []);
    private string? extra;
    private string L(string arabic, string english) => ar ? arabic : english;

    internal Dashboard(Controller controller, bool smoke)
    {
        this.controller = controller;
        this.smoke = smoke;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScroll = true;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(766, 640);
        MinimumSize = new Size(520, 430);
        Text = "Survival Mode";
        BackColor = Ink.Background;
        ForeColor = Ink.Paper;
        Font = Ink.Face(10);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
        var content = Put(new Panel { BackColor = Ink.Background }, this, 0, 0, 766, 640);
        content.Anchor = AnchorStyles.None;
        Resize += (_, _) => CenterContent(content);
        Put(new PictureBox { Image = Icon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom }, content, 28, 19, 40, 40);
        LabelAt(content, 77, 18, 240, 40, 18, true, Ink.Paper, ContentAlignment.MiddleLeft).Text = "Survival Mode";
        language = ButtonAt(content, 630, 20, 108, 36);
        language.Click += (_, _) => { ar = !ar; RefreshText(); };
        slogan = LabelAt(content, 28, 61, 710, 30, 10, false, Ink.Muted);
        var panel = Put(new Panel { BackColor = Ink.Surface }, content, 28, 101, 710, 146);
        gauge = Put(new Gauge(), panel, 16, 13, 120, 120);
        state = LabelAt(panel, 150, 10, 540, 38, 15, true, Ink.Accent);
        source = LabelAt(panel, 151, 49, 538, 28, 10.5f, false, Ink.Paper);
        draw = LabelAt(panel, 150, 87, 175, 48, 10, true, Ink.Paper, ContentAlignment.MiddleCenter);
        mean = LabelAt(panel, 329, 87, 175, 48, 10, true, Ink.Paper, ContentAlignment.MiddleCenter);
        remaining = LabelAt(panel, 508, 87, 182, 48, 10, true, Ink.Paper, ContentAlignment.MiddleCenter);
        foreach (int x in new[] { 326, 505 }) Put(new Panel { BackColor = Ink.Border }, panel, x, 92, 1, 38);
        caption = LabelAt(content, 28, 256, 710, 31, 11, true, Ink.Paper);
        cards = [ButtonAt(content, 28, 293, 230, 76), ButtonAt(content, 268, 293, 230, 76), ButtonAt(content, 508, 293, 230, 76)];
        var values = new[] { Profile.Survival, Profile.Adaptive, Profile.Extreme };
        for (int i = 0; i < cards.Length; i++)
        {
            var option = values[i];
            cards[i].Click += (_, _) => { if (!busy && !reading.Armed && !reading.NeedsRecovery) { profile = option; Render(); } };
        }
        dim = Put(new CheckBox { Checked = true, AutoSize = false, FlatStyle = FlatStyle.Standard }, content, 28, 382, 710, 29);
        sleep = Put(new CheckBox { AutoSize = false, FlatStyle = FlatStyle.Standard }, content, 28, 414, 710, 29);
        sleep.Enabled = sleepAvailable;
        sleep.CheckedChanged += ConfirmSleep;
        note = LabelAt(content, 28, 450, 710, 48, 10, false, Ink.Muted);
        info = ButtonAt(content, 28, 454, 132, 36);
        info.Click += (_, _) => MessageBox.Show(this, extra ?? "", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        cancel = ButtonAt(content, 28, 454, 168, 36);
        cancel.Click += async (_, _) => await RunCommand(controller.CancelCritical);
        main = ButtonAt(content, 328, 510, 410, 52);
        main.Font = Ink.Face(12, true);
        folder = ButtonAt(content, 28, 510, 134, 52);
        hide = ButtonAt(content, 172, 510, 146, 52);
        main.Click += async (_, _) =>
        {
            if (reading.NeedsRecovery) await RunCommand(() => controller.Stop(true));
            else if (reading.Armed) await RunCommand(() => controller.Stop());
            else
            {
                var settings = new Options(profile, dim.Checked, sleep.Checked);
                await RunCommand(() => controller.Start(settings, Environment.TickCount64));
            }
        };
        folder.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(LocalData.Folder) { UseShellExecute = true }); }
            catch (Exception e) { MessageBox.Show(this, e.Message, Text); }
        };
        hide.Click += (_, _) => ToTray();
        detail = LabelAt(content, 28, 572, 710, 26, 9.5f, false, Ink.Muted);
        history = ButtonAt(content, 28, 600, 161, 32);
        history.Click += async (_, _) =>
        {
            history.Enabled = false;
            try
            {
                var items = await Task.Run(() => History.Recent(LocalData.Folder));
                if (IsDisposed || closing) return;
                using var report = new HistoryWindow(ar, items);
                report.ShowDialog(this);
            }
            catch (Exception e) { if (!IsDisposed) MessageBox.Show(this, e.Message, Text); }
            finally { if (!IsDisposed) history.Enabled = reading.Alert != CriticalAction.Countdown; }
        };
        footer = LabelAt(content, 196, 603, 542, 23, 9, false, Ink.Muted, ContentAlignment.MiddleCenter);

        menu.Items.AddRange(new ToolStripItem[] { openItem, stopItem, new ToolStripSeparator(), exitItem });
        tray.Icon = Icon; tray.ContextMenuStrip = menu; tray.Text = "Survival Mode";
        tray.DoubleClick += (_, _) => ShowDashboard();
        openItem.Click += (_, _) => ShowDashboard();
        stopItem.Click += async (_, _) => { if (reading.Armed) await RunCommand(() => controller.Stop()); };
        exitItem.Click += (_, _) => Close();
        Shown += async (_, _) =>
        {
            CenterContent(content);
            if (smoke) return;
            ready = true; tray.Visible = true; timer.Start();
            await RefreshPower();
        };
        timer.Tick += async (_, _) => await RefreshPower();
        Resize += (_, _) => { if (ready && WindowState == FormWindowState.Minimized) ToTray(); };
        FormClosing += CloseSafely;
        RefreshText();
        ResumeLayout(true);
    }

    private void CenterContent(Control body)
    {
        if (WindowState == FormWindowState.Minimized || AutoScrollPosition.X != 0 || AutoScrollPosition.Y != 0) return;
        body.Location = new Point(Math.Max(0, (ClientSize.Width - body.Width) / 2), Math.Max(0, (ClientSize.Height - body.Height) / 2));
    }

    private static T Put<T>(T control, Control parent, int x, int y, int width, int height) where T : Control
    {
        control.Bounds = new Rectangle(x, y, width, height);
        parent.Controls.Add(control);
        return control;
    }
    private static Label LabelAt(Control parent, int x, int y, int width, int height, float size, bool bold, Color color,
        ContentAlignment align = ContentAlignment.MiddleRight) => Put(new Label
        { AutoSize = false, TextAlign = align, AutoEllipsis = true, ForeColor = color, Font = Ink.Face(size, bold), UseMnemonic = false },
        parent, x, y, width, height);

    private static Button ButtonAt(Control parent, int x, int y, int width, int height)
    {
        var b = Put(new Button
        {
            FlatStyle = FlatStyle.Flat,
            ForeColor = Ink.Paper,
            BackColor = Ink.Surface,
            Cursor = Cursors.Hand,
            Font = Ink.Face(10, true),
            UseVisualStyleBackColor = false,
            UseMnemonic = false
        }, parent, x, y, width, height);
        b.FlatAppearance.BorderColor = Ink.Border;
        return b;
    }

    private void RefreshText()
    {
        language.Text = L("English", "العربية");
        slogan.Text = L("صُنع بحب لأصحاب اللابتوبات ومحبي التنقّل. سيقاوم لابتوبك ليبقى على قيد الحياة.",
            "Made with love for people on the move. Your laptop will fight to stay alive.");
        caption.Text = L("اختر مستوى التوفير على البطارية", "Choose a profile for battery power");
        cards[0].Text = L("النجاة", "Survival") + "\nCPU ≤ 30%   ·   " + L("شاشة 60 ث", "Display 60s");
        cards[1].Text = L("تلقائي", "Adaptive") + "\n" + L("أقصى توفير عند 25%", "Extreme at 25%");
        cards[2].Text = L("أقصى توفير", "Extreme") + "\nCPU ≤ 15%   ·   " + L("شاشة 30 ث", "Display 30s");
        dim.Text = L("خفض سطوع الشاشة عند الدعم إلى 20% في أقصى توفير و35% في وضع النجاة",
            "Dim compatible displays to 20% in Extreme and 35% in Survival");
        sleep.Text = sleepAvailable ? L("النَّفَس الأخير • طلب الإسبات عند 10% بعد مهلة دقيقة قابلة للإلغاء",
            "Last Breath • Request hibernation at 10% after a cancellable 60-second warning")
            : L("الإسبات غير متاح في ويندوز. سيظهر تنبيه عند 10% فقط.", "Hibernation unavailable on this PC. A warning will appear at 10%.");
        dim.RightToLeft = sleep.RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No;
        foreach (var label in new[] { slogan, caption, note, state, source, detail })
        {
            label.RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No;
            label.TextAlign = ContentAlignment.MiddleLeft;
        }
        cancel.Text = L("إلغاء الإسبات", "Cancel hibernation");
        info.Text = L("التفاصيل", "Details");
        folder.Text = L("سجل القياس", "Open logs");
        hide.Text = L("إخفاء بجانب الساعة", "Hide to tray");
        history.Text = L("قارن القياسات", "Compare runs");
        footer.Text = L("بياناتك تبقى على جهازك   •   إصدار تجريبي 0.2.0", "Data stays on your PC   •   Preview 0.2.0");
        openItem.Text = L("عرض البرنامج", "Show dashboard");
        stopItem.Text = L("إيقاف واستعادة الخطة", "Stop and restore");
        exitItem.Text = L("استعادة وخروج", "Restore and quit");
        Render();
    }
    private void Render()
    {
        var r = reading;
        var p = r.Power;
        gauge.UpdateValue(p.Percent);
        state.Text = r.Phase switch
        {
            Phase.Waiting => L("جاهز عند فصل الشاحن", "Armed • Waiting for battery power"),
            Phase.Survival => L("وضع النجاة يعمل", "Survival is active"),
            Phase.Extreme => L("أقصى توفير يعمل", "Extreme is active"),
            Phase.Manual => L("احتفظنا بالخطة التي اخترتها يدويًا", "Paused • Manual plan preserved"),
            Phase.Blocked when r.NeedsRecovery => L("يلزم استرجاع خطة الطاقة", "Power plan recovery needed"),
            Phase.Blocked => L("توقّف التطبيق عن تعديل الطاقة", "Changes stopped • Check details"),
            _ => L("معاينة فقط", "Monitor only")
        };
        state.ForeColor = r.Phase == Phase.Blocked ? Ink.Danger : Ink.Accent;
        string cable = p.Source switch
        {
            Source.AC => L("الشاحن موصول", "Plugged in"),
            Source.Battery => L("يعمل على البطارية", "On battery"),
            Source.NoBattery => L("لا توجد بطارية", "No battery"),
            _ => L("مصدر الطاقة غير معروف", "Power source unknown")
        };
        source.Text = cable + "    ·    " + L($"مدة القياس {log.Minutes:0} دقيقة", $"{log.Minutes:0} min measured");
        static string W(double? watts) => watts.HasValue ? watts.Value.ToString("0.0", CultureInfo.InvariantCulture) + " W" : "—";
        draw.Text = L("السحب الحالي", "Current draw") + "\n" + W(p.MilliWatts / 1000.0);
        mean.Text = L("متوسط السحب", "Mean draw") + "\n" + W(log.MeanWatts);
        string time = p.SecondsLeft is int seconds ? $"{seconds / 3600}h {seconds / 60 % 60:00}m" : "—";
        remaining.Text = L("الوقت المقدّر", "Est. time left") + "\n" + time;
        int selection = profile switch { Profile.Survival => 0, Profile.Adaptive => 1, _ => 2 };
        for (int i = 0; i < cards.Length; i++)
        {
            bool selected = i == selection;
            cards[i].FlatAppearance.BorderColor = selected ? Ink.Accent : Ink.Border;
            cards[i].BackColor = selected ? Color.FromArgb(20, 58, 53) : Ink.Surface;
            cards[i].ForeColor = selected ? Ink.Accent : Ink.Paper;
            cards[i].AccessibleDescription = selected ? L("محدد", "Selected") : "";
            cards[i].Cursor = r.Armed || r.NeedsRecovery ? Cursors.Default : Cursors.Hand;
            cards[i].TabStop = !r.Armed && !r.NeedsRecovery;
        }
        bool editable = !busy && !r.Armed && !r.NeedsRecovery;
        dim.Enabled = editable;
        sleep.Enabled = editable && sleepAvailable;
        main.Enabled = !busy;
        stopItem.Enabled = !busy && r.Armed;
        main.Text = r.NeedsRecovery ? L("استعادة الخطة السابقة", "Recover previous plan") :
            r.Armed ? L("إيقاف واستعادة الخطة", "Stop and restore plan") :
            p.Source == Source.Battery ? L("تفعيل التوفير الآن", "Activate on battery") :
            L("تفعيل عند فصل الشاحن", "Arm for unplugging");
        main.BackColor = r.NeedsRecovery || r.Armed ? Ink.Low : Ink.Accent;
        main.ForeColor = Ink.Background;
        main.FlatAppearance.BorderColor = main.BackColor;
        main.FlatAppearance.MouseOverBackColor = ControlPaint.Light(main.BackColor);
        main.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(main.BackColor, .08f);

        var countdown = r.Alert == CriticalAction.Countdown;
        cancel.Visible = countdown;
        history.Enabled = !countdown;
        extra = r.Error ?? log.LogError ?? (r.Skipped.Length > 0 ? L("إعدادات لم يدعمها الجهاز", "Unsupported settings") + "\n" + string.Join(", ", r.Skipped) : null);
        info.Visible = extra != null && !countdown;
        var panel = note.Parent!;
        int offset = countdown ? 178 : extra != null ? 142 : 0;
        int left = (28 + offset) * panel.Width / 766;
        note.SetBounds(left, note.Top, 738 * panel.Width / 766 - left, note.Height);
        note.ForeColor = r.Error != null ? Ink.Danger : countdown || r.NeedsRecovery || p.Percent <= 10 ? Ink.Low : Ink.Muted;
        note.Text = r switch
        {
            { Alert: CriticalAction.Countdown } => L($"سيطلب البرنامج الإسبات بعد {r.Seconds} ثانية. احفظ عملك أو وصّل الشاحن.",
                $"Hibernation in {r.Seconds}s. Save your work or connect power."),
            { NeedsRecovery: true } => L("توجد جلسة سابقة لم تكتمل. استعد الخطة قبل بدء جلسة جديدة.",
                "An earlier session did not finish. Recover your plan before starting again."),
            { Error: not null } => L("تعذّر تطبيق أحد الإعدادات. افتح التفاصيل لمعرفة السبب.",
                "A power operation failed. Open Details for the Windows response."),
            _ when p.Source == Source.Battery && p.Percent <= 10 => L("شحن منخفض. احفظ ملفاتك ووصّل الشاحن في أقرب وقت.",
                "Battery low. Save your work and connect the charger."),
            _ when log.LogError != null => L("تعذّر حفظ قياسات البطارية. افتح التفاصيل.", "Battery logging failed. Open Details."),
            _ when r.Skipped.Length > 0 => L("لم يدعم الجهاز بعض الخيارات الإضافية. بقية الإعدادات فعّالة.",
                "Some optional settings were unavailable. The other settings are active."),
            { Armed: true } => L("يرجع البرنامج للخطة السابقة عند توصيل الشاحن. أوقف التوفير لتغيير الخيارات.",
                "Reconnecting restores your plan. Stop before changing profiles."),
            _ => L("المعاينة لا تغيّر خطة الطاقة. النسب حدود أداء مطلوبة، ووقت الشاشة يبدأ عند عدم الاستخدام.",
                "Preview leaves your plan unchanged. CPU limits are requests. Display timeouts apply while idle.")
        };
        detail.Text = L("التصغير يُبقي البرنامج مجاورًا للساعة. إغلاق النافذة يستعيد خطة الطاقة ويُنهي البرنامج.",
            "Minimize to keep monitoring in the tray. Closing the window restores the power plan and exits.");
        tray.Text = "Survival Mode • " + (p.Percent is int pc ? $"{pc}%" : "—") + " • " + r.Phase;
        hints.SetToolTip(folder, log.FileName);
    }

    private void ConfirmSleep(object? sender, EventArgs e)
    {
        if (!sleep.Checked || checkingSleep) return;
        checkingSleep = true;
        sleep.Checked = MessageBox.Show(this, L("عند وصول البطارية إلى 10% أو أقل أثناء التوفير، سيطلب البرنامج الإسبات بعد دقيقة. احفظ ملفاتك دائمًا. تفعيل الخيار لهذه الجلسة؟",
            "At 10% or less while armed, Windows will be asked to hibernate after one minute. Save your work regularly. Enable for this session?"),
            "Last Breath", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        checkingSleep = false;
    }

    private void ShowDashboard()
    {
        if (OwnedForms.Length > 0) foreach (var form in OwnedForms.OfType<HistoryWindow>()) form.Close();
        Show(); WindowState = FormWindowState.Normal; Activate();
    }
    private void ToTray()
    {
        if (!ready || reading.Alert == CriticalAction.Countdown) { ShowDashboard(); return; }
        Hide();
        if (notified) return;
        notified = true;
        tray.ShowBalloonTip(3000, Text, L("انقر مرتين لفتح البرنامج.", "Double-click the tray icon to return."), ToolTipIcon.Info);
    }
    private Task RefreshPower() => RunCommand(() => controller.Tick(Environment.TickCount64), true);
    private async Task RunCommand(Func<Reading> command, bool tick = false)
    {
        if (closing || !ready) return;
        if (busy)
        {
            if (tick) { pending = true; return; }
            while (busy && !closing) await Task.Delay(50);
            if (closing) return;
        }
        busy = true;
        bool wasCounting = reading.Alert == CriticalAction.Countdown;
        var before = reading;
        try
        {
            reading = await Task.Run(command);
            if (closing) return;
            log.Record(reading, DateTimeOffset.UtcNow);
            bool counting = reading.Alert == CriticalAction.Countdown;
            timer.Interval = counting ? 1000 : 5000;
            Render();
            if ((counting && !wasCounting) || reading.Alert == CriticalAction.Warn || (reading.Error != null && before.Error != reading.Error))
            {
                ShowDashboard();
                tray.ShowBalloonTip(7000, Text, note.Text, ToolTipIcon.Warning);
            }
        }
        finally
        {
            busy = false;
            if (pending && !closing) { pending = false; BeginInvoke(async () => await RefreshPower()); }
        }
    }

    protected override void WndProc(ref Message m)
    {
        const int wmPowerBroadcast = 0x218, changed = 10, resume = 18;
        base.WndProc(ref m);
        if (ready && !closing && m.Msg == wmPowerBroadcast && (m.WParam == changed || m.WParam == resume))
            BeginInvoke(async () => await RefreshPower());
    }

    private async void CloseSafely(object? sender, FormClosingEventArgs e)
    {
        if (canClose || smoke) return;
        if (e.CloseReason == CloseReason.WindowsShutDown)
        {
            closing = true; timer.Stop();
            if (!busy) controller.Stop();
            return;
        }
        e.Cancel = true;
        if (closing) return;
        closing = true;
        timer.Stop();
        while (busy) await Task.Delay(50);
        var result = await Task.Run(() => controller.Stop());
        if (result.Error != null)
        {
            ShowDashboard();
            if (MessageBox.Show(this, L("تعذّر الاسترجاع. احتفظنا ببيانات الاستعادة. الخروج الآن؟", "Recovery failed. Recovery data was retained. Exit now?") +
                "\n" + result.Error, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                reading = result; Render(); closing = false; timer.Start(); return;
            }
        }
        canClose = true; tray.Visible = false; BeginInvoke(Close);
    }

    internal int SmokeTest()
    {
        // Construct, lay out and paint the dashboard without mutating the Windows plan.
        Show();
        Application.DoEvents();
        foreach (bool rtl in new[] { true, false })
        {
            ar = rtl; RefreshText();
            using var report = new HistoryWindow(ar, []);
            report.Show(); Application.DoEvents(); report.Close();
            using var frame = new Bitmap(Width, Height);
            DrawToBitmap(frame, new Rectangle(Point.Empty, Size));
            if (!main.Visible || main.Width < 160 || string.IsNullOrWhiteSpace(main.Text)) return 4;
        }
        Close();
        return 0;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { timer.Dispose(); tray.Dispose(); menu.Dispose(); hints.Dispose(); }
        base.Dispose(disposing);
    }
}
