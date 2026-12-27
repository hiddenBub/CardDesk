using System.Windows.Forms;

namespace RecentAppFixture;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var title = args.Length == 0 ? "RecentAppFixture" : string.Join(" ", args);
        var ignoreClose = title.Contains("--ignore-close", StringComparison.OrdinalIgnoreCase);
        using var form = new Form
        {
            Text = title.Replace(" --ignore-close", ""),
            Width = 420,
            Height = 260,
            StartPosition = FormStartPosition.CenterScreen,
        };
        if (ignoreClose)
        {
            form.FormClosing += (_, e) =>
            {
                // Deliberately ignore every close request to verify timeout/retention.
                e.Cancel = true;
            };
        }
        form.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Text = title,
        });
        Application.Run(form);
    }
}
