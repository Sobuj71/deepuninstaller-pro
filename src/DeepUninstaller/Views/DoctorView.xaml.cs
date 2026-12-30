using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using DeepUninstaller.Services;

namespace DeepUninstaller.Views;

public partial class DoctorView : UserControl
{
    public DoctorView()
    {
        InitializeComponent();
        Refresh();
    }

    public void Refresh()
    {
        Body.Children.Clear();
        foreach (var topic in TroubleshootGuide.Topics)
        {
            var content = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            var steps = Lang.IsBangla ? topic.StepsBn : topic.StepsEn;
            for (int i = 0; i < steps.Length; i++)
            {
                var step = Lang.Text($"{i + 1}.  {steps[i]}", 12.5, "TextSecondary");
                step.Margin = new Thickness(0, 0, 0, 5);
                content.Children.Add(step);
            }
            var buttons = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (var fix in topic.Fixes)
            {
                var button = new Button { Content = Lang.T(fix.LabelEn, fix.LabelBn), Margin = new Thickness(0, 0, 8, 6) };
                button.SetResourceReference(StyleProperty, "SecondaryButtonStyle");
                button.Click += (_, _) => Run(fix);
                buttons.Children.Add(button);
            }
            content.Children.Add(buttons);

            var section = new Expander { Header = Lang.T(topic.TitleEn, topic.TitleBn), Content = content, FontSize = 14 };
            section.SetResourceReference(ForegroundProperty, "TextPrimary");
            Body.Children.Add(Lang.Card(section));
        }

        var tips = new StackPanel();
        tips.Children.Add(Lang.Text(Lang.T("PC doctor's tips", "পিসি ডাক্তারের পরামর্শ"), 13.5, bold: true));
        foreach (var (en, bn) in TroubleshootGuide.Tips)
        {
            var tip = Lang.Text("•  " + Lang.T(en, bn), 12.5, "TextSecondary");
            tip.Margin = new Thickness(0, 7, 0, 0);
            tips.Children.Add(tip);
        }
        Body.Children.Add(Lang.Card(tips));
    }

    // Commands are fixed text from TroubleshootGuide. Nothing typed by anyone is ever run.
    private static void Run(TroubleFix fix)
    {
        try
        {
            if (fix.Uri is not null)
            {
                Process.Start(new ProcessStartInfo(fix.Uri) { UseShellExecute = true });
                return;
            }
            if (fix.Command is null) return;

            string warning = Lang.T(fix.WarnEn, fix.WarnBn);
            var confirm = MessageBox.Show(
                (warning.Length > 0 ? warning + "\n\n" : "")
                + Lang.T("This command will run in a window so you can see the result:", "নিচের কমান্ডটি একটি উইন্ডোতে চলবে, ফলাফল সেখানে দেখবেন:")
                + "\n\n" + fix.Command + "\n\n" + Lang.T("Run it?", "চালাবেন?"),
                Lang.T(fix.LabelEn, fix.LabelBn), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (confirm != MessageBoxResult.Yes) return;

            // Start in System32 so Windows' own tools are the ones that run.
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/k " + fix.Command)
            {
                UseShellExecute = false,
                WorkingDirectory = Environment.SystemDirectory
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "DeepUninstaller Pro", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
