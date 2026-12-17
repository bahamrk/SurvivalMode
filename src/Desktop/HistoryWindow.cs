using System.Diagnostics;

namespace SurvivalMode;

internal sealed class HistoryWindow : Form
{
    public HistoryWindow(bool arabic, Segment[] segments)
    {
        string T(string ar, string en) => arabic ? ar : en;
        Text = T("مقارنة قياسات البطارية", "Compare battery runs");
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = Ink.Background; ForeColor = Ink.Paper; Font = Ink.Face(10);
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(706, 450);
        MinimumSize = new Size(570, 350);
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        var list = new ListView
        {
            Dock = DockStyle.Fill,
            BackColor = Ink.Surface,
            ForeColor = Ink.Paper,
            View = View.Details,
            FullRowSelect = true,
            BorderStyle = BorderStyle.None,
            HeaderStyle = ColumnHeaderStyle.Nonclickable
        };
        foreach (var col in new[]{(T("بدء القياس","Local start"),183),(T("الوضع","Mode"),110),(T("المدة بالدقائق","Minutes"),105),
            (T("نقاط الشحن","Drop (pp)"),110),(T("المتوسط بالواط","Mean watts"),131)})
            list.Columns.Add(col.Item1, LogicalToDeviceUnits(col.Item2));
        foreach (var x in segments)
            list.Items.Add(new ListViewItem(new[]{x.Start.ToLocalTime().ToString("yyyy-MM-dd  HH:mm"),x.Mode.ToString(),
                x.Minutes.ToString("0.0"),x.Drop?.ToString()??"—",x.Watts?.ToString("0.00")??"—"}));
        Label Section(string text, int height, DockStyle dock, Color color) => new()
        {
            Text = text,
            ForeColor = color,
            Dock = dock,
            Height = height,
            TextAlign = ContentAlignment.MiddleLeft,
            RightToLeft = arabic ? RightToLeft.Yes : RightToLeft.No,
            Padding = new Padding(15, 4, 15, 4)
        };
        Controls.Add(list);
        Controls.Add(Section(segments.Length == 0
            ? T("لا توجد جلسات كافية بعد. جرّب المعاينة على البطارية لعشر دقائق، ثم جرّب التوفير بنفس الحمل.",
                "No qualifying run yet. Use preview on battery for ten minutes, then try a profile with the same workload.")
            : T("آخر جلسات البطارية المتصلة التي دامت عشر دقائق أو أكثر.", "Recent uninterrupted battery runs of at least ten minutes."), 70, DockStyle.Top, Ink.Accent));
        Controls.Add(Section(T("قارن مدة ونوع عمل متشابهين. نقاط الشحن هي الفرق بين نسبة البداية والنهاية. الشرطة تعني أن القراءة غير متاحة.",
            "Match duration and workload. Drop is the difference in charge percentage points. A dash means no reliable reading."), 76, DockStyle.Bottom, Ink.Muted));
    }
}
