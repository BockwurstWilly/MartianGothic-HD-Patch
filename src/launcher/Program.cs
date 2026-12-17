using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MartianGothicHD
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // without this Windows renders at 96 dpi and stretches the bitmap (blurry at 150 / 200 %)
            BladeDpi.Enable();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string explicitDir = null;
            foreach (var a in args)
                if (a.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase))
                    explicitDir = a.Substring(5).Trim('"');

            var dir = Game.FindInstallDir(explicitDir);
            if (dir == null)
            {
                MessageBox.Show(T.Get("err_nogame"), "Martian Gothic: Unification - HD Launcher",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }

            var settings = HdSettings.Load(dir);
            T.SetLanguage(settings.UiLanguage);
            foreach (var a in args)
                if (a.StartsWith("/lang=", StringComparison.OrdinalIgnoreCase))
                    T.SetLanguage(a.Substring(6));

            foreach (var a in args)
            {
                if (a.StartsWith("/sounds=", StringComparison.OrdinalIgnoreCase))
                {
                    MenuSounds.Export(a.Substring(8).Trim('"'));
                    return 0;
                }
                if (string.Equals(a, "/apply", StringComparison.OrdinalIgnoreCase))
                {
                    settings.Save(dir);
                    settings.Apply(dir);
                    return 0;
                }
            }

            var form = new LauncherForm(dir);
            foreach (var a in args)
            {
                if (string.Equals(a, "/play", StringComparison.OrdinalIgnoreCase))
                {
                    form.Opacity = 0;
                    form.ShowInTaskbar = false;
                    form.Shown += (o, e) => form.BeginInvoke(new Action(form.PlayNow));
                }
                float sc;
                if (a.StartsWith("/scale=", StringComparison.OrdinalIgnoreCase) &&
                    float.TryParse(a.Substring(7), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out sc))
                    form.SnapshotScale = Math.Max(0.5f, Math.Min(4f, sc));
                if (a.StartsWith("/bench=", StringComparison.OrdinalIgnoreCase))
                {
                    // test switch: time per frame while the blades slide (old full render vs. prepared pictures), at 100 % and 200 %
                    var file = a.Substring(7).Trim('"');
                    form.Opacity = 0;
                    form.ShowInTaskbar = false;
                    form.Shown += (o, e) => form.BeginInvoke(new Action(() =>
                    {
                        float big = form.SnapshotScale > 1 ? form.SnapshotScale : 2f;
                        File.WriteAllLines(file, new[] { form.Bench(1f, false), form.Bench(1f, true), form.Bench(big, false), form.Bench(big, true) });
                        form.Close();
                    }));
                }
                if (a.StartsWith("/snapshot=", StringComparison.OrdinalIgnoreCase))
                {
                    var folder = a.Substring(10).Trim('"');
                    form.Opacity = 0;
                    form.ShowInTaskbar = false;
                    form.Shown += (o, e) => form.BeginInvoke(new Action(() => form.Snapshot(folder)));
                }
            }

            Application.Run(form);
            return 0;
        }
    }
}
